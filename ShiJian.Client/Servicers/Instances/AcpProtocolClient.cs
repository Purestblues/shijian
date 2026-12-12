using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ShiJian.Client.Servicers.Instances;

/// <summary>
/// 标准 Agent Client Protocol (ACP) JSON-RPC over stdio 客户端。
/// 协议流程：initialize -> (可选 test 返回) -> session/new -> session/prompt (读取 session/update 流)。
/// </summary>
public sealed class AcpProtocolClient
{
    private const int ProtocolVersion = 1;

    public async Task<string> TestHandshakeAsync(
        string command,
        string rawArgs,
        CancellationToken cancellationToken = default)
    {
        using var proc = StartProcess(command, rawArgs);
        try
        {
            var banner = await InitializeOnlyAsync(
                proc.StandardInput,
                proc.StandardOutput,
                cancellationToken);
            return banner;
        }
        finally
        {
            await ShutdownProcessAsync(proc);
        }
    }

    public async Task<string> PromptAsync(
        string command,
        string rawArgs,
        string prompt,
        CancellationToken cancellationToken = default)
    {
        using var proc = StartProcess(command, rawArgs);
        try
        {
            var cwd = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(cwd))
                cwd = AppContext.BaseDirectory;

            var stderrTask = proc.StandardError.ReadToEndAsync(CancellationToken.None);
            var result = await ExecuteSessionAsync(
                proc.StandardInput,
                proc.StandardOutput,
                cwd,
                prompt,
                cancellationToken);

            if (string.IsNullOrWhiteSpace(result))
            {
                var stderr = (await stderrTask).Trim();
                if (!string.IsNullOrEmpty(stderr))
                    throw new InvalidOperationException($"ACP 代理未输出内容：{Truncate(stderr)}");
                throw new InvalidOperationException("ACP 代理未返回有效内容。");
            }

            return result;
        }
        finally
        {
            await ShutdownProcessAsync(proc);
        }
    }

    internal static async Task<string> InitializeOnlyAsync(
        TextWriter input,
        TextReader output,
        CancellationToken cancellationToken)
    {
        await WriteJsonRpcLineAsync(input, writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            writer.WriteNumber("id", 1);
            writer.WriteString("method", "initialize");
            writer.WriteStartObject("params");
            writer.WriteNumber("protocolVersion", ProtocolVersion);
            writer.WriteStartObject("clientCapabilities");
            writer.WriteEndObject();
            writer.WriteStartObject("clientInfo");
            writer.WriteString("name", "ShiJian");
            writer.WriteString("version", "2.0");
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        });

        using var initDoc = await ReadResponseForIdAsync(output, 1, null, cancellationToken);
        if (initDoc.RootElement.TryGetProperty("result", out var result) &&
            result.TryGetProperty("agentInfo", out var agentInfo))
        {
            var name = agentInfo.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String
                ? n.GetString()
                : null;
            var version = agentInfo.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
            if (!string.IsNullOrWhiteSpace(name))
            {
                return string.IsNullOrWhiteSpace(version) ? name : $"{name} {version}";
            }
        }

        return "ACP 协议握手成功";
    }

    internal static async Task<string> ExecuteSessionAsync(
        TextWriter input,
        TextReader output,
        string cwd,
        string prompt,
        CancellationToken cancellationToken)
    {
        await InitializeOnlyAsync(input, output, cancellationToken);

        await WriteJsonRpcLineAsync(input, writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            writer.WriteNumber("id", 2);
            writer.WriteString("method", "session/new");
            writer.WriteStartObject("params");
            writer.WriteString("cwd", cwd);
            writer.WriteStartArray("mcpServers");
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
        });

        string sessionId;
        using (var sessionDoc = await ReadResponseForIdAsync(output, 2, null, cancellationToken))
        {
            if (!sessionDoc.RootElement.TryGetProperty("result", out var result) ||
                !result.TryGetProperty("sessionId", out var sidProp) ||
                sidProp.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(sidProp.GetString()))
            {
                throw new InvalidOperationException("ACP 代理 session/new 响应缺少 sessionId。");
            }

            sessionId = sidProp.GetString()!;
        }

        await WriteJsonRpcLineAsync(input, writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", "2.0");
            writer.WriteNumber("id", 3);
            writer.WriteString("method", "session/prompt");
            writer.WriteStartObject("params");
            writer.WriteString("sessionId", sessionId);
            writer.WriteStartArray("prompt");
            writer.WriteStartObject();
            writer.WriteString("type", "text");
            writer.WriteString("text", prompt);
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
        });

        var chunks = new StringBuilder();
        using var promptDoc = await ReadResponseForIdAsync(output, 3, chunks, cancellationToken);
        var collected = chunks.ToString().Trim();
        if (!string.IsNullOrEmpty(collected))
            return collected;

        // 部分轻量 ACP 代理会在 prompt 响应 result 中直接带回文本
        if (promptDoc.RootElement.TryGetProperty("result", out var promptResult))
        {
            var direct = ExtractTextFromElement(promptResult);
            if (!string.IsNullOrEmpty(direct))
                return direct;
        }

        return string.Empty;
    }

    private static async Task<JsonDocument> ReadResponseForIdAsync(
        TextReader output,
        int expectedId,
        StringBuilder? chunkSink,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = await output.ReadLineAsync(cancellationToken);
            if (line == null)
            {
                throw new InvalidOperationException($"ACP 代理提前关闭输出流（等待响应 id={expectedId}）。");
            }

            var trimmed = line.Trim();
            if (trimmed.Length == 0 || !trimmed.StartsWith('{'))
                continue;

            JsonDocument? doc = null;
            try
            {
                doc = JsonDocument.Parse(trimmed);
            }
            catch (JsonException)
            {
                continue;
            }

            var root = doc.RootElement;
            if (root.TryGetProperty("method", out var methodProp) &&
                methodProp.ValueKind == JsonValueKind.String &&
                string.Equals(methodProp.GetString(), "session/update", StringComparison.Ordinal))
            {
                if (chunkSink != null &&
                    root.TryGetProperty("params", out var @params) &&
                    @params.TryGetProperty("update", out var update))
                {
                    AppendUpdateChunk(update, chunkSink);
                }

                doc.Dispose();
                continue;
            }

            if (root.TryGetProperty("id", out var idProp) &&
                idProp.ValueKind == JsonValueKind.Number &&
                idProp.TryGetInt32(out var msgId) &&
                msgId == expectedId)
            {
                if (root.TryGetProperty("error", out var errorProp) && errorProp.ValueKind != JsonValueKind.Null)
                {
                    var errMsg = errorProp.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.String
                        ? msgEl.GetString()
                        : errorProp.GetRawText();
                    doc.Dispose();
                    throw new InvalidOperationException($"ACP 代理返回错误：{Truncate(errMsg ?? "未知错误")}");
                }

                return doc;
            }

            doc.Dispose();
        }
    }

    private static void AppendUpdateChunk(JsonElement update, StringBuilder sink)
    {
        if (update.TryGetProperty("sessionUpdate", out var kindProp) &&
            kindProp.ValueKind == JsonValueKind.String)
        {
            var kind = kindProp.GetString();
            if (!string.Equals(kind, "agent_message_chunk", StringComparison.Ordinal) &&
                !string.Equals(kind, "agent_message", StringComparison.Ordinal))
            {
                return;
            }
        }

        if (update.TryGetProperty("content", out var content))
        {
            var text = ExtractTextFromElement(content);
            if (!string.IsNullOrEmpty(text))
                sink.Append(text);
        }
        else if (update.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
        {
            sink.Append(textProp.GetString());
        }
    }

    private static string? ExtractTextFromElement(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.String)
            return el.GetString();

        if (el.ValueKind == JsonValueKind.Object)
        {
            if (el.TryGetProperty("type", out var typeProp) &&
                typeProp.ValueKind == JsonValueKind.String &&
                !string.Equals(typeProp.GetString(), "text", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (el.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
                return textProp.GetString();

            if (el.TryGetProperty("content", out var inner))
                return ExtractTextFromElement(inner);
        }
        else if (el.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var item in el.EnumerateArray())
            {
                var part = ExtractTextFromElement(item);
                if (!string.IsNullOrEmpty(part))
                    sb.Append(part);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        return null;
    }

    private static async Task WriteJsonRpcLineAsync(TextWriter input, Action<Utf8JsonWriter> writeAction)
    {
        using var ms = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(ms))
        {
            writeAction(writer);
        }

        var line = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
        await input.WriteLineAsync(line);
        await input.FlushAsync();
    }

    private static Process StartProcess(string command, string rawArgs)
    {
        var trimmedCmd = command?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedCmd))
            throw new InvalidOperationException("ACP 代理命令路径不能为空。");

        var resolved = AcpAgentDetector.ResolveCommandPath(trimmedCmd) ?? trimmedCmd;
        var parsedArgs = AiReviewService.ParseArguments(rawArgs);

        ProcessStartInfo psi;
        if (OperatingSystem.IsWindows() &&
            (resolved.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
             resolved.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)))
        {
            psi = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("/d");
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(resolved);
            foreach (var arg in parsedArgs)
                psi.ArgumentList.Add(arg);
        }
        else
        {
            psi = new ProcessStartInfo(resolved)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var arg in parsedArgs)
                psi.ArgumentList.Add(arg);
        }

        return Process.Start(psi)
            ?? throw new InvalidOperationException($"无法启动 ACP 代理：{resolved}");
    }

    private static async Task ShutdownProcessAsync(Process proc)
    {
        try
        {
            try { proc.StandardInput.Close(); } catch { }
            using var waitCts = new CancellationTokenSource(1500);
            try
            {
                await proc.WaitForExitAsync(waitCts.Token);
            }
            catch
            {
                if (!proc.HasExited)
                    proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }

    private static string Truncate(string raw)
    {
        var single = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return single.Length > 180 ? single[..180] + "…" : single;
    }
}
