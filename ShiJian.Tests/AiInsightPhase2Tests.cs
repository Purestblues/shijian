using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Servicers.Instances;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Event;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Servicers.Interfaces;
using Xunit;

namespace ShiJian.Tests;

public sealed class AiInsightPhase2Tests
{
    private sealed class StubAppConfig(ConfigModel config) : IAppConfig
    {
        public event EventHandler<ConfigChangedEventArgs>? ConfigChanged { add { } remove { } }
        public ConfigModel GetConfig() => config;
        public Task LoadAsync() => Task.CompletedTask;
        public Task SaveAsync() => Task.CompletedTask;
    }

    private sealed class FakeAiReviewService : IAiReviewService
    {
        public int CallCount { get; private set; }
        public AiTaskKind? LastTaskKind { get; private set; }

        public IReadOnlyList<AiEngineProfileModel> ResolveEngineChain(AiReviewModel config, AiTaskKind taskKind) =>
            [new AiEngineProfileModel { Id = "test-api", Name = "TestAPI", Kind = "openai", Enabled = true }];

        public Task<AiGenerationResult> GenerateAsync(
            AiReviewModel config,
            AiTaskKind taskKind,
            string systemPrompt,
            string userPrompt,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastTaskKind = taskKind;
            var json = """
                ```json
                {
                  "schemaVersion": 1,
                  "headline": "深度开发主导今日节奏",
                  "summary": "专注时长显著高于近7日均值。",
                  "rhythmTag": "深度专注",
                  "highlights": [],
                  "insights": [],
                  "recommendations": ["保持上午深度块"]
                }
                ```
                """;
            return Task.FromResult(new AiGenerationResult(json, "test-api", "TestAPI", "openai", false));
        }

        public Task<AiConnectionTestResult> TestEngineAsync(
            AiEngineProfileModel engine,
            string? overrideApiKey = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new AiConnectionTestResult(true, "OK", 10));

        public Task<string> GenerateSummaryAsync(AiReviewModel config, string sanitizedPayload, CancellationToken cancellationToken = default) =>
            Task.FromResult(string.Empty);
    }

    private sealed class MockServerHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }

    [Fact]
    public void ShouldRefreshDailyReport_HonorsActivityThresholdAndIncrementalDelta()
    {
        var cfg = new AiReviewModel { Enabled = true, DailyRefreshMinMinutes = 30 };

        // 首次低于 300s 不自动触发
        Assert.False(AiInsightScheduler.ShouldRefreshDailyReport(
            null,
            new AiBehaviorFeaturePackModel { TotalActiveSeconds = 180 },
            cfg,
            isToday: true,
            forceRefresh: false));

        // 首次 >= 300s 触发
        Assert.True(AiInsightScheduler.ShouldRefreshDailyReport(
            null,
            new AiBehaviorFeaturePackModel { TotalActiveSeconds = 600 },
            cfg,
            isToday: true,
            forceRefresh: false));

        // 今日已有缓存，新增活动未达 30 分钟且指纹未变 -> 不重复触发
        var cached = new AiInsightReportDataModel
        {
            SourceActiveSeconds = 3600,
            SourceFingerprint = "fp1",
            ContentJson = """{"headline":"ok"}"""
        };
        Assert.False(AiInsightScheduler.ShouldRefreshDailyReport(
            cached,
            new AiBehaviorFeaturePackModel { TotalActiveSeconds = 4200, SourceFingerprint = "fp1" },
            cfg,
            isToday: true,
            forceRefresh: false));

        // 今日新增 >= 1800s -> 触发增量刷新
        Assert.True(AiInsightScheduler.ShouldRefreshDailyReport(
            cached,
            new AiBehaviorFeaturePackModel { TotalActiveSeconds = 5400, SourceFingerprint = "fp2" },
            cfg,
            isToday: true,
            forceRefresh: false));
    }

    [Fact]
    public async Task EnsureDailyReportAsync_UsesCacheThenRefreshesAndPersistsExtractedJson()
    {
        string? storedReportJson = null;

        var handler = new MockServerHandler(req =>
        {
            var path = req.RequestUri?.AbsolutePath ?? string.Empty;
            if (path == "/api/activity/ai/features")
            {
                var payload = $$"""
                    {
                      "code": 0,
                      "message": "ok",
                      "data": {
                        "reportKind": "daily",
                        "startDate": "2026-12-12",
                        "endDate": "2026-12-12",
                        "timezone": "{{TimeZoneInfo.Local.Id.Replace("\\", "\\\\")}}",
                        "sourceFingerprint": "fp-100",
                        "totalActiveSeconds": 3600,
                        "activeDays": 1,
                        "avgDailySeconds": 3600,
                        "focusScore": 82,
                        "deepFocusBlockCount": 1,
                        "deepFocusSeconds": 2400,
                        "contextSwitchCount": 3,
                        "switchesPerActiveHour": 3.0,
                        "shortBurstCount": 1,
                        "slotDistribution": [],
                        "hourlySeconds": [],
                        "dailySeries": [],
                        "categoryComparisons": [],
                        "topApps": [],
                        "topDomains": [],
                        "baselineComparison": {
                          "baselineDays": 5,
                          "baselineAvgDailySeconds": 3000,
                          "totalDeltaPercent": 20.0,
                          "firstActiveShiftMinutes": -15,
                          "lastActiveShiftMinutes": 0,
                          "focusScoreDelta": 5
                        },
                        "titleCues": []
                      }
                    }
                    """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
            }

            if (path == "/api/activity/ai/report" && req.Method == HttpMethod.Get)
            {
                var dataPart = storedReportJson ?? "null";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"code":0,"message":"ok","data":{{dataPart}}}""", Encoding.UTF8, "application/json")
                };
            }

            if (path == "/api/activity/ai/report" && req.Method == HttpMethod.Put)
            {
                var reqBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                using var doc = JsonDocument.Parse(reqBody);
                var root = doc.RootElement;
                storedReportJson = JsonSerializer.Serialize(new
                {
                    id = 1,
                    reportKey = root.GetProperty("reportKey").GetString(),
                    reportKind = root.GetProperty("reportKind").GetString(),
                    startDate = root.GetProperty("startDate").GetString(),
                    endDate = root.GetProperty("endDate").GetString(),
                    timezone = root.GetProperty("timeZone").GetString(),
                    sourceFingerprint = root.GetProperty("sourceFingerprint").GetString(),
                    sourceActiveSeconds = root.GetProperty("sourceActiveSeconds").GetInt64(),
                    engineId = root.GetProperty("engineId").GetString(),
                    engineName = root.GetProperty("engineName").GetString(),
                    engineKind = root.GetProperty("engineKind").GetString(),
                    schemaVersion = root.GetProperty("schemaVersion").GetInt32(),
                    contentJson = root.GetProperty("contentJson").GetString(),
                    generatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                    updatedAtUtc = DateTimeOffset.UtcNow.ToString("O")
                });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"code":0,"message":"ok","data":{{storedReportJson}}}""", Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:37091/") };
        var api = new ShiJianApiClient(http);
        var ai = new FakeAiReviewService();
        var cfg = new ConfigModel
        {
            AiReview = new AiReviewModel
            {
                Enabled = true,
                AutoAnalyzeDaily = true,
                Engines = [new AiEngineProfileModel { Id = "test-api", Name = "TestAPI", Kind = "openai", Enabled = true }]
            }
        };

        var scheduler = new AiInsightScheduler(api, new StubAppConfig(cfg), ai);

        // 第一次：无缓存，调用特征接口 + AI + 持久化（自动剥离 markdown code fence）
        var first = await scheduler.EnsureDailyReportAsync(
            new DateTime(2026, 12, 12),
            forceRefresh: false,
            TestContext.Current.CancellationToken);

        Assert.True(first.GeneratedFresh);
        Assert.Equal(1, ai.CallCount);
        Assert.Equal(AiTaskKind.DailySummary, ai.LastTaskKind);
        Assert.NotNull(first.Report);
        Assert.StartsWith("{", first.Report!.ContentJson);
        Assert.Contains("深度开发主导今日节奏", first.Report.ContentJson);

        // 第二次：指纹一致且已缓存 -> 零 AI 调用直接命中
        var second = await scheduler.EnsureDailyReportAsync(
            new DateTime(2026, 12, 12),
            forceRefresh: false,
            TestContext.Current.CancellationToken);

        Assert.False(second.GeneratedFresh);
        Assert.Equal(1, ai.CallCount);
    }

    [Fact]
    public void ExtractJsonObject_UnwrapsMarkdownFenceAndRejectsInvalidText()
    {
        var wrapped = "好的，分析如下：\n```json\n{\"headline\":\"效率提升\",\"summary\":\"持续专注\"}\n```";
        var extracted = AiInsightPromptBuilder.ExtractJsonObject(wrapped);
        Assert.NotNull(extracted);
        Assert.Contains("\"headline\":\"效率提升\"", extracted);

        Assert.Null(AiInsightPromptBuilder.ExtractJsonObject("not json at all"));
    }
}
