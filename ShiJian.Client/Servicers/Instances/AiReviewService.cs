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
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models.Config;

namespace ShiJian.Client.Servicers.Instances;

public sealed class AiReviewService : IAiReviewService
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _httpClient;
    private readonly ICredentialStore _credentialStore;

    public AiReviewService(HttpClient httpClient, ICredentialStore credentialStore)
    {
        _httpClient = httpClient;
        _credentialStore = credentialStore;
    }

    public Task<string> GenerateSummaryAsync(
        AiReviewModel config,
        string sanitizedPayload,
        CancellationToken cancellationToken = default)
    {
        if (!config.Enabled)
            throw new InvalidOperationException("AI 每日回顾整理尚未启用，请先在设置页开启。");

        var prompt = AiReviewPayloadBuilder.BuildPrompt(sanitizedPayload);
        return string.Equals(config.Provider?.Trim(), "acp", StringComparison.OrdinalIgnoreCase)
            ? InvokeAcpCliAsync(config, prompt, cancellationToken)
            : InvokeOpenAiCompatibleAsync(config, prompt, cancellationToken);
    }

    private async Task<string> InvokeOpenAiCompatibleAsync(
        AiReviewModel config,
        string prompt,
        CancellationToken cancellationToken)
    {
        var endpoint = config.Endpoint?.Trim().TrimEnd('/') ?? string.Empty;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("AI 接口地址无效，请检查设置中的 Endpoint。");
        }

        var apiKey = _credentialStore.ReadSecret(OsCredentialStore.AiReviewApiKeyTarget)?.Trim() ?? string.Empty;
        var isLoopback = baseUri.IsLoopback;
        if (string.IsNullOrEmpty(apiKey) && !isLoopback)
        {
            throw new InvalidOperationException("尚未配置 API Key，请先在设置 → AI 与 MCP 中保存密钥。");
        }

        var model = string.IsNullOrWhiteSpace(config.Model) ? "gpt-4o-mini" : config.Model.Trim();
        var requestUrl = endpoint.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? endpoint
            : $"{endpoint}/chat/completions";

        using var bodyStream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(bodyStream))
        {
            writer.WriteStartObject();
            writer.WriteString("model", model);
            writer.WriteNumber("temperature", 0.3);
            writer.WriteStartArray("messages");

            writer.WriteStartObject();
            writer.WriteString("role", "system");
            writer.WriteString("content", "你是克制严谨的个人时间统计助手，严格基于用户提供的脱敏结构化摘要总结事实，不做主观心理或绩效臆测。");
            writer.WriteEndObject();

            writer.WriteStartObject();
            writer.WriteString("role", "user");
            writer.WriteString("content", prompt);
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

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(RequestTimeout);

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

    private static async Task<string> InvokeAcpCliAsync(
        AiReviewModel config,
        string prompt,
        CancellationToken cancellationToken)
    {
        var command = config.AcpCommand?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(command))
            throw new InvalidOperationException("尚未配置本地 ACP / CLI 命令路径。");

        var psi = new ProcessStartInfo(command)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in ParseArguments(config.AcpArgs))
            psi.ArgumentList.Add(arg);

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"无法启动本地命令：{command}");

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(RequestTimeout);

        await using (var stdin = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false)))
        {
            await stdin.WriteAsync(prompt);
            await stdin.FlushAsync();
        }

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = proc.StandardError.ReadToEndAsync(timeoutCts.Token);

        await proc.WaitForExitAsync(timeoutCts.Token);
        var stdout = (await stdoutTask).Trim();
        var stderr = (await stderrTask).Trim();

        if (proc.ExitCode != 0)
        {
            var detail = string.IsNullOrEmpty(stderr) ? $"退出码 {proc.ExitCode}" : TruncateError(stderr);
            throw new InvalidOperationException($"本地 ACP / CLI 执行失败：{detail}");
        }

        if (string.IsNullOrEmpty(stdout))
            throw new InvalidOperationException("本地 ACP / CLI 未输出整理结果。");

        return stdout;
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
