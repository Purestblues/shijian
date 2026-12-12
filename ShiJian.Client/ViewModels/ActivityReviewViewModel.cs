using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.Events;
using ShiJian.Client.Foundation;
using ShiJian.Client.Foundation.Rx;
using ShiJian.Client.Librarys;
using ShiJian.Client.Logging;
using ShiJian.Client.Models;
using ShiJian.Client.Servicers;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.Views;

namespace ShiJian.Client.ViewModels;

public sealed class ActivityReviewViewModel : ActivityReviewPageModel
{
    private readonly IData _dataService;
    private readonly ICategorys _categoryService;
    private readonly IAppConfig _appConfig;
    private readonly INavigationService _navigationService;
    private readonly IStateService _stateService;
    private readonly IAppEventService _appEventService;
    private readonly IToastService _toastService;
    private readonly IAiReviewService? _aiReviewService;

    private IReadOnlyList<CategoryModel> _categories = [];
    private ActivityDayDataModel? _lastDayData;
    private List<WindowTitleSegmentDataModel> _lastTitleSegments = [];
    private long _revision;
    private bool _suppressDateReload;
    private DateTime _loadedDateForAi = DateTime.MinValue;

    public ActivityReviewViewModel(
        IData data,
        ICategorys categories,
        IAppConfig appConfig,
        INavigationService navigationService,
        IStateService stateService,
        IAppEventService appEventService,
        IToastService toastService,
        IAiReviewService? aiReviewService = null)
    {
        _dataService = data;
        _categoryService = categories;
        _appConfig = appConfig;
        _navigationService = navigationService;
        _stateService = stateService;
        _appEventService = appEventService;
        _toastService = toastService;
        _aiReviewService = aiReviewService;

        PreviousDayCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ShiftDayAsync(-1)).DisposeWith(Disposables);
        NextDayCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ShiftDayAsync(1)).DisposeWith(Disposables);
        TodayCommand = AsyncRelayCommand.CreateFromTask<object>(_ => JumpToDateAsync(DateTime.Today)).DisposeWith(Disposables);
        RefreshCommand = AsyncRelayCommand.CreateFromTask<object>(_ => LoadAllAsync()).DisposeWith(Disposables);
        ToggleExpandAllCommand = AsyncRelayCommand.Create<object>(_ => ToggleExpandAll()).DisposeWith(Disposables);
        OpenChartPageCommand = AsyncRelayCommand.Create<object>(_ => _navigationService.NavigateTo(nameof(ChartPage))).DisposeWith(Disposables);

        OpenEditModalCommand = AsyncRelayCommand.Create<object>(OnOpenEditModal).DisposeWith(Disposables);
        SwitchEditTabCommand = AsyncRelayCommand.Create<object>(OnSwitchEditTab).DisposeWith(Disposables);
        ConfirmEditModalCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ConfirmEditModalAsync()).DisposeWith(Disposables);
        RestoreGroupCommand = AsyncRelayCommand.CreateFromTask<object>(_ => RestoreEditingGroupAsync()).DisposeWith(Disposables);
        CloseEditModalCommand = AsyncRelayCommand.Create<object>(_ => IsEditModalOpen = false).DisposeWith(Disposables);

        UndoActivityEditCommand = AsyncRelayCommand.CreateFromTask<object>(_ => UndoActivityEditAsync()).DisposeWith(Disposables);
        OpenResetConfirmCommand = AsyncRelayCommand.Create<object>(OnOpenResetConfirm).DisposeWith(Disposables);
        CloseResetConfirmCommand = AsyncRelayCommand.Create<object>(_ => IsResetConfirmOpen = false).DisposeWith(Disposables);
        ConfirmResetDayCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ConfirmResetDayAsync()).DisposeWith(Disposables);
        ResetActivityEditsCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ResetActivityEditsAsync()).DisposeWith(Disposables);

        OpenProofModalCommand = AsyncRelayCommand.Create<object>(OnOpenProofModal).DisposeWith(Disposables);
        CloseProofModalCommand = AsyncRelayCommand.Create<object>(_ => IsProofModalOpen = false).DisposeWith(Disposables);
        JumpToEvidenceDateCommand = AsyncRelayCommand.CreateFromTask<object>(OnJumpToEvidenceDateAsync).DisposeWith(Disposables);

        OpenAiPreviewCommand = AsyncRelayCommand.Create<object>(_ => OnOpenAiPreview()).DisposeWith(Disposables);
        CloseAiPreviewCommand = AsyncRelayCommand.Create<object>(_ => IsAiPreviewOpen = false).DisposeWith(Disposables);
        SendAiReviewCommand = AsyncRelayCommand.CreateFromTask<object>(_ => SendAiReviewAsync()).DisposeWith(Disposables);
        DismissAiSummaryCommand = AsyncRelayCommand.Create<object>(_ => AiSummaryText = string.Empty).DisposeWith(Disposables);

        WhenPropertyChanged(this, x => x.SelectedDate, _ =>
        {
            if (IsRestoringState || _suppressDateReload) return Task.CompletedTask;
            AiSummaryText = string.Empty;
            UpdateDateHeaderLabels();
            CancelAndResetLoadToken();
            return LoadAllAsync();
        });

        RefreshOnChange(
            _appEventService.AppChanged,
            _appEventService.WebSiteChanged,
            LoadAllAsync);

        UpdateDateHeaderLabels();
        ApplyEmptyPlaceholders();
    }

    private void ApplyEmptyPlaceholders()
    {
        var hero = DailyActivityBuilder.BuildHeroSummary([], SelectedDate, DateTime.Today, DateTime.Now);
        HeroEyebrow = hero.Eyebrow;
        HeroHeadline = hero.Headline;
        HeroNarrative = hero.Narrative;
        HasHeroData = false;
        CategorySlices = [];
        HasActiveNow = false;
        HasCoverageBanner = false;
        CoverageBannerText = string.Empty;
        EmptyTimelineMessage = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewNoSessions)
            ? "这一天没有可追溯的应用会话。小时统计仍可能可用，不能据此推断没有活动。"
            : ResourceStrings.ActivityReviewNoSessions;
        if (string.IsNullOrWhiteSpace(ActivityInsightsEmptyText))
            ActivityInsightsEmptyText = ActivityInsightFormatter.BuildEmptyMessage(null);
    }

    public ICommand PreviousDayCommand { get; }
    public ICommand NextDayCommand { get; }
    public ICommand TodayCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ToggleExpandAllCommand { get; }
    public ICommand OpenChartPageCommand { get; }
    public ICommand OpenEditModalCommand { get; }
    public ICommand SwitchEditTabCommand { get; }
    public ICommand ConfirmEditModalCommand { get; }
    public ICommand RestoreGroupCommand { get; }
    public ICommand CloseEditModalCommand { get; }
    public ICommand UndoActivityEditCommand { get; }
    public ICommand OpenResetConfirmCommand { get; }
    public ICommand CloseResetConfirmCommand { get; }
    public ICommand ConfirmResetDayCommand { get; }
    public ICommand ResetActivityEditsCommand { get; }
    public ICommand OpenProofModalCommand { get; }
    public ICommand CloseProofModalCommand { get; }
    public ICommand JumpToEvidenceDateCommand { get; }
    public ICommand OpenAiPreviewCommand { get; }
    public ICommand CloseAiPreviewCommand { get; }
    public ICommand SendAiReviewCommand { get; }
    public ICommand DismissAiSummaryCommand { get; }

    public override Task OnNavigatedToAsync()
    {
        TryRestoreState(_navigationService, _stateService);
        RefreshAiReviewAvailability();
        UpdateDateHeaderLabels();
        return ExecuteAsync(LoadAllCoreAsync, trackLoading: DailyActivityGroups.Count == 0);
    }

    public override void OnNavigatedFrom()
    {
        IsEditModalOpen = false;
        IsProofModalOpen = false;
        IsResetConfirmOpen = false;
        IsAiPreviewOpen = false;
        SaveState(_stateService);
        base.OnNavigatedFrom();
    }

    public override Task RefreshAsync() => LoadAllAsync();

    private Task LoadAllAsync() => ExecuteAsync(LoadAllCoreAsync, trackLoading: DailyActivityGroups.Count == 0);

    private void UpdateDateHeaderLabels()
    {
        var date = SelectedDate.Date;
        var today = DateTime.Today;
        var isToday = date == today;

        IsTodaySelected = isToday;
        CanGoNextDay = date < today;

        var titleToday = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewPageTodayTitle)
            ? "今日概览"
            : ResourceStrings.ActivityReviewPageTodayTitle;
        var titlePast = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewPagePastTitle)
            ? "每日回顾"
            : ResourceStrings.ActivityReviewPagePastTitle;
        PageTitle = isToday ? titleToday : titlePast;

        var weekday = CultureInfo.CurrentUICulture.DateTimeFormat.GetAbbreviatedDayName(date.DayOfWeek);
        var thisDayTag = isToday
            ? (string.IsNullOrWhiteSpace(ResourceStrings.Today) ? "今天" : ResourceStrings.Today)
            : (string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewThisDay) ? "该日回顾" : ResourceStrings.ActivityReviewThisDay);
        PageDateSubTitle = $"{date:yyyy-MM-dd} {weekday} · {thisDayTag}";
    }

    private Task ShiftDayAsync(int delta)
    {
        var target = SelectedDate.Date.AddDays(delta);
        if (target > DateTime.Today) target = DateTime.Today;
        if (target == SelectedDate.Date) return Task.CompletedTask;
        return JumpToDateAsync(target);
    }

    private Task JumpToDateAsync(DateTime targetDate)
    {
        var normalized = targetDate.Date > DateTime.Today ? DateTime.Today : targetDate.Date;
        if (normalized == SelectedDate.Date)
        {
            UpdateDateHeaderLabels();
            return LoadAllAsync();
        }

        _suppressDateReload = true;
        try
        {
            SelectedDate = normalized;
            AiSummaryText = string.Empty;
            UpdateDateHeaderLabels();
        }
        finally
        {
            _suppressDateReload = false;
        }

        CancelAndResetLoadToken();
        return LoadAllAsync();
    }

    private async Task LoadAllCoreAsync(CancellationToken cancellationToken)
    {
        HasError = false;
        ErrorText = string.Empty;
        UpdateDateHeaderLabels();

        var date = SelectedDate.Date;
        var dayTask = _dataService.GetActivityDayAsync(date, cancellationToken);
        var categoriesTask = _categoryService.GetCategoriesAsync(cancellationToken);
        var insightsTask = _dataService.GetActivityInsightsAsync(date, 7, cancellationToken);
        var titleEnabled = _appConfig.GetConfig().WindowTitle?.Enabled == true;
        var titlesTask = titleEnabled
            ? _dataService.GetActivityTitlesAsync(date, cancellationToken)
            : Task.FromResult(new List<WindowTitleSegmentDataModel>());

        try
        {
            await Task.WhenAll(dayTask, categoriesTask);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            HasError = true;
            ErrorText = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewLoadFailed)
                ? ex.Message
                : ResourceStrings.ActivityReviewLoadFailed;
            Logger.Warn($"每日活动数据加载失败：{ex.Message}");
            if (DailyActivityGroups.Count == 0)
                ApplyEmptyPlaceholders();
            return;
        }

        _categories = await categoriesTask;
        RebuildCategoryOptions();

        var day = await dayTask;
        List<WindowTitleSegmentDataModel> titles = [];
        try
        {
            titles = await titlesTask;
        }
        catch (Exception ex)
        {
            Logger.Warn($"窗口标题片段加载失败：{ex.Message}");
        }

        _lastDayData = day;
        _lastTitleSegments = titles;
        ApplyDayData(day, titles);

        try
        {
            var insights = await insightsTask;
            var cards = ActivityInsightFormatter.BuildCards(insights, maxCount: 2);
            ActivityInsights = cards;
            ActivityInsightsEmptyText = cards.Count == 0
                ? ActivityInsightFormatter.BuildEmptyMessage(insights)
                : string.Empty;
        }
        catch (Exception ex)
        {
            Logger.Warn($"近期观察加载失败：{ex.Message}");
            ActivityInsights = [];
            ActivityInsightsEmptyText = string.IsNullOrWhiteSpace(ResourceStrings.ActivityInsightsLoadFailed)
                ? ex.Message
                : ResourceStrings.ActivityInsightsLoadFailed;
        }
    }

    private void RebuildCategoryOptions()
    {
        EditCategoryOptions = _categories
            .Select(c => new SelectItemModel
            {
                Id = c.ID,
                Name = c.Name ?? string.Empty
            })
            .ToList();
    }

    private void ApplyDayData(ActivityDayDataModel day, IReadOnlyList<WindowTitleSegmentDataModel> titleSegments)
    {
        var previousExpandedKeys = DailyActivityGroups
            .Where(g => g.IsExpanded && g.SourceKeys.Count > 0)
            .Select(g => g.SourceKeys[0])
            .ToHashSet(StringComparer.Ordinal);

        var categoryColors = _categories
            .Where(c => c.ID > 0 && !string.IsNullOrWhiteSpace(c.Color))
            .GroupBy(c => c.ID)
            .ToDictionary(g => g.Key, g => g.First().Color!);

        var buildResult = DailyActivityBuilder.BuildWithEdits(
            day.AppSessions,
            day.Edits,
            titleSegments,
            categoryColors,
            day.WebSegments);
        var groups = buildResult.Groups;
        foreach (var group in groups)
        {
            if (group.SourceKeys.Count > 0 && previousExpandedKeys.Contains(group.SourceKeys[0]))
                group.IsExpanded = true;
        }

        _revision = day.Revision;
        CanUndoActivityEdit = day.CanUndo;
        HasActivityEdits = day.Edits.Count > 0 || groups.Any(g => g.IsEdited);
        ActivityEditStaleHint = buildResult.StaleSourceCount > 0
            ? ResourceStrings.ActivityEditStaleHint
            : string.Empty;

        DailyActivityGroups = groups;
        OnPropertyChanged(nameof(CanShowAiTrigger));
        IsAllExpanded = groups.Count > 0 && groups.All(g => g.IsExpanded);
        RefreshAiReviewAvailability();
        if (_loadedDateForAi != SelectedDate.Date)
        {
            _loadedDateForAi = SelectedDate.Date;
            AiSummaryText = string.Empty;
        }

        var segmentFormat = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewSegmentCount)
            ? "{0} 段"
            : ResourceStrings.ActivityReviewSegmentCount;
        TimelineSegmentCountText = string.Format(segmentFormat, groups.Count);

        var rawTotal = groups.Sum(g => g.SessionCount);
        var rawFormat = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewTotalRawRecords)
            ? "共 {0} 条原始记录"
            : ResourceStrings.ActivityReviewTotalRawRecords;
        TotalRawSessionsText = string.Format(rawFormat, rawTotal);

        var hero = DailyActivityBuilder.BuildHeroSummary(groups, SelectedDate, DateTime.Today, DateTime.Now);
        HeroEyebrow = hero.Eyebrow;
        HeroHeadline = hero.Headline;
        HeroNarrative = hero.Narrative;
        HasHeroData = hero.HasData;
        CategorySlices = hero.CategorySlices;

        DailyWebSegments = buildResult.UnmatchedWebSegments;
        DailyWebHours = DailyActivityBuilder.BuildDailyWebHours(day.UsageHours, day.WebSegments);

        ApplyActiveNowAndCoverage(day, categoryColors);
    }

    private void ApplyActiveNowAndCoverage(
        ActivityDayDataModel day,
        IReadOnlyDictionary<int, string> categoryColors)
    {
        if (SelectedDate.Date == DateTime.Today && day.ActiveNow != null)
        {
            HasActiveNow = true;
            ActiveNowAppName = day.ActiveNow.AppName;
            ActiveNowCategoryName = string.IsNullOrWhiteSpace(day.ActiveNow.CategoryName)
                ? (string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewUnknownCategory)
                    ? "未分类"
                    : ResourceStrings.ActivityReviewUnknownCategory)
                : day.ActiveNow.CategoryName;

            if (day.ActiveNow.CategoryId > 0 &&
                categoryColors.TryGetValue(day.ActiveNow.CategoryId, out var customHex))
            {
                ActiveNowColorHex = customHex;
            }
            else
            {
                ActiveNowColorHex = DailyActivityBuilder.ResolveCategoryColorHex(
                    day.ActiveNow.CategoryId,
                    ActiveNowCategoryName);
            }

            var startedLocal = day.ActiveNow.StartedAt.Kind == DateTimeKind.Utc
                ? day.ActiveNow.StartedAt.ToLocalTime()
                : day.ActiveNow.StartedAt;
            var summaryFormat = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewActiveNowSummary)
                ? "自 {0} 起 · 已持续 {1}（实时状态，尚未结算）"
                : ResourceStrings.ActivityReviewActiveNowSummary;
            ActiveNowDetailText = string.Format(
                CultureInfo.CurrentCulture,
                summaryFormat,
                startedLocal.ToString("HH:mm", CultureInfo.InvariantCulture),
                InsightBuilder.FormatDuration(day.ActiveNow.ElapsedSeconds));
        }
        else
        {
            HasActiveNow = false;
            ActiveNowAppName = string.Empty;
            ActiveNowCategoryName = string.Empty;
            ActiveNowDetailText = string.Empty;
        }

        var coverageState = day.Coverage?.State ?? "none";
        var defaultNoSessions = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewNoSessions)
            ? "这一天没有可追溯的应用会话。小时统计仍可能可用，不能据此推断没有活动。"
            : ResourceStrings.ActivityReviewNoSessions;

        if (string.Equals(coverageState, "summary_only", StringComparison.OrdinalIgnoreCase))
        {
            var summaryOnlyText = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewCoverageSummaryOnly)
                ? "该日仅有小时或日报汇总记录，缺少精确应用会话边界，无法还原分钟级时间线。"
                : ResourceStrings.ActivityReviewCoverageSummaryOnly;
            HasCoverageBanner = true;
            CoverageBannerText = summaryOnlyText;
            EmptyTimelineMessage = summaryOnlyText;
        }
        else if (string.Equals(coverageState, "partial", StringComparison.OrdinalIgnoreCase))
        {
            var partialText = string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewCoveragePartialWeb)
                ? "应用为精确会话，部分网页浏览仅按小时汇总。"
                : ResourceStrings.ActivityReviewCoveragePartialWeb;
            HasCoverageBanner = true;
            CoverageBannerText = partialText;
            EmptyTimelineMessage = defaultNoSessions;
        }
        else
        {
            HasCoverageBanner = false;
            CoverageBannerText = string.Empty;
            EmptyTimelineMessage = defaultNoSessions;
        }
    }

    private void ToggleExpandAll()
    {
        if (DailyActivityGroups.Count == 0) return;
        var nextState = !IsAllExpanded;
        foreach (var group in DailyActivityGroups)
        {
            group.IsExpanded = nextState;
            foreach (var app in group.Children)
                app.IsExpanded = nextState && group.Children.Count <= 2;
        }
        IsAllExpanded = nextState;
    }

    private void OnOpenEditModal(object parameter)
    {
        if (parameter is not DailyActivityGroupModel group) return;
        if (group.GroupIndex < 0 || group.GroupIndex >= DailyActivityGroups.Count) return;

        var titlePrefix = string.IsNullOrWhiteSpace(ResourceStrings.ActivityEditModalTitle)
            ? "编辑活动"
            : ResourceStrings.ActivityEditModalTitle;
        EditModalTitle = $"{titlePrefix} · {group.StartTime:HH:mm} – {group.EndTime:HH:mm}";
        EditGroupIndex = group.GroupIndex;
        EditActiveTab = 0;

        EditName = group.Name;
        EditNote = group.Note;
        if (EditCategoryOptions.Count == 0 && _categories.Count > 0)
            RebuildCategoryOptions();
        EditSelectedCategory = EditCategoryOptions.FirstOrDefault(o => o.Id == group.CategoryId)
            ?? EditCategoryOptions.FirstOrDefault();

        var splitOptions = new List<SelectItemModel>();
        for (var i = 1; i < group.Children.Count; i++)
        {
            var child = group.Children[i];
            splitOptions.Add(new SelectItemModel
            {
                Id = child.ChildIndex,
                Name = $"在 {child.StartTime:HH:mm}（{child.Name}）前拆分"
            });
        }
        SplitBoundaryOptions = splitOptions;
        SelectedSplitBoundary = splitOptions.FirstOrDefault();
        CanEditSplitTab = splitOptions.Count > 0;

        CanEditMergeTab = group.CanMergeWithNext && group.GroupIndex + 1 < DailyActivityGroups.Count;
        if (CanEditMergeTab)
        {
            var next = DailyActivityGroups[group.GroupIndex + 1];
            var mergedActive = InsightBuilder.FormatDuration(group.ActiveSeconds + next.ActiveSeconds);
            var mergedGapSeconds = Math.Max(0,
                (long)(next.EndTime - group.StartTime).TotalSeconds - (group.ActiveSeconds + next.ActiveSeconds));
            var mergedGap = InsightBuilder.FormatDuration(mergedGapSeconds);
            var format = string.IsNullOrWhiteSpace(ResourceStrings.ActivityEditMergeSummary)
                ? "合并后 {0} – {1}，有效时长 {2}，不计入空档 {3}。"
                : ResourceStrings.ActivityEditMergeSummary;
            MergeTargetSummary = string.Format(
                format,
                group.StartTime.ToString("HH:mm"),
                next.EndTime.ToString("HH:mm"),
                mergedActive,
                mergedGap);
        }
        else
        {
            MergeTargetSummary = string.Empty;
        }

        CanRestoreGroup = (group.OverrideMask & ~DailyActivityBuilder.OverrideMaskStructure) != 0;
        IsEditModalOpen = true;
    }

    private void OnSwitchEditTab(object parameter)
    {
        var tabIndex = parameter switch
        {
            int idx => idx,
            string s when int.TryParse(s, out var parsed) => parsed,
            _ => 0
        };

        if (tabIndex == 1 && !CanEditSplitTab) return;
        if (tabIndex == 2 && !CanEditMergeTab) return;
        EditActiveTab = tabIndex;
    }

    private async Task ConfirmEditModalAsync()
    {
        if (EditGroupIndex < 0 || EditGroupIndex >= DailyActivityGroups.Count) return;

        List<ActivityEditGroupDataModel> edits;
        if (EditActiveTab == 0)
        {
            var categoryId = EditSelectedCategory?.Id ?? 0;
            var categoryName = EditSelectedCategory?.Name ?? string.Empty;
            edits = DailyActivityBuilder.BuildEditsWithUpdate(
                DailyActivityGroups,
                EditGroupIndex,
                EditName,
                categoryId,
                categoryName,
                EditNote);
        }
        else if (EditActiveTab == 1)
        {
            if (SelectedSplitBoundary is null || SelectedSplitBoundary.Id <= 0) return;
            edits = DailyActivityBuilder.BuildEditsWithSplit(
                DailyActivityGroups,
                EditGroupIndex,
                SelectedSplitBoundary.Id);
        }
        else
        {
            if (!CanEditMergeTab) return;
            edits = DailyActivityBuilder.BuildEditsWithMergeNext(DailyActivityGroups, EditGroupIndex);
        }

        var saved = await ExecuteEditMutationAsync(ct =>
            _dataService.SaveActivityEditsAsync(SelectedDate.Date, _revision, edits, ct));
        if (saved)
            IsEditModalOpen = false;
    }

    private async Task RestoreEditingGroupAsync()
    {
        if (EditGroupIndex < 0 || EditGroupIndex >= DailyActivityGroups.Count) return;
        var edits = DailyActivityBuilder.BuildEditsWithResetGroup(DailyActivityGroups, EditGroupIndex);
        var saved = await ExecuteEditMutationAsync(ct =>
            _dataService.SaveActivityEditsAsync(SelectedDate.Date, _revision, edits, ct));
        if (saved)
            IsEditModalOpen = false;
    }

    private Task UndoActivityEditAsync() =>
        ExecuteEditMutationAsync(ct => _dataService.UndoActivityEditsAsync(SelectedDate.Date, _revision, ct));

    private void OnOpenResetConfirm(object parameter)
    {
        var dayLabel = SelectedDate.Date == DateTime.Today
            ? (string.IsNullOrWhiteSpace(ResourceStrings.Today) ? "今天" : ResourceStrings.Today)
            : SelectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var descFormat = string.IsNullOrWhiteSpace(ResourceStrings.ActivityEditResetDayModalDesc)
            ? "将恢复 {0} 的名称、分类、备注和活动分段，其他日期不受影响。"
            : ResourceStrings.ActivityEditResetDayModalDesc;
        ResetConfirmDescription = string.Format(CultureInfo.CurrentCulture, descFormat, dayLabel);
        IsResetConfirmOpen = true;
    }

    private async Task ConfirmResetDayAsync()
    {
        var ok = await ResetActivityEditsAsync();
        if (ok)
            IsResetConfirmOpen = false;
    }

    private Task<bool> ResetActivityEditsAsync() =>
        ExecuteEditMutationAsync(ct => _dataService.ResetActivityEditsAsync(SelectedDate.Date, _revision, ct));

    private async Task<bool> ExecuteEditMutationAsync(
        Func<CancellationToken, Task<ActivityEditsStateDataModel>> operation)
    {
        try
        {
            var state = await operation(CancellationToken.None);
            if (_lastDayData != null)
            {
                _lastDayData.Revision = state.Revision;
                _lastDayData.CanUndo = state.CanUndo;
                _lastDayData.Edits = state.Groups;
                ApplyDayData(_lastDayData, _lastTitleSegments);
            }
            else
            {
                await LoadAllAsync();
            }
            return true;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            _toastService.Error(ResourceStrings.ActivityEditConflictHint);
            IsEditModalOpen = false;
            await LoadAllAsync();
            return false;
        }
        catch (Exception ex)
        {
            Logger.Error("保存活动段调整失败", ex);
            _toastService.Error(string.IsNullOrWhiteSpace(ResourceStrings.ActivityEditSaveFailed)
                ? ex.Message
                : ResourceStrings.ActivityEditSaveFailed);
            return false;
        }
    }

    private void OnOpenProofModal(object parameter)
    {
        if (parameter is not ActivityInsightCardModel card) return;
        ProofCard = card;
        IsProofModalOpen = true;
    }

    private Task OnJumpToEvidenceDateAsync(object parameter)
    {
        if (parameter is not ActivityInsightEvidenceDayModel day) return Task.CompletedTask;
        IsProofModalOpen = false;
        return JumpToDateAsync(day.Date);
    }

    private void RefreshAiReviewAvailability()
    {
        var ai = _appConfig.GetConfig().AiReview;
        IsAiReviewEnabled = ai?.Enabled == true && _aiReviewService != null;
    }

    private void OnOpenAiPreview()
    {
        var ai = _appConfig.GetConfig().AiReview;
        if (ai == null || !ai.Enabled || DailyActivityGroups.Count == 0)
            return;

        AiPreviewProviderLabel = string.Equals(ai.Provider, "acp", StringComparison.OrdinalIgnoreCase)
            ? $"{ResourceStrings.AiReviewProviderAcp} · {ai.AcpCommand}"
            : $"{ResourceStrings.AiReviewProviderOpenAi} · {(string.IsNullOrWhiteSpace(ai.Model) ? "gpt-4o-mini" : ai.Model)}";
        AiPreviewPayload = AiReviewPayloadBuilder.BuildSanitizedPayload(
            SelectedDate.Date,
            DailyActivityGroups,
            ActivityInsights);
        IsAiPreviewOpen = true;
    }

    private async Task SendAiReviewAsync()
    {
        if (IsAiGenerating || _aiReviewService == null) return;
        var ai = _appConfig.GetConfig().AiReview;
        if (ai == null || !ai.Enabled) return;

        IsAiGenerating = true;
        try
        {
            var summary = await _aiReviewService.GenerateSummaryAsync(ai, AiPreviewPayload);
            AiSummaryText = summary;
            _loadedDateForAi = SelectedDate.Date;
            IsAiPreviewOpen = false;
        }
        catch (Exception ex)
        {
            Logger.Warn($"AI 整理执行失败：{ex.Message}");
            _toastService.Error(ex.Message);
        }
        finally
        {
            IsAiGenerating = false;
        }
    }
}
