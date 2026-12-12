using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Servicers.Instances;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models.Config;
using Xunit;

namespace ShiJian.Tests;

public sealed class AiEnginePhase1Tests
{
    private sealed class FakeCredentialStore : ICredentialStore
    {
        private readonly Dictionary<string, string> _secrets = new(StringComparer.OrdinalIgnoreCase);

        public string? ReadSecret(string targetName) =>
            _secrets.TryGetValue(targetName, out var value) ? value : null;

        public void WriteSecret(string targetName, string secret) =>
            _secrets[targetName] = secret;

        public void DeleteSecret(string targetName) =>
            _secrets.Remove(targetName);

        public bool HasSecret(string targetName) =>
            _secrets.TryGetValue(targetName, out var value) && !string.IsNullOrEmpty(value);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }

    [Fact]
    public void EnsureMigrated_UpgradesLegacyConfigsAndLeavesFreshConfigEmpty()
    {
        var fresh = new AiReviewModel();
        fresh.EnsureMigrated();
        Assert.Empty(fresh.Engines);

        var legacyAcp = new AiReviewModel
        {
            Enabled = true,
            Provider = "acp",
            AcpCommand = "opencode",
            AcpArgs = "acp"
        };
        legacyAcp.EnsureMigrated();
        Assert.Single(legacyAcp.Engines);
        Assert.Equal("legacy-acp", legacyAcp.Engines[0].Id);
        Assert.Equal("acp", legacyAcp.Engines[0].Kind);
        Assert.Equal("opencode", legacyAcp.Engines[0].AcpCommand);
        Assert.Equal("legacy-acp", legacyAcp.PrimaryEngineId);

        var legacyOpenAi = new AiReviewModel
        {
            Enabled = false,
            Provider = "openai",
            Endpoint = "https://api.deepseek.com/v1",
            Model = "deepseek-chat"
        };
        legacyOpenAi.EnsureMigrated();
        Assert.Single(legacyOpenAi.Engines);
        Assert.Equal("legacy-openai", legacyOpenAi.Engines[0].Id);
        Assert.Equal("openai", legacyOpenAi.Engines[0].Kind);
        Assert.Equal("deepseek-chat", legacyOpenAi.Engines[0].Model);
    }

    [Fact]
    public void ResolveEngineChain_RoutesByTaskKindAndRespectsFallback()
    {
        var config = new AiReviewModel
        {
            Enabled = true,
            PrimaryEngineId = "eng-primary",
            DailyEngineId = "eng-daily",
            DeepReportEngineId = "eng-deep",
            EnableFallback = true,
            Engines =
            [
                new AiEngineProfileModel { Id = "eng-primary", Name = "Primary", Kind = "openai", Enabled = true },
                new AiEngineProfileModel { Id = "eng-daily", Name = "Daily", Kind = "acp", Enabled = true },
                new AiEngineProfileModel { Id = "eng-deep", Name = "Deep", Kind = "openai", Enabled = true },
                new AiEngineProfileModel { Id = "eng-disabled", Name = "Off", Kind = "openai", Enabled = false }
            ]
        };

        var dailyChain = new AiReviewService(new HttpClient(), new FakeCredentialStore())
            .ResolveEngineChain(config, AiTaskKind.DailySummary);
        Assert.Equal(["eng-daily", "eng-primary", "eng-deep"], dailyChain.Select(e => e.Id).ToArray());

        var deepChain = new AiReviewService(new HttpClient(), new FakeCredentialStore())
            .ResolveEngineChain(config, AiTaskKind.DeepReport);
        Assert.Equal(["eng-deep", "eng-primary", "eng-daily"], deepChain.Select(e => e.Id).ToArray());

        config.EnableFallback = false;
        var strictDaily = new AiReviewService(new HttpClient(), new FakeCredentialStore())
            .ResolveEngineChain(config, AiTaskKind.DailySummary);
        Assert.Equal(["eng-daily", "eng-primary"], strictDaily.Select(e => e.Id).ToArray());
    }

    [Fact]
    public async Task GenerateAsync_FallsBackFromFailingApiEngineToAcpEngine()
    {
        var store = new FakeCredentialStore();
        store.WriteSecret(OsCredentialStore.GetEngineApiKeyTarget("api-1"), "test-secret");

        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("upstream down", Encoding.UTF8, "text/plain")
            });
        using var http = new HttpClient(handler);

        var service = new AiReviewService(
            http,
            store,
            (engine, _, _, _) => Task.FromResult($"ACP[{engine.Name}] OK"));

        var config = new AiReviewModel
        {
            Enabled = true,
            PrimaryEngineId = "api-1",
            EnableFallback = true,
            Engines =
            [
                new AiEngineProfileModel
                {
                    Id = "api-1",
                    Name = "Broken API",
                    Kind = "openai",
                    Enabled = true,
                    Endpoint = "https://api.example.com/v1",
                    Model = "gpt-4o-mini"
                },
                new AiEngineProfileModel
                {
                    Id = "acp-1",
                    Name = "Local ACP",
                    Kind = "acp",
                    Enabled = true,
                    AcpCommand = "opencode",
                    AcpArgs = "acp"
                }
            ]
        };

        var result = await service.GenerateAsync(
            config,
            AiTaskKind.DailySummary,
            "sys",
            "usr",
            TestContext.Current.CancellationToken);

        Assert.True(result.UsedFallback);
        Assert.Equal("acp-1", result.EngineId);
        Assert.Equal("acp", result.EngineKind);
        Assert.Equal("ACP[Local ACP] OK", result.Content);
    }

    [Fact]
    public async Task AcpProtocolClient_ExecutesInitializeSessionPromptAndCollectsStreamChunks()
    {
        var sentLines = new StringWriter();
        var serverOutput = new StringBuilder();
        serverOutput.AppendLine("non-json startup banner");
        serverOutput.AppendLine("""{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":1,"agentInfo":{"name":"opencode","version":"1.0"}}}""");
        serverOutput.AppendLine("""{"jsonrpc":"2.0","id":2,"result":{"sessionId":"sess-42"}}""");
        serverOutput.AppendLine("""{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"sess-42","update":{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":"今日专注深度"}}}}""");
        serverOutput.AppendLine("""{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"sess-42","update":{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":"显著提升。"}}}}""");
        serverOutput.AppendLine("""{"jsonrpc":"2.0","id":3,"result":{"stopReason":"end_turn"}}""");

        using var reader = new StringReader(serverOutput.ToString());
        var text = await AcpProtocolClient.ExecuteSessionAsync(
            sentLines,
            reader,
            "D:\\Projects\\Taix",
            "分析今日活动",
            TestContext.Current.CancellationToken);

        Assert.Equal("今日专注深度显著提升。", text);

        var outgoing = sentLines.ToString();
        Assert.Contains("\"method\":\"initialize\"", outgoing);
        Assert.Contains("\"method\":\"session/new\"", outgoing);
        Assert.Contains("\"method\":\"session/prompt\"", outgoing);
        Assert.Contains("\"sessionId\":\"sess-42\"", outgoing);
    }

    [Fact]
    public void AcpAgentDetector_FindsExecutablesAndDeduplicates()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "shijian_acp_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var openCodePath = Path.Combine(tempDir, "opencode.cmd");
            var geminiPath = Path.Combine(tempDir, "gemini.exe");
            File.WriteAllText(openCodePath, "@echo off");
            File.WriteAllText(geminiPath, "stub");

            var detected = AcpAgentDetector.DetectInDirectories([tempDir, tempDir], isWindows: true);
            Assert.Equal(2, detected.Count);
            Assert.Contains(detected, a => a.Id == "acp-opencode" && a.Args == "acp");
            Assert.Contains(detected, a => a.Id == "acp-gemini" && a.Args == "--experimental-acp");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
