using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Librarys;
using ShiJian.Client.Logging;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models.Config;

namespace ShiJian.Client.Servicers.Instances;

public sealed class AiReviewService : IAiReviewService
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(20);

    private readonly HttpClient _httpClient;
    private readonly ICredentialStore _credentialStore;
    private readonly Func<AiEngineProfileModel, string, string, CancellationToken, Task<string>>? _customAcpExecutor;

    public AiReviewService(HttpClient httpClient, ICredentialStore credentialStore)
        : this(httpClient, credentialStore, null)
    {
    }

    internal AiReviewService(
        HttpClient httpClient,
        ICredentialStore credentialStore,
        Func<AiEngineProfileModel, string, string, CancellationToken, Task<string>>? customAcpExecutor)
    {
        _httpClient = httpClient;
        _credentialStore = credentialStore;
        _customAcpExecutor = customAcpExecutor;
    }

    public IReadOnlyList<AiEngineProfileModel> ResolveEngineChain(AiReviewModel config, AiTaskKind taskKind)
    {
        config.EnsureMigrated();

        var enabledEngines = new List<AiEngineProfileModel>();
        if (config.Engines is { Count: > 0 })
        {
            foreach (var eng in config.Engines)
            {
                if (eng != null && eng.Enabled)
                    enabledEngines.Add(eng);
            }
        }
        else
        {
            // 若旧配置尚未形成多引擎条目且仍包含显式填写的本地 ACP 或自定义参数，合成临时单引擎兜底
            var isLegacyAcp = string.Equals(config.Provider?.Trim(), "acp", StringComparison.OrdinalIgnoreCase);
            if (isLegacyAcp && !string.IsNullOrWhiteSpace(config.AcpCommand))
            {
                enabledEngines.Add(new AiEngineProfileModel
                {
                    Id = "legacy-acp",
                    Name = $"ACP ({config.AcpCommand.Trim()})",
                    Kind = "acp",
                    Enabled = true,
                    AcpCommand = config.AcpCommand.Trim(),
                    AcpArgs = config.AcpArgs?.Trim() ?? string.Empty
                });
            }
            else if (!string.IsNullOrWhiteSpace(config.Endpoint))
            {
                enabledEngines.Add(new AiEngineProfileModel
                {
                    Id = "legacy-openai",
                    Name = string.IsNullOrWhiteSpace(config.Model) ? "OpenAI API" : $"OpenAI ({config.Model})",
                    Kind = "openai",
                    Enabled = true,
                    Endpoint = config.Endpoint.Trim(),
                    Model = string.IsNullOrWhiteSpace(config.Model) ? "gpt-4o-mini" : config.Model.Trim()
                });
            }
        }

        if (enabledEngines.Count == 0)
            return [];

        var byId = new Dictionary<string, AiEngineProfileModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var eng in enabledEngines)
        {
            if (!string.IsNullOrWhiteSpace(eng.Id))
                byId.TryAdd(eng.Id.Trim(), eng);
        }

        var ordered = new List<AiEngineProfileModel>();
        var addedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddById(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            var key = id.Trim();
            if (byId.TryGetValue(key, out var found) && addedIds.Add(found.Id))
                ordered.Add(found);
        }

        if (taskKind == AiTaskKind.DailySummary)
            TryAddById(config.DailyEngineId);
        else if (taskKind == AiTaskKind.DeepReport)
            TryAddById(config.DeepReportEngineId);

        TryAddById(config.PrimaryEngineId);

        if (ordered.Count == 0)
        {
            ordered.Add(enabledEngines[0]);
            addedIds.Add(enabledEngines[0].Id);
        }

        if (config.EnableFallback)
        {
            foreach (var eng in enabledEngines)
            {
                if (addedIds.Add(eng.Id))
                    ordered.Add(eng);
            }
        }

        return ordered;
    }

    public async Task<AiGenerationResult> GenerateAsync(
        AiReviewModel config,
        AiTaskKind taskKind,
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken = default)
    {
        if (!config.Enabled)
            throw new InvalidOperationException("AI 深度分析尚未启用，请先在设置 → AI 与 MCP 中开启。");

        var chain = ResolveEngineChain(config, taskKind);
        if (chain.Count == 0)
            throw new InvalidOperationException("尚未启用任何 AI 引擎，请在设置 → AI 与 MCP 中添加自定义 API 或扫描本机 ACP。");

        var errors = new List<string>();
        for (var i = 0; i < chain.Count; i++)
        {
            var engine = chain[i];
            try
            {
                var content = await InvokeEngineAsync(engine, systemPrompt, userPrompt, RequestTimeout, null, cancellationToken);
                return new AiGenerationResult(
                    content,
                    engine.Id,
                    string.IsNullOrWhiteSpace(engine.Name) ? engine.Id : engine.Name,
                    engine.Kind,
                    UsedFallback: i > 0);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Warn($"AI 引擎 [{engine.Name}/{engine.Kind}] 执行失败: {ex.Message}");
                errors.Add($"{engine.Name}: {ex.Message}");
            }
        }

        throw new InvalidOperationException(
            errors.Count == 1
                ? errors[0]
                : $"所有已启用 AI 引擎均执行失败：{string.Join("；", errors)}");
    }

    public async Task<AiConnectionTestResult> TestEngineAsync(
        AiEngineProfileModel engine,
        string? overrideApiKey = null,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            if (string.Equals(engine.Kind?.Trim(), "acp", StringComparison.OrdinalIgnoreCase))
            {
                var acpClient = new AcpProtocolClient();
                var banner = await acpClient.TestHandshakeAsync(
                    engine.AcpCommand,
                    engine.AcpArgs,
                    CreateLinkedTimeout(cancellationToken, TestTimeout).Token);
                sw.Stop();
                return new AiConnectionTestResult(true, $"连接成功 ({banner})", sw.ElapsedMilliseconds);
            }

            await InvokeOpenAiCompatibleAsync(
                engine,
                "Connection check.",
                "Reply with OK.",
                TestTimeout,
                overrideApiKey,
                cancellationToken);
            sw.Stop();
            return new AiConnectionTestResult(true, $"API 连接正常 ({engine.Model})", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new AiConnectionTestResult(false, ex.Message, sw.ElapsedMilliseconds);
        }
    }

    public async Task<string> GenerateSummaryAsync(
        AiReviewModel config,
        string sanitizedPayload,
        CancellationToken cancellationToken = default)
    {
        const string systemPrompt = "你是克制严谨的个人时间统计助手，严格基于用户提供的脱敏结构化摘要总结事实，不做主观心理或绩效臆测。";
        var prompt = AiReviewPayloadBuilder.BuildPrompt(sanitizedPayload);
        var result = await GenerateAsync(config, AiTaskKind.DailySummary, systemPrompt, prompt, cancellationToken);
        return result.Content;
    }

    private Task<string> InvokeEngineAsync(
        AiEngineProfileModel engine,
        string systemPrompt,
        string userPrompt,
        TimeSpan timeout,
        string? overrideApiKey,
        CancellationToken cancellationToken)
    {
        if (string.Equals(engine.Kind?.Trim(), "acp", StringComparison.OrdinalIgnoreCase))
        {
            var combinedPrompt = string.IsNullOrWhiteSpace(systemPrompt)
                ? userPrompt
                : $"{systemPrompt}\n\n{userPrompt}";

            if (_customAcpExecutor != null)
            {
                return _customAcpExecutor(engine, systemPrompt, userPrompt, cancellationToken);
            }

            var acpClient = new AcpProtocolClient();
            return acpClient.PromptAsync(
                engine.AcpCommand,
                engine.AcpArgs,
                combinedPrompt,
                CreateLinkedTimeout(cancellationToken, timeout).Token);
        }

        return InvokeOpenAiCompatibleAsync(engine, systemPrompt, userPrompt, timeout, overrideApiKey, cancellationToken);
    }

    private async Task<string> InvokeOpenAiCompatibleAsync(
        AiEngineProfileModel engine,
        string systemPrompt,
        string userPrompt,
        TimeSpan timeout,
        string? overrideApiKey,
        CancellationToken cancellationToken)
    {
        var endpoint = engine.Endpoint?.Trim().TrimEnd('/') ?? string.Empty;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("AI 接口地址无效，请检查 Endpoint 设置。");
        }

        var apiKey = !string.IsNullOrWhiteSpace(overrideApiKey)
            ? overrideApiKey.Trim()
            : OsCredentialStore.ReadEngineSecret(_credentialStore, engine.Id)?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(apiKey) && !baseUri.IsLoopback)
        {
            throw new InvalidOperationException("尚未配置该引擎的 API Key，请先在编辑弹窗中保存密钥。");
        }

        var model = string.IsNullOrWhiteSpace(engine.Model) ? "gpt-4o-mini" : engine.Model.Trim();
        var requestUrl = endpoint.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? endpoint
            : $"{endpoint}/chat/completions";

        using var bodyStream = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(bodyStream))
        {
            writer.WriteStartObject();
            writer.WriteString("model", model);
            writer.WriteNumber("temperature", 0.3);
            writer.WriteStartArray("messages");

            if (!string.IsNullOrWhiteSpace(systemPrompt))
            {
                writer.WriteStartObject();
                writer.WriteString("role", "system");
                writer.WriteString("content", systemPrompt);
                writer.WriteEndObject();
            }

            writer.WriteStartObject();
            writer.WriteString("role", "user");
            writer.WriteString("content", userPrompt);
            writer.WriteEndObject();

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUrl)
        {
            Content = new ByteArrayContent(bodyStream.ToArray())
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        if (!string.IsNullOrEmpty(apiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var timeoutCts = CreateLinkedTimeout(cancellationToken, timeout);
        using var response = await _httpClient.SendAsync(request, timeoutCts.Token);
        var responseText = await response.Content.ReadAsStringAsync(timeoutCts.Token);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"AI 接口返回错误 ({(int)response.StatusCode}): {TruncateError(responseText)}",
                null,
                response.StatusCode);
        }

        using var doc = JsonDocument.Parse(responseText);
        if (doc.RootElement.TryGetProperty("choices", out var choices) &&
            choices.ValueKind == JsonValueKind.Array &&
            choices.GetArrayLength() > 0)
        {
            var first = choices[0];
            if (first.TryGetProperty("message", out var msg) &&
                msg.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                var text = content.GetString()?.Trim();
                if (!string.IsNullOrEmpty(text))
                    return text;
            }
        }

        throw new InvalidOperationException("AI 接口未返回有效文本内容。");
    }

    private static CancellationTokenSource CreateLinkedTimeout(CancellationToken cancellationToken, TimeSpan timeout)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        return cts;
    }

    internal static List<string> ParseArguments(string? rawArgs)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(rawArgs))
            return result;

        var current = new StringBuilder();
        var inQuotes = false;
        var quoteChar = '\0';

        foreach (var ch in rawArgs.Trim())
        {
            if (inQuotes)
            {
                if (ch == quoteChar)
                {
                    inQuotes = false;
                }
                else
                {
                    current.Append(ch);
                }
            }
            else if (ch is '"' or '\'')
            {
                inQuotes = true;
                quoteChar = ch;
            }
            else if (char.IsWhiteSpace(ch))
            {
                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(ch);
            }
        }

        if (current.Length > 0)
            result.Add(current.ToString());

        return result;
    }

    private static string TruncateError(string raw)
    {
        var singleLine = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length > 180 ? singleLine[..180] + "…" : singleLine;
    }
}
