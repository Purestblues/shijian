using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Logging;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Servicers.Interfaces;

namespace ShiJian.Client.Servicers.Instances;

public sealed class AiInsightScheduler : IAiInsightScheduler
{
    private const int MinFirstReportSeconds = 300;
    private const int MinWeeklyReportSeconds = 1800;
    private static readonly TimeSpan AutoFailureBackoff = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BackgroundCheckInterval = TimeSpan.FromMinutes(15);

    private readonly IShiJianApiClient _apiClient;
    private readonly IAppConfig _appConfig;
    private readonly IAiReviewService _aiReviewService;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keyLocks = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _failureCooldowns = new(StringComparer.Ordinal);

    private CancellationTokenSource? _bgCts;
    private Task? _bgTask;

    public event EventHandler<AiInsightReportDataModel>? ReportUpdated;

    public AiInsightScheduler(
        IShiJianApiClient apiClient,
        IAppConfig appConfig,
        IAiReviewService aiReviewService)
    {
        _apiClient = apiClient;
        _appConfig = appConfig;
        _aiReviewService = aiReviewService;
    }

    public static string BuildDailyReportKey(DateTime date, string? timezone) =>
        $"daily:{date:yyyy-MM-dd}:{(string.IsNullOrWhiteSpace(timezone) ? TimeZoneInfo.Local.Id : timezone.Trim())}";

    public static string BuildWeeklyReportKey(DateTime endDate, string? timezone)
    {
        var startDate = endDate.Date.AddDays(-6);
        var tz = string.IsNullOrWhiteSpace(timezone) ? TimeZoneInfo.Local.Id : timezone.Trim();
        return $"weekly:{startDate:yyyy-MM-dd}:{endDate:yyyy-MM-dd}:{tz}";
    }

    public static bool ShouldRefreshDailyReport(
        AiInsightReportDataModel? cached,
        AiBehaviorFeaturePackModel features,
        AiReviewModel config,
        bool isToday,
        bool forceRefresh)
    {
        if (features.TotalActiveSeconds <= 0)
            return false;

        if (forceRefresh)
            return true;

        if (cached == null || string.IsNullOrWhiteSpace(cached.ContentJson))
            return features.TotalActiveSeconds >= MinFirstReportSeconds;

        if (isToday)
        {
            var deltaThreshold = Math.Clamp(config.DailyRefreshMinMinutes, 5, 720) * 60L;
            var addedSeconds = features.TotalActiveSeconds - cached.SourceActiveSeconds;
            if (addedSeconds >= deltaThreshold)
                return true;

            // 若开启/关闭了窗口或网页标题权限导致指纹变更且已有显著活动，也允许刷新
            return !string.Equals(cached.SourceFingerprint, features.SourceFingerprint, StringComparison.Ordinal) &&
                   addedSeconds >= 60;
        }

        return !string.Equals(cached.SourceFingerprint, features.SourceFingerprint, StringComparison.Ordinal);
    }

    public static bool ShouldRefreshWeeklyReport(
        AiInsightReportDataModel? cached,
        AiBehaviorFeaturePackModel features,
        bool forceRefresh,
        DateTimeOffset? nowUtc = null)
    {
        if (features.TotalActiveSeconds <= 0)
            return false;

        if (forceRefresh)
            return true;

        if (cached == null || string.IsNullOrWhiteSpace(cached.ContentJson))
            return features.TotalActiveSeconds >= MinWeeklyReportSeconds;

        if (!string.Equals(cached.SourceFingerprint, features.SourceFingerprint, StringComparison.Ordinal))
        {
            var referenceNow = nowUtc ?? DateTimeOffset.UtcNow;
            if (!DateTimeOffset.TryParse(cached.GeneratedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var generatedAt))
                return true;

            var elapsed = referenceNow - generatedAt;
            var added = Math.Abs(features.TotalActiveSeconds - cached.SourceActiveSeconds);
            return elapsed >= TimeSpan.FromHours(12) || added >= 3600;
        }

        return false;
    }

    public void Start()
    {
        if (_bgTask != null) return;
        _bgCts = new CancellationTokenSource();
        _bgTask = Task.Run(() => RunBackgroundLoopAsync(_bgCts.Token));
    }

    public void Stop()
    {
        if (_bgCts == null) return;
        try
        {
            _bgCts.Cancel();
        }
        catch
        {
        }
        finally
        {
            _bgCts.Dispose();
            _bgCts = null;
            _bgTask = null;
        }
    }

    public Task<AiInsightEnsureResult> EnsureDailyReportAsync(
        DateTime date,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default) =>
        EnsureReportInternalAsync(
            kind: "daily",
            targetDate: date.Date,
            days: 1,
            forceRefresh: forceRefresh,
            cancellationToken: cancellationToken);

    public Task<AiInsightEnsureResult> EnsureWeeklyReportAsync(
        DateTime endDate,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default) =>
        EnsureReportInternalAsync(
            kind: "weekly",
            targetDate: endDate.Date,
            days: 7,
            forceRefresh: forceRefresh,
            cancellationToken: cancellationToken);

    public Task<List<AiInsightReportDataModel>> ListReportsAsync(
        string? kind = null,
        int limit = 20,
        CancellationToken cancellationToken = default) =>
        _apiClient.ListAiReportsAsync(kind, limit, cancellationToken);

    private async Task<AiInsightEnsureResult> EnsureReportInternalAsync(
        string kind,
        DateTime targetDate,
        int days,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        var features = await _apiClient.GetAiFeaturePackAsync(kind, targetDate, days, cancellationToken);
        var reportKey = string.Equals(kind, "weekly", StringComparison.OrdinalIgnoreCase)
            ? BuildWeeklyReportKey(targetDate, features.TimeZone)
            : BuildDailyReportKey(targetDate, features.TimeZone);

        var gate = _keyLocks.GetOrAdd(reportKey, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var cached = await _apiClient.GetAiReportAsync(reportKey, cancellationToken);
            var cfg = _appConfig.GetConfig().AiReview ?? new AiReviewModel();

            if (!cfg.Enabled)
            {
                return new AiInsightEnsureResult(features, cached, false, null);
            }

            if (!forceRefresh)
            {
                if (string.Equals(kind, "daily", StringComparison.OrdinalIgnoreCase) && !cfg.AutoAnalyzeDaily)
                    return new AiInsightEnsureResult(features, cached, false, null);
                if (string.Equals(kind, "weekly", StringComparison.OrdinalIgnoreCase) && !cfg.AutoAnalyzeWeekly)
                    return new AiInsightEnsureResult(features, cached, false, null);
            }

            var isToday = targetDate.Date == DateTime.Today;
            var needsRefresh = string.Equals(kind, "weekly", StringComparison.OrdinalIgnoreCase)
                ? ShouldRefreshWeeklyReport(cached, features, forceRefresh)
                : ShouldRefreshDailyReport(cached, features, cfg, isToday, forceRefresh);

            if (!needsRefresh)
            {
                return new AiInsightEnsureResult(features, cached, false, null);
            }

            if (!forceRefresh &&
                _failureCooldowns.TryGetValue(reportKey, out var blockedUntil) &&
                DateTimeOffset.UtcNow < blockedUntil)
            {
                return new AiInsightEnsureResult(features, cached, false, null);
            }

            var taskKind = string.Equals(kind, "weekly", StringComparison.OrdinalIgnoreCase)
                ? AiTaskKind.DeepReport
                : AiTaskKind.DailySummary;

            if (_aiReviewService.ResolveEngineChain(cfg, taskKind).Count == 0)
            {
                return new AiInsightEnsureResult(features, cached, false,
                    forceRefresh ? "尚未启用任何 AI 引擎，请先在设置 → AI 与 MCP 中添加引擎。" : null);
            }

            try
            {
                var systemPrompt = AiInsightPromptBuilder.BuildSystemPrompt(kind);
                var userPrompt = AiInsightPromptBuilder.BuildUserPrompt(features);
                var generation = await _aiReviewService.GenerateAsync(
                    cfg,
                    taskKind,
                    systemPrompt,
                    userPrompt,
                    cancellationToken);

                var jsonPayload = AiInsightPromptBuilder.ExtractJsonObject(generation.Content)
                    ?? WrapFallbackPlainTextAsJson(generation.Content);

                var saved = await _apiClient.SaveAiReportAsync(new SaveAiInsightReportRequest
                {
                    ReportKey = reportKey,
                    ReportKind = kind,
                    StartDate = features.StartDate,
                    EndDate = features.EndDate,
                    TimeZone = features.TimeZone,
                    SourceFingerprint = features.SourceFingerprint,
                    SourceActiveSeconds = features.TotalActiveSeconds,
                    EngineId = generation.EngineId,
                    EngineName = generation.EngineName,
                    EngineKind = generation.EngineKind,
                    SchemaVersion = 1,
                    ContentJson = jsonPayload
                }, cancellationToken);

                _failureCooldowns.TryRemove(reportKey, out _);
                ReportUpdated?.Invoke(this, saved);
                return new AiInsightEnsureResult(features, saved, true, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _failureCooldowns[reportKey] = DateTimeOffset.UtcNow + AutoFailureBackoff;
                Logger.Warn($"主动 AI 分析 [{reportKey}] 失败: {ex.Message}");
                return new AiInsightEnsureResult(features, cached, false, ex.Message);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task RunBackgroundLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            // 启动后延迟 25 秒，避免抢占首屏加载资源
            await Task.Delay(TimeSpan.FromSeconds(25), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await RunPeriodicTickAsync(cancellationToken);

        using var timer = new PeriodicTimer(BackgroundCheckInterval);
        while (!cancellationToken.IsCancellationRequested && await timer.WaitForNextTickAsync(cancellationToken))
        {
            await RunPeriodicTickAsync(cancellationToken);
        }
    }

    private async Task RunPeriodicTickAsync(CancellationToken cancellationToken)
    {
        try
        {
            var cfg = _appConfig.GetConfig().AiReview;
            if (cfg is not { Enabled: true })
                return;

            var today = DateTime.Today;
            if (cfg.AutoAnalyzeDaily)
            {
                await EnsureDailyReportAsync(today, forceRefresh: false, cancellationToken);
            }

            if (cfg.AutoAnalyzeWeekly)
            {
                await EnsureWeeklyReportAsync(today, forceRefresh: false, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn($"后台 AI 周期分析异常: {ex.Message}");
        }
    }

    private static string WrapFallbackPlainTextAsJson(string rawText)
    {
        var summary = (rawText ?? string.Empty).Trim();
        if (summary.Length > 400)
            summary = summary[..400] + "…";

        using var ms = new System.IO.MemoryStream();
        using (var w = new System.Text.Json.Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteNumber("schemaVersion", 1);
            w.WriteString("headline", "今日行为语义总结");
            w.WriteString("summary", summary);
            w.WriteString("rhythmTag", "均衡节奏");
            w.WriteStartArray("highlights");
            w.WriteEndArray();
            w.WriteStartArray("insights");
            w.WriteEndArray();
            w.WriteStartArray("recommendations");
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }
}
