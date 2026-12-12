using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
using ShiJian.Client.Events;
using ShiJian.Client.Foundation;
using ShiJian.Client.Foundation.Rx;
using ShiJian.Client.Librarys;
using ShiJian.Client.Logging;
using ShiJian.Client.Models;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Event;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.Views;

namespace ShiJian.Client.ViewModels;

public sealed class ActivityReviewViewModel : ActivityReviewPageModel
{
    private readonly IAiInsightScheduler _aiInsightScheduler;
    private readonly IAppConfig _appConfig;
    private readonly INavigationService _navigationService;
    private readonly IStateService _stateService;
    private readonly IAppEventService _appEventService;
    private readonly IToastService _toastService;

    public ActivityReviewViewModel(
        IAiInsightScheduler aiInsightScheduler,
        IAppConfig appConfig,
        INavigationService navigationService,
        IStateService stateService,
        IAppEventService appEventService,
        IToastService toastService)
    {
        _aiInsightScheduler = aiInsightScheduler;
        _appConfig = appConfig;
        _navigationService = navigationService;
        _stateService = stateService;
        _appEventService = appEventService;
        _toastService = toastService;

        PreviousDayCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ShiftDayAsync(-1)).DisposeWith(Disposables);
        NextDayCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ShiftDayAsync(1)).DisposeWith(Disposables);
        TodayCommand = AsyncRelayCommand.CreateFromTask<object>(_ => JumpToDateAsync(DateTime.Today)).DisposeWith(Disposables);
        RefreshCommand = AsyncRelayCommand.CreateFromTask<object>(_ => LoadAllAsync(forceRefreshAi: false)).DisposeWith(Disposables);
        ForceRefreshAiCommand = AsyncRelayCommand.CreateFromTask<object>(_ => LoadAllAsync(forceRefreshAi: true)).DisposeWith(Disposables);
        RefreshWeeklyCommand = AsyncRelayCommand.CreateFromTask<object>(_ => RefreshWeeklyAsync()).DisposeWith(Disposables);
        OpenAiSettingsCommand = AsyncRelayCommand.Create<object>(_ => _navigationService.NavigateTo(nameof(SettingPage), 5)).DisposeWith(Disposables);
        OpenChartPageCommand = AsyncRelayCommand.Create<object>(_ => _navigationService.NavigateTo(nameof(ChartPage))).DisposeWith(Disposables);
        OpenDetailPageCommand = AsyncRelayCommand.Create<object>(_ => _navigationService.NavigateTo(nameof(DataPage))).DisposeWith(Disposables);
        ToggleRecommendationsCommand = AsyncRelayCommand.Create<object>(_ => IsRecommendationsExpanded = !IsRecommendationsExpanded).DisposeWith(Disposables);

        _aiInsightScheduler.ReportUpdated += OnSchedulerReportUpdated;
        _appConfig.ConfigChanged += OnAppConfigChanged;

        WhenPropertyChanged(this, x => x.SelectedDate, _ =>
        {
            if (IsRestoringState) return Task.CompletedTask;
            UpdateDateHeaderLabels();
            CancelAndResetLoadToken();
            return LoadAllAsync(forceRefreshAi: false);
        });

        RefreshOnChange(
            _appEventService.AppChanged,
            _appEventService.WebSiteChanged,
            () => LoadAllAsync(forceRefreshAi: false));

        UpdateDateHeaderLabels();
        SyncAiConfigBanner();
    }

    public ICommand PreviousDayCommand { get; }
    public ICommand NextDayCommand { get; }
    public ICommand TodayCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ForceRefreshAiCommand { get; }
    public ICommand RefreshWeeklyCommand { get; }
    public ICommand OpenAiSettingsCommand { get; }
    public ICommand OpenChartPageCommand { get; }
    public ICommand OpenDetailPageCommand { get; }
    public ICommand ToggleRecommendationsCommand { get; }

    public override async Task OnNavigatedToAsync()
    {
        TryRestoreState(_navigationService, _stateService);
        UpdateDateHeaderLabels();
        SyncAiConfigBanner();
        CancelAndResetLoadToken();
        await LoadAllAsync(forceRefreshAi: false);
    }

    public override void OnNavigatedFrom()
    {
        SaveState(_stateService);
        base.OnNavigatedFrom();
    }

    public override void Dispose()
    {
        _aiInsightScheduler.ReportUpdated -= OnSchedulerReportUpdated;
        _appConfig.ConfigChanged -= OnAppConfigChanged;
        base.Dispose();
    }

    private void OnAppConfigChanged(object? sender, ConfigChangedEventArgs e)
    {
        if (e.HasAnyChange("AiReview.Enabled", "AiReview.PrimaryEngineId", "AiReview.DailyEngineId"))
        {
            Dispatcher.UIThread.Post(SyncAiConfigBanner);
        }
    }

    private void OnSchedulerReportUpdated(object? sender, AiInsightReportDataModel updated)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (string.Equals(updated.ReportKind, "weekly", StringComparison.OrdinalIgnoreCase))
            {
                ApplyWeeklyReport(updated);
                return;
            }

            if (string.Equals(updated.EndDate, SelectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                ApplyAiReport(updated, null);
            }
        });
    }

    private void SyncAiConfigBanner()
    {
        var ai = _appConfig.GetConfig().AiReview ?? new AiReviewModel();
        IsAiEnabled = ai.Enabled;
    }

    private void UpdateDateHeaderLabels()
    {
        var date = SelectedDate.Date;
        var isToday = date == DateTime.Today;
        var isYesterday = date == DateTime.Today.AddDays(-1);
        CanGoNextDay = date < DateTime.Today;
        IsNotTodaySelected = !isToday;

        PageTitle = isToday ? "今日深度回顾" : isYesterday ? "昨日深度回顾" : "每日深度回顾";
        var weekday = date.ToString("ddd", CultureInfo.CurrentUICulture);
        PageDateSubTitle = isToday
            ? $"{date:yyyy-MM-dd} {weekday} · 今日"
            : $"{date:yyyy-MM-dd} {weekday}";
    }

    private Task ShiftDayAsync(int deltaDays)
    {
        var next = SelectedDate.Date.AddDays(deltaDays);
        if (next > DateTime.Today) return Task.CompletedTask;
        SelectedDate = next;
        return Task.CompletedTask;
    }

    private Task JumpToDateAsync(DateTime date)
    {
        var target = date.Date > DateTime.Today ? DateTime.Today : date.Date;
        if (SelectedDate.Date == target)
            return LoadAllAsync(forceRefreshAi: false);
        SelectedDate = target;
        return Task.CompletedTask;
    }

    private async Task LoadAllAsync(bool forceRefreshAi)
    {
        var ct = LoadToken;
        IsLoading = true;
        HasError = false;
        ErrorText = string.Empty;
        AiErrorText = string.Empty;

        SyncAiConfigBanner();
        if (IsAiEnabled)
        {
            IsAiAnalyzing = true;
            AiAnalyzingText = forceRefreshAi
                ? "正在调用 AI 深度挖掘今日专注节奏与基线变化…"
                : "正在获取或增量刷新 AI 行为洞察…";
        }

        try
        {
            var dailyTask = _aiInsightScheduler.EnsureDailyReportAsync(SelectedDate, forceRefreshAi, ct);
            var weeklyTask = LoadLatestWeeklyPreviewAsync(ct);

            var dailyResult = await dailyTask;
            ct.ThrowIfCancellationRequested();

            ApplyFeatureMetrics(dailyResult.Features);

            if (dailyResult.Report != null)
            {
                ApplyAiReport(dailyResult.Report, dailyResult.Features);
                if (forceRefreshAi && dailyResult.GeneratedFresh)
                    _toastService.Success("已完成 AI 深度解读更新");
            }
            else
            {
                ApplyNonAiHeroFallback(dailyResult.Features);
            }

            if (!string.IsNullOrWhiteSpace(dailyResult.ErrorMessage))
            {
                AiErrorText = dailyResult.ErrorMessage;
                if (forceRefreshAi)
                    _toastService.Error(dailyResult.ErrorMessage);
            }

            await weeklyTask;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn($"加载深度回顾失败: {ex.Message}");
            HasError = true;
            ErrorText = $"加载数据失败：{ex.Message}";
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                IsLoading = false;
                IsAiAnalyzing = false;
            }
        }
    }

    private async Task LoadLatestWeeklyPreviewAsync(CancellationToken ct)
    {
        try
        {
            var list = await _aiInsightScheduler.ListReportsAsync("weekly", 1, ct);
            if (list.Count > 0)
                ApplyWeeklyReport(list[0]);
            else
                HasWeeklyPreview = false;
        }
        catch
        {
            HasWeeklyPreview = false;
        }
    }

    private async Task RefreshWeeklyAsync()
    {
        if (IsWeeklyRefreshing) return;
        if (!IsAiEnabled)
        {
            _navigationService.NavigateTo(nameof(SettingPage), 5);
            return;
        }

        IsWeeklyRefreshing = true;
        try
        {
            var result = await _aiInsightScheduler.EnsureWeeklyReportAsync(DateTime.Today, forceRefresh: true);
            if (result.Report != null)
            {
                ApplyWeeklyReport(result.Report);
                _toastService.Success("已更新近 7 天周度趋势洞察");
            }
            else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                _toastService.Error(result.ErrorMessage);
            }
            else
            {
                _toastService.Info("本周有效活动时长暂不足以生成周报。");
            }
        }
        finally
        {
            IsWeeklyRefreshing = false;
        }
    }

    private void ApplyWeeklyReport(AiInsightReportDataModel report)
    {
        var parsed = AiInsightDocumentParser.Parse(report.ContentJson);
        if (parsed == null)
        {
            HasWeeklyPreview = false;
            return;
        }

        HasWeeklyPreview = true;
        WeeklyRangeText = $"{report.StartDate} ~ {report.EndDate}";
        WeeklyHeadline = string.IsNullOrWhiteSpace(parsed.Headline) ? "周度行为趋势" : parsed.Headline;
        WeeklySummary = parsed.Summary;
    }

    private void ApplyAiReport(AiInsightReportDataModel report, AiBehaviorFeaturePackModel? features)
    {
        var parsed = AiInsightDocumentParser.Parse(report.ContentJson);
        if (parsed == null)
        {
            HasAiReport = false;
            if (features != null) ApplyNonAiHeroFallback(features);
            return;
        }

        HasAiReport = true;
        HeroHeadline = string.IsNullOrWhiteSpace(parsed.Headline) ? "今日行为深度洞察" : parsed.Headline;
        HeroNarrative = parsed.Summary;
        HeroRhythmTag = parsed.RhythmTag;
        AiEngineBadgeText = string.IsNullOrWhiteSpace(report.EngineName)
            ? "AI"
            : $"{report.EngineName} ({report.EngineKind.ToUpperInvariant()})";
        AiGeneratedTimeText = FormatGeneratedTime(report.GeneratedAtUtc);

        if (parsed.Highlights.Count > 0)
            KpiHighlights = new ObservableCollection<AiHighlightMetricItem>(parsed.Highlights);

        AiInsightCards = new ObservableCollection<AiInsightCardItem>(parsed.Insights);
        AiRecommendations = new ObservableCollection<string>(parsed.Recommendations);
    }

    private void ApplyNonAiHeroFallback(AiBehaviorFeaturePackModel f)
    {
        HasAiReport = false;
        AiEngineBadgeText = string.Empty;
        AiGeneratedTimeText = string.Empty;
        HeroRhythmTag = string.Empty;
        AiInsightCards = [];
        AiRecommendations = [];

        if (f.TotalActiveSeconds <= 0)
        {
            HeroHeadline = "这一天暂无可用活动记录";
            HeroNarrative = "开启使用追踪或切换到有记录的历史日期，这里会结合 AI 展现完整专注节奏与对比洞察。";
            return;
        }

        if (!IsAiEnabled)
        {
            HeroHeadline = $"共记录 {FormatDuration(f.TotalActiveSeconds)} · 专注指数 {f.FocusScore}";
            HeroNarrative = "以下为本地提炼的客观专注度、24 小时节奏与近 7 日基线对比。在「设置 → AI 与 MCP」启用 AI 引擎后，将自动提炼结论、切换成本分析与周度趋势。";
        }
        else if (f.TotalActiveSeconds < 300)
        {
            HeroHeadline = $"已记录 {FormatDuration(f.TotalActiveSeconds)}，累积中";
            HeroNarrative = "有效活动满 5 分钟后将自动触发 AI 深度分析；你也可以随时点击右上角「重新分析」。";
        }
        else
        {
            HeroHeadline = $"专注指数 {f.FocusScore} · 共 {FormatDuration(f.TotalActiveSeconds)}";
            HeroNarrative = "下方展示了专注块、切屏频率与近 7 日对比数据；点击「重新分析」可由 AI 生成完整图文结论。";
        }
    }

    private void ApplyFeatureMetrics(AiBehaviorFeaturePackModel f)
    {
        HasDayActivity = f.TotalActiveSeconds > 0;
        var dateLabel = SelectedDate.Date == DateTime.Today ? "今日" : SelectedDate.ToString("MM-dd");
        var timeSpanHint = !string.IsNullOrEmpty(f.FirstActiveLocalTime) && !string.IsNullOrEmpty(f.LastActiveLocalTime)
            ? $" · {f.FirstActiveLocalTime}–{f.LastActiveLocalTime}"
            : string.Empty;
        HeroEyebrow = $"{dateLabel} · {FormatDuration(f.TotalActiveSeconds)}{timeSpanHint}";

        // 默认客观 4 项 KPI（当 AI 结论含 highlights 时会以 AI 提炼版替换或补充）
        var baseKpis = new ObservableCollection<AiHighlightMetricItem>
        {
            new()
            {
                Label = "专注指数",
                Value = f.TotalActiveSeconds > 0 ? $"{f.FocusScore}" : "--",
                Delta = FormatSignedDelta(f.BaselineComparison.FocusScoreDelta, "分"),
                IsPositive = f.BaselineComparison.FocusScoreDelta >= 3,
                IsWarning = f.BaselineComparison.FocusScoreDelta <= -5
            },
            new()
            {
                Label = "深度专注",
                Value = FormatDuration(f.DeepFocusSeconds),
                Delta = f.DeepFocusBlockCount > 0 ? $"{f.DeepFocusBlockCount} 个专注块(≥25m)" : "暂无连续块",
                IsPositive = f.DeepFocusBlockCount >= 2
            },
            new()
            {
                Label = "切屏密度",
                Value = $"{f.SwitchesPerActiveHour:0.#} 次/时",
                Delta = f.ShortBurstCount > 0 ? $"{f.ShortBurstCount} 次短打断(<1m)" : "切换平稳",
                IsWarning = f.SwitchesPerActiveHour >= 18
            },
            new()
            {
                Label = "较近7日均值",
                Value = f.BaselineComparison.BaselineDays > 0
                    ? FormatDuration(f.BaselineComparison.BaselineAvgDailySeconds)
                    : "--",
                Delta = f.BaselineComparison.BaselineDays > 0
                    ? $"{(f.BaselineComparison.TotalDeltaPercent >= 0 ? "+" : "")}{f.BaselineComparison.TotalDeltaPercent:0.#}%"
                    : "基线积累中",
                IsPositive = f.BaselineComparison.TotalDeltaPercent > 10,
                IsWarning = f.BaselineComparison.TotalDeltaPercent < -20
            }
        };
        KpiHighlights = baseKpis;

        // 24 小时节奏柱图
        var hours = f.HourlySeconds.Count == 24 ? f.HourlySeconds : Enumerable.Repeat(0L, 24).ToList();
        var maxHourSec = hours.DefaultIfEmpty(0L).Max();
        var hourBars = new ObservableCollection<AiHourlyBarItem>();
        for (var h = 0; h < 24; h++)
        {
            var secs = hours[h];
            var barH = secs > 0 && maxHourSec > 0 ? Math.Max(6.0, (secs / (double)maxHourSec) * 68.0) : 3.0;
            hourBars.Add(new AiHourlyBarItem
            {
                HourLabel = h.ToString("00", CultureInfo.InvariantCulture),
                ShowLabel = h % 3 == 0,
                ActiveSeconds = secs,
                TooltipText = $"{h:00}:00 · {FormatDuration(secs)}",
                BarHeight = Math.Round(barH, 1),
                IsPeak = secs > 0 && secs == maxHourSec
            });
        }
        HourlyBars = hourBars;

        // 四时段摘要
        var slotOrder = new (string Key, string Label)[]
        {
            ("morning", "上午"),
            ("afternoon", "下午"),
            ("evening", "晚间"),
            ("night", "深夜")
        };
        var slots = new ObservableCollection<AiSlotSummaryItem>();
        foreach (var (key, label) in slotOrder)
        {
            var found = f.SlotDistribution.FirstOrDefault(s => string.Equals(s.Slot, key, StringComparison.OrdinalIgnoreCase));
            var secs = found?.ActiveSeconds ?? 0;
            slots.Add(new AiSlotSummaryItem
            {
                SlotLabel = label,
                DurationText = secs > 0 ? FormatDuration(secs) : "无记录",
                TopCategory = found?.TopCategory ?? string.Empty,
                SwitchText = found is { SwitchCount: > 0 } ? $"切换 {found.SwitchCount} 次" : string.Empty,
                HasData = secs > 0
            });
        }
        SlotSummaries = slots;

        // 分类与近 7 日基线对比
        var cats = new ObservableCollection<AiCategoryCompareItem>();
        foreach (var c in f.CategoryComparisons.Take(8))
        {
            var hasBase = c.BaselineAvgSeconds > 0;
            var delta = hasBase
                ? $"{(c.DeltaPercent >= 0 ? "+" : "")}{c.DeltaPercent:0.#}%"
                : "新增";
            cats.Add(new AiCategoryCompareItem
            {
                Name = c.Name,
                DurationText = FormatDuration(c.ActiveSeconds),
                SharePercent = c.SharePercent,
                ShareText = $"{c.SharePercent:0.#}%",
                BarRatio = Math.Clamp(c.SharePercent / 100.0, 0.0, 1.0),
                DeltaText = delta,
                HasBaseline = hasBase,
                IsIncrease = hasBase && c.DeltaPercent >= 10,
                IsDecrease = hasBase && c.DeltaPercent <= -10
            });
        }
        CategoryComparisons = cats;

        // 核心应用 & 网站 Top 5
        TopApps = BuildTopEntities(f.TopApps, isApp: true);
        TopDomains = BuildTopEntities(f.TopDomains, isApp: false);
    }

    private static ObservableCollection<AiTopEntityItem> BuildTopEntities(List<AiEntityFeatureModel> source, bool isApp)
    {
        var items = new ObservableCollection<AiTopEntityItem>();
        var top = source.Take(5).ToList();
        var maxSec = top.Count > 0 ? top[0].Seconds : 0;
        foreach (var e in top)
        {
            items.Add(new AiTopEntityItem
            {
                Name = e.Name,
                Category = e.Category,
                DurationText = FormatDuration(e.Seconds),
                MetaText = isApp ? $"{e.Category} · {e.Sessions} 段" : $"{e.Category}",
                BarRatio = maxSec > 0 ? Math.Clamp(e.Seconds / (double)maxSec, 0.04, 1.0) : 0.0
            });
        }
        return items;
    }

    private static string FormatSignedDelta(int delta, string unit)
    {
        if (delta == 0) return "与近7日持平";
        return delta > 0 ? $"较基线 +{delta}{unit}" : $"较基线 {delta}{unit}";
    }

    private static string FormatDuration(long seconds)
    {
        if (seconds <= 0) return "0m";
        if (seconds < 60) return $"{seconds}s";
        var mins = (int)(seconds / 60);
        var hrs = mins / 60;
        var remMins = mins % 60;
        if (hrs == 0) return $"{remMins}m";
        return remMins == 0 ? $"{hrs}h" : $"{hrs}h {remMins}m";
    }

    private static string FormatGeneratedTime(string utcIso)
    {
        if (DateTimeOffset.TryParse(utcIso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
            return $"更新于 {dto.ToLocalTime():HH:mm}";
        return string.Empty;
    }
}
