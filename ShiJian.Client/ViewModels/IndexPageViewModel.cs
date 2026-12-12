using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.Events;
using ShiJian.Client.Foundation;
using ShiJian.Client.Foundation.Rx;
using ShiJian.Client.Librarys;
using ShiJian.Client.Logging;
using ShiJian.Client.Models;
using ShiJian.Client.Models.Navigation;
using ShiJian.Client.Servicers;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Librarys;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Data;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Models.Web;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.Views;

namespace ShiJian.Client.ViewModels;

public partial class IndexPageViewModel : IndexPageModel
{
    private readonly IWebData _webDataService;
    private readonly ICategorys _categoryService;
    private readonly INavigationService _navigationService;
    private readonly IAppConfig _appConfig;
    private readonly IStateService _stateService;
    private readonly IAppEventService _appEventService;
    private readonly IEntityData _entityData;
    private readonly IAppData _appDataService;
    private readonly IData _dataService;

    // 图表原始数据缓存（换主题时本地重建，不重复请求）
    private EntityHoursModel? _entityHours;
    private EntityHoursModel? _prevEntityHours;
    private double[] _compareTotalsAll = [];
    private IReadOnlyList<CategoryModel>? _columnCategories;
    private DateTime _activeStart = DateTime.Now.Date;
    private DateTime _activeEnd = DateTime.Now.Date;
    private bool _suppressCustomRangeReload;
    private bool _activityReviewHasLoaded;
    private List<AppSessionModel> _activityReviewSessions = [];
    private List<ActivityEditGroupDataModel> _activityReviewEdits = [];
    private List<WindowTitleSegmentDataModel> _activityTitleSegments = [];

    public IndexPageViewModel(
        IWebData webData,
        ICategorys categories,
        INavigationService navigationService,
        IAppConfig appConfig,
        IStateService stateService,
        IAppEventService appEventService,
        IEntityData entityData,
        IAppData appData,
        IData data)
    {
        _webDataService = webData;
        _categoryService = categories;
        _navigationService = navigationService;
        _appConfig = appConfig;
        _stateService = stateService;
        _appEventService = appEventService;
        _entityData = entityData;
        _appDataService = appData;
        _dataService = data;

        ToDetailCommand = AsyncRelayCommand.CreateFromTask<object>(OnToDetailAsync).DisposeWith(Disposables);
        CategoryClickCommand = AsyncRelayCommand.Create<object>(OnCategoryClick).DisposeWith(Disposables);
        RefreshCommand = AsyncRelayCommand.CreateFromTask<object>(OnRefreshAsync).DisposeWith(Disposables);
        PreviousPeriodCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ShiftPeriodAsync(-1)).DisposeWith(Disposables);
        NextPeriodCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ShiftPeriodAsync(1)).DisposeWith(Disposables);
        OpenRankingCommand = AsyncRelayCommand.Create<object>(OnOpenRanking).DisposeWith(Disposables);
        PreviousActivityDayCommand = AsyncRelayCommand.CreateFromTask(ShiftActivityDayAsync).DisposeWith(Disposables);
        NextActivityDayCommand = AsyncRelayCommand.CreateFromTask(MoveToNextActivityDayAsync)
            .WithCanExecute(_ => CanMoveNextActivityDay)
            .DisposeWith(Disposables);
        TodayActivityDayCommand = AsyncRelayCommand.CreateFromTask(ShowTodayActivityDayAsync).DisposeWith(Disposables);
        ToggleActivityGroupCommand = AsyncRelayCommand.Create<DailyActivityGroupModel>(group =>
        {
            if (group != null) group.IsExpanded = !group.IsExpanded;
        }).DisposeWith(Disposables);
        ToggleActivityAppCommand = AsyncRelayCommand.Create<DailyActivityAppModel>(app =>
        {
            if (app != null) app.IsExpanded = !app.IsExpanded;
        }).DisposeWith(Disposables);
        ToggleWebHourCommand = AsyncRelayCommand.Create<DailyWebHourModel>(hour =>
        {
            if (hour != null) hour.IsExpanded = !hour.IsExpanded;
        }).DisposeWith(Disposables);
        ToggleActivityInsightCommand = AsyncRelayCommand.Create<ActivityInsightCardModel>(insight =>
        {
            if (insight != null) insight.IsExpanded = !insight.IsExpanded;
        }).DisposeWith(Disposables);
        JumpToActivityDateCommand = AsyncRelayCommand.CreateFromTask<DateTime>(JumpToActivityDateAsync)
            .DisposeWith(Disposables);
        UndoActivityEditCommand = AsyncRelayCommand.CreateFromTask(UndoActivityEditAsync)
            .WithCanExecute(_ => CanUndoActivityEdit && !IsActivityEditBusy)
            .DisposeWith(Disposables);
        ResetActivityEditsCommand = AsyncRelayCommand.CreateFromTask(ResetActivityEditsAsync)
            .WithCanExecute(_ => HasActivityEdits && !IsActivityEditBusy)
            .DisposeWith(Disposables);
        SaveActivityGroupEditCommand = AsyncRelayCommand.CreateFromTask<DailyActivityGroupModel>(SaveActivityGroupEditAsync)
            .DisposeWith(Disposables);
        SplitActivityAppCommand = AsyncRelayCommand.CreateFromTask<DailyActivityAppModel>(SplitActivityAppAsync)
            .DisposeWith(Disposables);
        MergeNextActivityGroupCommand = AsyncRelayCommand.CreateFromTask<DailyActivityGroupModel>(MergeNextActivityGroupAsync)
            .DisposeWith(Disposables);
        ResetActivityGroupCommand = AsyncRelayCommand.CreateFromTask<DailyActivityGroupModel>(ResetActivityGroupAsync)
            .DisposeWith(Disposables);

        InitializeStaticData();
        UpdateActivityReviewDateLabel();

        ChartColorHelper.ThemeChanged += OnThemeChanged;

        RefreshOnChange(
            _appEventService.AppChanged,
            _appEventService.WebSiteChanged,
            LoadDataAsync);
    }

    public ICommand ToDetailCommand { get; }
    public ICommand CategoryClickCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand PreviousPeriodCommand { get; }
    public ICommand NextPeriodCommand { get; }
    public ICommand OpenRankingCommand { get; }
    public ICommand PreviousActivityDayCommand { get; }
    public ICommand NextActivityDayCommand { get; }
    public ICommand TodayActivityDayCommand { get; }
    public ICommand ToggleActivityGroupCommand { get; }
    public ICommand ToggleActivityAppCommand { get; }
    public ICommand ToggleWebHourCommand { get; }
    public ICommand ToggleActivityInsightCommand { get; }
    public ICommand JumpToActivityDateCommand { get; }
    public ICommand UndoActivityEditCommand { get; }
    public ICommand ResetActivityEditsCommand { get; }
    public ICommand SaveActivityGroupEditCommand { get; }
    public ICommand SplitActivityAppCommand { get; }
    public ICommand MergeNextActivityGroupCommand { get; }
    public ICommand ResetActivityGroupCommand { get; }


    private void InitializeStaticData()
    {
        var config = _appConfig.GetConfig();
        FrequentUseNum = Math.Max(0, config.General.IndexPageFrequentUseNum + 1);
        MoreNum = Math.Max(0, config.General.IndexPageMoreNum + 1);

        PeriodOptions =
        [
            new SelectItemModel
            {
                Id = 0,
                Name = Application.Current?.FindResource("Today") as string ?? "Today"
            },
            new SelectItemModel
            {
                Id = 1,
                Name = Application.Current?.FindResource("ThisWeek") as string ?? "This Week"
            },
            new SelectItemModel
            {
                Id = 2,
                Name = ResourceStrings.Custom
            }
        ];
        SelectedPeriod = PeriodOptions[0];

        IsWebBrowserMerged = config.General.WebBrowserMerged;

        WebMergeOptions =
        [
            new SelectItemModel { Id = 0, Name = ResourceStrings.WebListSeparate },
            new SelectItemModel { Id = 1, Name = ResourceStrings.WebListMerged }
        ];
        WebMergeOption = WebMergeOptions[IsWebBrowserMerged ? 1 : 0];
        WhenPropertyChanged(this, x => x.WebMergeOption, option =>
        {
            IsWebBrowserMerged = option.Id == 1;
            return Task.CompletedTask;
        });

        WhenPropertyChanged(this, x => x.TabbarSelectedIndex, _ =>
        {
            PeriodOffset = 0;
            return LoadDataAsync();
        });
        WhenPropertyChanged(this, x => x.IsWebBrowserMerged, OnWebBrowserMergedChangedAsync);
        WhenPropertyChanged(this, x => x.CustomStart, _ => OnCustomRangeChangedAsync());
        WhenPropertyChanged(this, x => x.CustomEnd, _ => OnCustomRangeChangedAsync());
        PeriodLabel = ResourceStrings.Today;
        CanPageForward = false;
    }

    public override Task OnNavigatedToAsync()
    {
        var restored = TryRestoreState(_navigationService, _stateService);
        if (restored)
        {
            var range = ResolvePeriodRange(
                TabbarSelectedIndex,
                PeriodOffset,
                DateTime.Now.Date,
                CustomStart,
                CustomEnd);
            _activeStart = range.Start;
            _activeEnd = range.End;
            PeriodLabel = range.PeriodLabel;
            CanPageForward = range.CanPageForward;
        }
        var restoreTask = RestoreCachedDataOrLoadAsync(
            restored, _stateService, _appEventService, LoadDataAsync);
        return EnsureActivityReviewLoadedAsync(restoreTask);
    }

    private async Task EnsureActivityReviewLoadedAsync(Task restoreTask)
    {
        await restoreTask;
        if (!_activityReviewHasLoaded)
            await LoadActivityReviewAsync(CancellationToken.None);
    }

    public override void OnNavigatedFrom()
    {
        SaveState(_stateService);
        SaveCachedDataVersion(_stateService, _appEventService);
        base.OnNavigatedFrom();
    }

    private Task OnRefreshAsync(object _) => LoadDataAsync();

    public override Task RefreshAsync() => LoadDataAsync();

    /// <summary>
    /// 切换「网站并入浏览器」：先落配置（下次启动保持），再重拉实体表。
    /// 实体表由服务端算差额行，客户端不需要本地重算。
    /// </summary>
    private async Task OnWebBrowserMergedChangedAsync(bool merged)
    {
        var config = _appConfig.GetConfig();
        if (config.General.WebBrowserMerged != merged)
        {
            config.General.WebBrowserMerged = merged;
            try
            {
                await _appConfig.SaveAsync();
            }
            catch (Exception ex)
            {
                Logger.Error("保存「网站并入浏览器」开关失败", ex);
            }
        }

        await LoadDataAsync();
    }

    /// <summary>换日期只在意「自定义」模式下重新拉数据，其他周期不受影响</summary>
    private Task OnCustomRangeChangedAsync() =>
        TabbarSelectedIndex == 2 && !_suppressCustomRangeReload ? LoadDataAsync() : Task.CompletedTask;

    /// <summary>
    /// N16：按当前周期模式向前/向后翻页。
    /// </summary>
    internal Task ShiftPeriodAsync(int delta)
    {
        if (delta == 0) return Task.CompletedTask;
        if (delta > 0 && !CanPageForward) return Task.CompletedTask;

        if (TabbarSelectedIndex == 2)
        {
            var (newStart, newEnd, canForward) = ShiftCustomRange(CustomStart, CustomEnd, delta, DateTime.Now.Date);
            _suppressCustomRangeReload = true;
            try
            {
                CustomStart = newStart;
                CustomEnd = newEnd;
            }
            finally
            {
                _suppressCustomRangeReload = false;
            }
            CanPageForward = canForward;
            CancelAndResetLoadToken();
            return LoadDataAsync();
        }

        var nextOffset = Math.Min(0, PeriodOffset + delta);
        if (nextOffset == PeriodOffset) return Task.CompletedTask;

        PeriodOffset = nextOffset;
        CancelAndResetLoadToken();
        return LoadDataAsync();
    }

    internal static (DateTime Start, DateTime End, bool CanPageForward) ShiftCustomRange(
        DateTime customStart,
        DateTime customEnd,
        int delta,
        DateTime today)
    {
        var start = customStart.Date;
        var end = customEnd.Date;
        if (end < start) (start, end) = (end, start);

        var spanDays = Math.Clamp((end - start).Days + 1, 1, 366);
        var shiftedStart = start.AddDays(delta * spanDays);
        var shiftedEnd = end.AddDays(delta * spanDays);

        if (shiftedEnd > today)
        {
            var overflow = (shiftedEnd - today).Days;
            shiftedEnd = today;
            shiftedStart = shiftedStart.AddDays(-overflow);
        }

        return (shiftedStart, shiftedEnd, shiftedEnd < today);
    }

    internal readonly record struct ResolvedPeriodRange(
        DateTime Start,
        DateTime End,
        DateTime PrevStart,
        DateTime PrevEnd,
        bool IsHourly,
        string CompareCaption,
        string PeriodLabel,
        string[] Labels,
        bool CanPageForward);

    internal static ResolvedPeriodRange ResolvePeriodRange(
        int tabIndex,
        int periodOffset,
        DateTime today,
        DateTime customStart,
        DateTime customEnd)
    {
        var baseToday = today.Date;
        var clampedOffset = Math.Min(0, periodOffset);

        if (tabIndex == 0)
        {
            var target = baseToday.AddDays(clampedOffset);
            var prev = target.AddDays(-1);
            var label = clampedOffset switch
            {
                0 => ResourceStrings.Today,
                -1 => $"{ResourceStrings.YesterdayLabel} {target:M/d}",
                _ => target.Year == baseToday.Year ? target.ToString("M/d") : target.ToString("yyyy/M/d")
            };
            var compare = clampedOffset == 0
                ? ResourceStrings.CategoryVsYesterday
                : ResourceStrings.CategoryVsPrevious;
            return new ResolvedPeriodRange(
                target, target, prev, prev, true, compare, label, HourLabels24(), clampedOffset < 0);
        }

        if (tabIndex == 1)
        {
            var week = Time.GetWeekDate(baseToday.AddDays(clampedOffset * 7));
            var start = week[0].Date;
            var end = week[1].Date;
            var prevStart = start.AddDays(-7);
            var prevEnd = end.AddDays(-7);
            var span = start.Year == baseToday.Year ? $"{start:M/d}-{end:M/d}" : $"{start:yyyy/M/d}-{end:yyyy/M/d}";
            var label = clampedOffset switch
            {
                0 => ResourceStrings.ThisWeek,
                -1 => $"{ResourceStrings.LastWeek} {span}",
                _ => span
            };
            var compare = clampedOffset == 0
                ? ResourceStrings.CategoryVsLastWeek
                : ResourceStrings.CategoryVsPrevious;
            return new ResolvedPeriodRange(
                start, end, prevStart, prevEnd, false, compare, label, WeekDayLabels(), clampedOffset < 0);
        }

        var cStart = customStart.Date;
        var cEnd = customEnd.Date;
        if (cEnd < cStart) (cStart, cEnd) = (cEnd, cStart);
        if ((cEnd - cStart).TotalDays > 365) cEnd = cStart.AddDays(365);

        var days = (cEnd - cStart).Days + 1;
        var isHourly = days == 1;
        var labels = isHourly ? HourLabels24() : DayLabels(cStart, days);
        var customLabel = cStart == cEnd
            ? (cStart.Year == baseToday.Year ? cStart.ToString("M/d") : cStart.ToString("yyyy/M/d"))
            : $"{cStart:M/d}-{cEnd:M/d}";

        return new ResolvedPeriodRange(
            cStart, cEnd, cStart.AddDays(-days), cStart.AddDays(-1),
            isHourly, ResourceStrings.CategoryVsPrevious, customLabel, labels, cEnd < baseToday);
    }

    private Task LoadDataAsync()
    {
        return ExecuteAsync(async ct =>
        {
            var range = ResolvePeriodRange(
                TabbarSelectedIndex,
                PeriodOffset,
                DateTime.Now.Date,
                CustomStart,
                CustomEnd);

            _activeStart = range.Start;
            _activeEnd = range.End;
            PeriodLabel = range.PeriodLabel;
            CanPageForward = range.CanPageForward;

            await LoadRangeAsync(
                range.Start,
                range.End,
                range.PrevStart,
                range.PrevEnd,
                range.IsHourly,
                range.CompareCaption,
                range.Labels,
                ct);

            await LoadActivityReviewAsync(CancellationToken.None);
        });
    }

    private async Task LoadActivityReviewAsync(CancellationToken cancellationToken)
    {
        var requestedDate = ActivityReviewDate.Date;
        UpdateActivityReviewDateLabel();
        HasActivityReviewError = false;
        ActivityEditErrorText = string.Empty;
        ActivityReviewStaleHint = string.Empty;
        ActivityReviewStatus = string.Empty;
        IsActivityReviewLoading = true;
        IsActivityInsightsLoading = true;

        var dayTask = _dataService.GetActivityDayAsync(requestedDate, cancellationToken);
        var titlesEnabled = _appConfig.GetConfig().WindowTitle?.Enabled == true;
        var titlesTask = titlesEnabled
            ? LoadActivityTitlesSafeAsync(requestedDate, cancellationToken)
            : Task.FromResult<List<WindowTitleSegmentDataModel>>([]);
        var insightsTask = LoadActivityInsightsAsync(requestedDate, cancellationToken);

        try
        {
            var data = await dayTask;
            cancellationToken.ThrowIfCancellationRequested();
            if (requestedDate != ActivityReviewDate.Date) return;

            if (_columnCategories == null)
            {
                try
                {
                    _columnCategories = await _categoryService.GetCategoriesAsync(cancellationToken);
                }
                catch
                {
                    // 分类未加载时不影响基础活动列表展示
                }
            }

            _activityReviewSessions = data.AppSessions;
            _activityReviewEdits = data.Edits;
            _activityTitleSegments = await titlesTask;
            ActivityReviewRevision = data.Revision;
            CanUndoActivityEdit = data.CanUndo;
            DailyWebSegments = BuildDailyWebSegments(data.WebSegments);
            DailyWebHours = BuildDailyWebHours(data.UsageHours, data.WebSegments);
            RebuildActivityReviewGroups();
            RaiseEditCommandsCanExecuteChanged();
            _activityReviewHasLoaded = true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            if (requestedDate != ActivityReviewDate.Date) return;
            HasActivityReviewError = true;
            ActivityReviewStatus = ResourceStrings.ActivityReviewLoadFailed;
            _activityReviewHasLoaded = true;
            Logger.Warn($"每日活动回顾加载失败：{exception.Message}");
        }
        finally
        {
            if (requestedDate == ActivityReviewDate.Date)
                IsActivityReviewLoading = false;
        }

        await insightsTask;
    }

    private async Task<List<WindowTitleSegmentDataModel>> LoadActivityTitlesSafeAsync(
        DateTime requestedDate,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _dataService.GetActivityTitlesAsync(requestedDate, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return [];
        }
    }

    private void RebuildActivityReviewGroups()
    {
        var activeTitles = _appConfig.GetConfig().WindowTitle?.Enabled == true
            ? _activityTitleSegments
            : [];
        var buildResult = DailyActivityBuilder.BuildWithEdits(_activityReviewSessions, _activityReviewEdits, activeTitles);
        var categoryOptions = BuildActivityCategoryOptions();

        foreach (var group in buildResult.Groups)
        {
            group.CategoryOptions = categoryOptions;
            group.EditName = group.Name;
            group.EditNote = group.Note;
            group.EditCategoryOption = categoryOptions.FirstOrDefault(o => o.Id == group.CategoryId)
                                       ?? categoryOptions.FirstOrDefault();
        }

        DailyActivityGroups = buildResult.Groups;
        HasActivityEdits = _activityReviewEdits.Count > 0;
        ActivityReviewStaleHint = buildResult.StaleSourceCount > 0
            ? string.Format(CultureInfo.CurrentCulture, ResourceStrings.ActivityEditStaleHint, buildResult.StaleSourceCount)
            : string.Empty;

        var activeSeconds = buildResult.Groups.Sum(group => group.ActiveSeconds);
        var leadingGroup = buildResult.Groups
            .GroupBy(group => group.Name, StringComparer.Ordinal)
            .Select(group => new { Name = group.First().Name, Seconds = group.Sum(item => item.ActiveSeconds) })
            .OrderByDescending(group => group.Seconds)
            .FirstOrDefault();

        ActivityReviewDuration = InsightBuilder.FormatDuration(activeSeconds);
        ActivityReviewSummary = leadingGroup == null
            ? ResourceStrings.ActivityReviewNoSessions
            : string.Format(CultureInfo.CurrentCulture, ResourceStrings.ActivityReviewSummaryText,
                leadingGroup.Name, InsightBuilder.FormatDuration(activeSeconds),
                InsightBuilder.FormatDuration(leadingGroup.Seconds));

        var sessionCount = _activityReviewSessions.Count;
        var appCount = _activityReviewSessions.Select(session => session.AppModelID).Distinct().Count();
        ActivityReviewStatus = sessionCount == 0
            ? ResourceStrings.ActivityReviewNoSessions
            : string.Format(CultureInfo.CurrentCulture, ResourceStrings.ActivityReviewAppCount, appCount)
              + " · "
              + string.Format(CultureInfo.CurrentCulture, ResourceStrings.ActivityReviewSessionCount, sessionCount);
    }

    private List<SelectItemModel> BuildActivityCategoryOptions()
    {
        if (_columnCategories == null || _columnCategories.Count == 0)
            return [];

        return _columnCategories
            .Where(cat => cat.ID > 0 && !string.IsNullOrWhiteSpace(cat.Name))
            .Select(cat => new SelectItemModel
            {
                Id = cat.ID,
                Name = cat.Name!,
                Data = cat
            })
            .ToList();
    }

    private void RaiseEditCommandsCanExecuteChanged()
    {
        if (UndoActivityEditCommand is AsyncRelayCommand undoCmd)
            undoCmd.RaiseCanExecuteChanged();
        if (ResetActivityEditsCommand is AsyncRelayCommand resetCmd)
            resetCmd.RaiseCanExecuteChanged();
    }

    private async Task ApplyActivityEditsAsync(Func<Task<ActivityEditsStateDataModel>> action)
    {
        if (IsActivityEditBusy) return;
        ActivityEditErrorText = string.Empty;
        IsActivityEditBusy = true;
        RaiseEditCommandsCanExecuteChanged();

        try
        {
            var state = await action();
            _activityReviewEdits = state.Groups;
            ActivityReviewRevision = state.Revision;
            CanUndoActivityEdit = state.CanUndo;
            RebuildActivityReviewGroups();
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("revision conflict", StringComparison.OrdinalIgnoreCase))
        {
            ActivityEditErrorText = ResourceStrings.ActivityEditConflictHint;
            await LoadActivityReviewAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            ActivityEditErrorText = string.Format(CultureInfo.CurrentCulture, ResourceStrings.ActivityEditSaveFailed, ex.Message);
            Logger.Warn($"保存活动修正失败：{ex.Message}");
        }
        finally
        {
            IsActivityEditBusy = false;
            RaiseEditCommandsCanExecuteChanged();
        }
    }

    private async Task SaveActivityGroupEditAsync(DailyActivityGroupModel? group)
    {
        if (group == null) return;
        var selectedCat = group.EditCategoryOption;
        var nextEdits = DailyActivityBuilder.BuildEditsWithUpdate(
            DailyActivityGroups,
            group.GroupIndex,
            group.EditName,
            selectedCat?.Id,
            selectedCat?.Name,
            group.EditNote);

        await ApplyActivityEditsAsync(() =>
            _dataService.SaveActivityEditsAsync(ActivityReviewDate.Date, ActivityReviewRevision, nextEdits));
    }

    private async Task SplitActivityAppAsync(DailyActivityAppModel? app)
    {
        if (app == null || !app.CanSplitBefore) return;
        var nextEdits = DailyActivityBuilder.BuildEditsWithSplit(
            DailyActivityGroups,
            app.GroupIndex,
            app.ChildIndex);

        await ApplyActivityEditsAsync(() =>
            _dataService.SaveActivityEditsAsync(ActivityReviewDate.Date, ActivityReviewRevision, nextEdits));
    }

    private async Task MergeNextActivityGroupAsync(DailyActivityGroupModel? group)
    {
        if (group == null || !group.CanMergeWithNext) return;
        var nextEdits = DailyActivityBuilder.BuildEditsWithMergeNext(
            DailyActivityGroups,
            group.GroupIndex);

        await ApplyActivityEditsAsync(() =>
            _dataService.SaveActivityEditsAsync(ActivityReviewDate.Date, ActivityReviewRevision, nextEdits));
    }

    private async Task ResetActivityGroupAsync(DailyActivityGroupModel? group)
    {
        if (group == null) return;
        var nextEdits = DailyActivityBuilder.BuildEditsWithResetGroup(
            DailyActivityGroups,
            group.GroupIndex);

        await ApplyActivityEditsAsync(() =>
            _dataService.SaveActivityEditsAsync(ActivityReviewDate.Date, ActivityReviewRevision, nextEdits));
    }

    private async Task UndoActivityEditAsync()
    {
        if (!CanUndoActivityEdit) return;
        await ApplyActivityEditsAsync(() =>
            _dataService.UndoActivityEditsAsync(ActivityReviewDate.Date, ActivityReviewRevision));
    }

    private async Task ResetActivityEditsAsync()
    {
        if (!HasActivityEdits) return;
        await ApplyActivityEditsAsync(() =>
            _dataService.ResetActivityEditsAsync(ActivityReviewDate.Date, ActivityReviewRevision));
    }

    private async Task LoadActivityInsightsAsync(DateTime requestedDate, CancellationToken cancellationToken)
    {
        try
        {
            var insightsData = await _dataService.GetActivityInsightsAsync(requestedDate, 7, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (requestedDate != ActivityReviewDate.Date) return;

            ActivityInsights = ActivityInsightFormatter.BuildCards(insightsData, maxCount: 2);
            ActivityInsightsEmptyText = ActivityInsightFormatter.BuildEmptyMessage(insightsData);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            if (requestedDate != ActivityReviewDate.Date) return;
            ActivityInsights = [];
            ActivityInsightsEmptyText = ResourceStrings.ActivityInsightsLoadFailed;
            Logger.Warn($"近期发现加载失败：{exception.Message}");
        }
        finally
        {
            if (requestedDate == ActivityReviewDate.Date)
                IsActivityInsightsLoading = false;
        }
    }

    internal static List<DailyWebSegmentModel> BuildDailyWebSegments(
        IReadOnlyList<WebActivitySegmentDataModel>? webSegments)
    {
        if (webSegments == null || webSegments.Count == 0)
            return [];

        return webSegments
            .Where(seg => seg.Duration > 0)
            .OrderBy(seg => seg.StartTime)
            .ThenBy(seg => seg.Id)
            .Select(seg =>
            {
                var localStart = seg.StartTime.Kind switch
                {
                    DateTimeKind.Utc => seg.StartTime.ToLocalTime(),
                    DateTimeKind.Unspecified => DateTime.SpecifyKind(seg.StartTime, DateTimeKind.Local),
                    _ => seg.StartTime
                };
                var localEnd = seg.EndTime.Kind switch
                {
                    DateTimeKind.Utc => seg.EndTime.ToLocalTime(),
                    DateTimeKind.Unspecified => DateTime.SpecifyKind(seg.EndTime, DateTimeKind.Local),
                    _ => seg.EndTime
                };
                var siteName = !string.IsNullOrWhiteSpace(seg.SiteName) ? seg.SiteName : seg.Domain;
                return new DailyWebSegmentModel
                {
                    Interval = $"{localStart:HH:mm} – {localEnd:HH:mm}",
                    SiteName = siteName,
                    Title = seg.Title?.Trim() ?? string.Empty,
                    Duration = InsightBuilder.FormatDuration(seg.Duration),
                    ActiveSeconds = seg.Duration
                };
            })
            .ToList();
    }

    internal static List<DailyWebHourModel> BuildDailyWebHours(
        EntityHoursModel usageHours,
        IReadOnlyList<WebActivitySegmentDataModel>? webSegments = null)
    {
        var rows = usageHours.Rows
            .Where(row => string.Equals(row.Kind, "site", StringComparison.Ordinal))
            .ToList();
        var hours = new List<DailyWebHourModel>();

        for (var index = 0; index < usageHours.Labels.Count; index++)
        {
            var hasBucketTime = DateTimeOffset.TryParse(
                usageHours.Labels[index],
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var bucketOffset);

            if (hasBucketTime && webSegments != null && webSegments.Count > 0)
            {
                var bucketStartUtc = bucketOffset.UtcDateTime;
                var bucketEndUtc = bucketStartUtc.AddHours(1);
                var coveredByExactSegments = webSegments.Any(seg =>
                {
                    if (seg.Duration <= 0) return false;
                    var segStartUtc = seg.StartTime.Kind == DateTimeKind.Utc
                        ? seg.StartTime
                        : seg.StartTime.ToUniversalTime();
                    var segEndUtc = seg.EndTime.Kind == DateTimeKind.Utc
                        ? seg.EndTime
                        : seg.EndTime.ToUniversalTime();
                    return segStartUtc < bucketEndUtc && segEndUtc > bucketStartUtc;
                });
                if (coveredByExactSegments)
                    continue;
            }

            var sites = rows
                .Where(row => row.Values.Length > index && row.Values[index] > 0)
                .Select(row => new DailyWebSiteHourModel
                {
                    Name = row.Name,
                    Duration = InsightBuilder.FormatDuration(row.Values[index]),
                    ActiveSeconds = (long)row.Values[index]
                })
                .OrderByDescending(site => site.ActiveSeconds)
                .ToList();
            if (sites.Count == 0) continue;

            var label = hasBucketTime
                ? bucketOffset.LocalDateTime.ToString("HH:00", CultureInfo.CurrentCulture)
                : usageHours.Labels[index];
            var totalSeconds = rows.Sum(row => row.Values.Length > index ? row.Values[index] : 0);

            hours.Add(new DailyWebHourModel
            {
                Hour = label,
                SiteName = string.Join(" · ", sites.Take(2).Select(site => site.Name)),
                Duration = InsightBuilder.FormatDuration(totalSeconds),
                Sites = sites
            });
        }

        return hours;
    }

    private string FormatActivityReviewDate(DateTime date) => date == DateTime.Now.Date
        ? $"{ResourceStrings.ActivityReviewToday} · {date.ToString("D", CultureInfo.CurrentCulture)}"
        : date.ToString("D", CultureInfo.CurrentCulture);

    private void UpdateActivityReviewDateLabel()
    {
        ActivityReviewDateLabel = FormatActivityReviewDate(ActivityReviewDate);
        CanMoveNextActivityDay = ActivityReviewDate < DateTime.Now.Date;
        if (NextActivityDayCommand is AsyncRelayCommand nextCommand)
            nextCommand.RaiseCanExecuteChanged();
    }

    private async Task ShiftActivityDayAsync()
    {
        ActivityReviewDate = ActivityReviewDate.AddDays(-1);
        await LoadActivityReviewAsync(CancellationToken.None);
    }

    private async Task MoveToNextActivityDayAsync()
    {
        if (ActivityReviewDate >= DateTime.Now.Date) return;
        ActivityReviewDate = ActivityReviewDate.AddDays(1);
        await LoadActivityReviewAsync(CancellationToken.None);
    }

    private async Task ShowTodayActivityDayAsync()
    {
        if (ActivityReviewDate == DateTime.Now.Date) return;
        ActivityReviewDate = DateTime.Now.Date;
        await LoadActivityReviewAsync(CancellationToken.None);
    }

    private async Task JumpToActivityDateAsync(DateTime targetDate)
    {
        var today = DateTime.Now.Date;
        var clamped = targetDate.Date > today ? today : targetDate.Date;
        if (ActivityReviewDate == clamped) return;
        ActivityReviewDate = clamped;
        await LoadActivityReviewAsync(CancellationToken.None);
    }

    /// <summary>
    /// 切分首页「最为频繁」与「更多」榜单，采用显式索引切片避开 .NET 10 LINQ
    /// IListSkipTakeIterator 在空序列或不足 frequentUseNum 项时与 Concat 组合抛 ArgumentOutOfRangeException。
    /// </summary>
    internal static (List<ChartsDataModel> AppFrequent, List<ChartsDataModel> WebFrequent, List<ChartsDataModel> More)
        BuildOverviewRankings(
            IReadOnlyList<ChartsDataModel> appChartData,
            IReadOnlyList<ChartsDataModel> webChartData,
            int frequentUseNum,
            int moreNum)
    {
        var frequentCount = Math.Max(0, frequentUseNum);
        var moreCount = Math.Max(0, moreNum);

        var appTake = Math.Min(frequentCount, appChartData.Count);
        var appFrequent = new List<ChartsDataModel>(appTake);
        for (var i = 0; i < appTake; i++)
            appFrequent.Add(appChartData[i]);

        var webTake = Math.Min(frequentCount, webChartData.Count);
        var webFrequent = new List<ChartsDataModel>(webTake);
        for (var i = 0; i < webTake; i++)
            webFrequent.Add(webChartData[i]);

        var more = new List<ChartsDataModel>();
        if (moreCount <= 0)
            return (appFrequent, webFrequent, more);

        var remainingCount = Math.Max(0, appChartData.Count - appTake) + Math.Max(0, webChartData.Count - webTake);
        if (remainingCount == 0)
            return (appFrequent, webFrequent, more);

        var candidates = new List<ChartsDataModel>(remainingCount);
        for (var i = appTake; i < appChartData.Count; i++)
            candidates.Add(appChartData[i]);
        for (var i = webTake; i < webChartData.Count; i++)
            candidates.Add(webChartData[i]);

        foreach (var item in candidates.OrderByDescending(x => x.Value))
        {
            if (more.Count >= moreCount) break;
            more.Add(item);
        }

        return (appFrequent, webFrequent, more);
    }

    /// <summary>
    /// 一次取齐榜单 + 概览 + 图表所需数据。
    /// 榜单接口已经把每个应用 / 网站的时长带回来了，总数与数量直接在本地算，
    /// 不再为「一个数字」单独发请求（首屏 16 个请求 → 10 个，再加 1 个对比周期数据）。
    /// </summary>
    private async Task LoadRangeAsync(DateTime start, DateTime end,
        DateTime prevStart, DateTime prevEnd, bool isHourly, string compareCaption, string[] labels,
        CancellationToken cancellationToken)
    {
        // 榜单、总额与图表统一走实体表与实体时段矩阵（应用与网站同台对齐、总额一致）
        var buckets = isHourly ? "hour" : "day";
        var entityTask = _entityData.GetEntityListAsync(start, end, IsWebBrowserMerged, cancellationToken);
        var prevEntityTask = _entityData.GetEntityListAsync(prevStart, prevEnd, IsWebBrowserMerged, cancellationToken);
        var hoursTask = _entityData.GetEntityHoursAsync(start, end, buckets, IsWebBrowserMerged, cancellationToken);
        var prevHoursTask = _entityData.GetEntityHoursAsync(prevStart, prevEnd, buckets, IsWebBrowserMerged, cancellationToken);

        var pageCountTask = _webDataService.GetBrowsePagesTotalAsync(start, end, cancellationToken);
        var prevPageCountTask = _webDataService.GetBrowsePagesTotalAsync(prevStart, prevEnd, cancellationToken);

        var categoriesTask = _categoryService.GetCategoriesAsync(cancellationToken);

        HasEntityError = false;
        EntityErrorText = string.Empty;

        EntityListModel? entity;
        EntityListModel? prevEntity;
        EntityHoursModel? hours;
        EntityHoursModel? prevHours;
        try
        {
            await Task.WhenAll(pageCountTask, prevPageCountTask, categoriesTask);
            cancellationToken.ThrowIfCancellationRequested();

            entity = await entityTask;
            prevEntity = await prevEntityTask;
            hours = await hoursTask;
            prevHours = await prevHoursTask;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 实体接口不可用、网络抖动或服务端异常时显示明确错误提示，避免概览页静默空白
            HasEntityError = true;
            EntityErrorText = ChartDataMapper.FormatEntityLoadError(ex);
            Logger.Warn($"实体表加载失败：{ex.Message}");
            return;
        }

        var rows = entity?.Rows ?? [];
        var appRows = rows.Where(row => row.Kind != "site").ToList();
        var siteRows = rows.Where(row => row.Kind == "site").ToList();

        // 榜单
        CompareCaption = compareCaption;
        HourLabels = labels;

        var appChartData = appRows.Select(ToChartRow).ToList();
        WeekData = appChartData;

        var webChartData = siteRows.Select(ToChartRow).ToList();

        var (appFrequent, webFrequent, moreData) = BuildOverviewRankings(
            appChartData, webChartData, FrequentUseNum, MoreNum);
        AppFrequentUseData = appFrequent;
        WebFrequentUseData = webFrequent;
        MoreData = moreData;

        // 概览卡片：总额取实体表的总额
        TotalTime = entity?.TotalSeconds ?? 0;
        LastTotalTime = prevEntity?.TotalSeconds ?? 0;
        TotalTimeText = Time.ToString((int)TotalTime);

        AppCount = appRows.Count;
        LastAppCount = prevEntity?.Rows.Count(row => row.Kind != "site") ?? 0;

        var webTime = siteRows.Sum(row => (double)row.Seconds);
        WebTime = webTime;
        LastWebTime = (prevEntity?.Rows ?? []).Where(row => row.Kind == "site").Sum(row => (double)row.Seconds);
        WebTimeText = Time.ToString((int)webTime);

        WebSiteCount = siteRows.Count;
        LastWebSiteCount = (prevEntity?.Rows ?? []).Count(row => row.Kind == "site");
        WebPageCount = await pageCountTask;
        LastWebPageCount = await prevPageCountTask;

        // 缓存原始矩阵，换主题时本地重建即可
        _entityHours = hours;
        _prevEntityHours = prevHours;
        _columnCategories = await categoriesTask;
        _compareTotalsAll = ChartDataMapper.SumAllBuckets(prevHours, labels.Length);

        ApplyChartSeries();
    }

    /// <summary>实体行 → 榜单/卡片模型；分类徽章与合并成员说明都挂在这里</summary>
    private static ChartsDataModel ToChartRow(EntityModel entity) =>
        ChartDataMapper.MapFromEntity(entity, includeBadges: true);

    internal static List<ChartsDataModel> BuildCategoryShareSeries(
        IReadOnlyList<ChartsDataModel> currentSeries,
        IReadOnlyList<ChartsDataModel>? prevSeries)
    {
        if (currentSeries.Count == 0) return [];

        var prevLookup = new Dictionary<string, double>(StringComparer.Ordinal);
        if (prevSeries != null)
        {
            foreach (var item in prevSeries)
            {
                if (string.IsNullOrEmpty(item.Name) || item.Value <= 0) continue;
                prevLookup[item.Name] = prevLookup.TryGetValue(item.Name, out var existing)
                    ? existing + item.Value
                    : item.Value;
            }
        }

        var ordered = currentSeries.OrderByDescending(m => m.Value).ToList();
        double maxScale = 0;
        foreach (var item in ordered)
        {
            if (item.Value > maxScale) maxScale = item.Value;
            if (!string.IsNullOrEmpty(item.Name) &&
                prevLookup.TryGetValue(item.Name, out var prevVal) &&
                prevVal > maxScale)
            {
                maxScale = prevVal;
            }
        }

        return ordered
            .Select(m =>
            {
                var prevVal = !string.IsNullOrEmpty(m.Name) && prevLookup.TryGetValue(m.Name, out var found)
                    ? found
                    : 0d;
                var prevTag = prevVal > 0 ? Time.ToString((int)prevVal) : "0s";
                return new ChartsDataModel
                {
                    Name = m.Name,
                    Icon = m.Icon,
                    Color = m.Color,
                    Value = m.Value,
                    Tag = m.Tag,
                    Ratio = maxScale > 0 ? Math.Clamp(m.Value / maxScale, 0, 1) : 0,
                    CompareRatio = maxScale > 0 && prevVal > 0 ? Math.Clamp(prevVal / maxScale, 0, 1) : 0,
                    CompareColor = ChartColorHelper.WithAlpha(m.Color, 0x4D),
                    CompareTag = prevTag,
                    PopupText = $"{m.Name}  {m.Tag} / {prevTag}"
                };
            })
            .ToList();
    }

    private void ApplyChartSeries()
    {
        var visualMap = ChartDataMapper.ToVisualMap(_columnCategories, ResourceStrings.Uncategorized);
        var series = ChartDataMapper.BuildUnifiedCategorySeries(
            _entityHours,
            visualMap,
            ResourceStrings.Uncategorized);

        var prevSeries = ChartDataMapper.BuildUnifiedCategorySeries(
            _prevEntityHours,
            visualMap,
            ResourceStrings.Uncategorized);

        HourSeries = series;
        IsCompareSupported = true;
        CompareValues = _compareTotalsAll;
        HourTotalText = Time.ToString((int)series.Sum(m => m.Value));

        CategorySeries = BuildCategoryShareSeries(series, prevSeries);

        CategoryTotalText = Time.ToString((int)CategorySeries.Sum(m => m.Value));
        ChartDonutCaption = ResourceStrings.Total;
    }

    /// <summary>主题切换后按新背景重算分类色，数据本身不用重新请求</summary>
    private void OnThemeChanged()
    {
        if (_entityHours == null) return;
        ApplyChartSeries();
    }

    private static string[] HourLabels24()
    {
        var labels = new string[24];
        for (var i = 0; i < 24; i++) labels[i] = i.ToString();
        return labels;
    }

    private static string[] WeekDayLabels() =>
    [
        ResourceStrings.Monday, ResourceStrings.Tuesday, ResourceStrings.Wednesday,
        ResourceStrings.Thursday, ResourceStrings.Friday, ResourceStrings.Saturday, ResourceStrings.Sunday
    ];

    /// <summary>自定义范围：每根柱子对应一天，刻度用 M/d</summary>
    private static string[] DayLabels(DateTime start, int days)
    {
        var labels = new string[days];
        for (var i = 0; i < days; i++)
            labels[i] = start.AddDays(i).ToString("M/d");

        return labels;
    }

    /// <summary>点分类徽章 → 该分类在这段时间的汇总</summary>
    private void OnCategoryClick(object obj)
    {
        if (obj is not ChartBadgeModel badge || badge.CategoryId <= 0) return;

        _navigationService.NavigateTo(nameof(CategorySummaryPage),
            CategorySummaryNavigationContext.Create(CategorySummaryKind.Unified, badge.CategoryId, badge.Name));
    }

    private void OnOpenRanking(object? param)
    {
        var filter = param switch
        {
            UsageRankingFilter f => f,
            string s when s.Equals("apps", StringComparison.OrdinalIgnoreCase) => UsageRankingFilter.Apps,
            string s when s.Equals("sites", StringComparison.OrdinalIgnoreCase) => UsageRankingFilter.Sites,
            _ => UsageRankingFilter.All
        };

        var range = ResolvePeriodRange(
            TabbarSelectedIndex,
            PeriodOffset,
            DateTime.Now.Date,
            CustomStart,
            CustomEnd);

        _navigationService.NavigateTo(
            nameof(UsageRankingPage),
            new UsageRankingNavigationContext(
                range.Start,
                range.End,
                string.IsNullOrEmpty(PeriodLabel) ? range.PeriodLabel : PeriodLabel,
                TabbarSelectedIndex == 2 ? 0 : TabbarSelectedIndex,
                IsWebBrowserMerged,
                filter));
    }

    private async Task OnToDetailAsync(object obj)
    {
        if (obj is not ChartsDataModel chartData) return;

        var date = _activeStart;

        // 实体行只带业务标识，详情页仍然要原始模型：按 Kind 取一次
        try
        {
            if (chartData.Data is EntityModel entity)
            {
                if (entity.Kind == "site" || entity.Key.StartsWith("site:", StringComparison.Ordinal))
                {
                    var site = await _webDataService.GetWebSiteAsync(entity.EntityId);
                    if (site != null)
                        _navigationService.NavigateTo(nameof(WebSiteDetailPage),
                            WebSiteDetailNavigationContext.Create(site, TabbarSelectedIndex, date));
                    return;
                }

                var app = await _appDataService.GetAppAsync(entity.EntityId);
                if (app != null)
                    _navigationService.NavigateTo(nameof(DetailPage),
                        DetailNavigationContext.Create(app, TabbarSelectedIndex, date));
                return;
            }

            if (chartData.Data is DailyLogModel { AppModel: not null } dailyModel)
                _navigationService.NavigateTo(nameof(DetailPage), DetailNavigationContext.Create(dailyModel.AppModel, TabbarSelectedIndex, date));
            else if (chartData.Data is WebSiteModel webSiteModel)
                _navigationService.NavigateTo(nameof(WebSiteDetailPage), WebSiteDetailNavigationContext.Create(webSiteModel, TabbarSelectedIndex, date));
        }
        catch (Exception ex)
        {
            Logger.Error("打开详情页失败", ex);
        }
    }

    public override void Dispose()
    {
        ChartColorHelper.ThemeChanged -= OnThemeChanged;
        _entityHours = null;
        _prevEntityHours = null;
        _compareTotalsAll = [];
        CompareValues = [];
        WeekData = [];
        AppFrequentUseData = [];
        WebFrequentUseData = [];
        MoreData = [];
        HourSeries = [];
        HourLabels = [];
        CategorySeries = [];
        base.Dispose();
    }

}
