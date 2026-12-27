using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using ShiJian.Client.Base.Color;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.Controls.Timeline;
using ShiJian.Client.Events;
using ShiJian.Client.Foundation;
using ShiJian.Client.Foundation.Rx;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Image;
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
    private List<AppSessionModel>? _daySessions;
    private double[] _compareTotalsAll = [];
    private IReadOnlyList<CategoryModel>? _columnCategories;
    private List<EntityModel> _entityRows = [];
    private DateTime _activeStart = DateTime.Now.Date;
    private DateTime _activeEnd = DateTime.Now.Date;
    private bool _suppressCustomRangeReload;

    public IndexPageViewModel(
        IWebData webData,
        ICategorys categories,
        INavigationService navigationService,
        IAppConfig appConfig,
        IStateService stateService,
        IAppEventService appEventService,
        IEntityData entityData,
        IAppData appData,
        IData dataService)
    {
        _webDataService = webData;
        _categoryService = categories;
        _navigationService = navigationService;
        _appConfig = appConfig;
        _stateService = stateService;
        _appEventService = appEventService;
        _entityData = entityData;
        _appDataService = appData;
        _dataService = dataService;

        ToDetailCommand = AsyncRelayCommand.CreateFromTask<object>(OnToDetailAsync).DisposeWith(Disposables);
        CategoryClickCommand = AsyncRelayCommand.Create<object>(OnCategoryClick).DisposeWith(Disposables);
        RefreshCommand = AsyncRelayCommand.CreateFromTask<object>(OnRefreshAsync).DisposeWith(Disposables);
        PreviousPeriodCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ShiftPeriodAsync(-1)).DisposeWith(Disposables);
        NextPeriodCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ShiftPeriodAsync(1)).DisposeWith(Disposables);
        OpenRankingCommand = AsyncRelayCommand.Create<object>(OnOpenRanking).DisposeWith(Disposables);
        OpenTrendsCommand = AsyncRelayCommand.Create(() => _navigationService.NavigateTo(nameof(ChartPage))).DisposeWith(Disposables);
        TreemapClickCommand = AsyncRelayCommand.Create<object?>(OnTreemapClick).DisposeWith(Disposables);
        TreemapDoubleClickCommand = AsyncRelayCommand.CreateFromTask<object?>(OnTreemapDoubleClickAsync).DisposeWith(Disposables);
        ClearTreemapSelectionCommand = AsyncRelayCommand.Create(ClearTreemapSelection).DisposeWith(Disposables);

        InitializeStaticData();

        ChartColorHelper.ThemeChanged += OnThemeChanged;
        EntityColorResolver.EntityColorChanged += OnEntityColorChanged;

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
    public ICommand OpenTrendsCommand { get; }
    public ICommand TreemapClickCommand { get; }
    public ICommand TreemapDoubleClickCommand { get; }
    public ICommand ClearTreemapSelectionCommand { get; }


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
        SelectedTreemapColorMode = TreemapColorModeOptions[0];
        SelectedClockColorMode = ClockColorModeOptions[0];
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.SelectedClockColorMode)
            .Skip(1).Where(_ => !IsRestoringState)
            .Subscribe(_ => DayClock = DataPageViewModel.RebuildLegend(DayClock, UseCategoryClockColor))
            .DisposeWith(Disposables);
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.SelectedTreemapColorMode)
            .Skip(1).Where(_ => !IsRestoringState)
            .Subscribe(_ =>
            {
                ClearTreemapSelection();
                RebuildTreemap();
            })
            .DisposeWith(Disposables);
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.EntitySearchText)
            .Skip(1).Where(_ => !IsRestoringState)
            .Throttle(TimeSpan.FromMilliseconds(150))
            .ObserveOn(AvaloniaContextScheduler.Instance)
            .Subscribe(_ => ApplyUnifiedEntityFilter())
            .DisposeWith(Disposables);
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

            if (UnifiedEntities.Count > 0)
            {
                ApplyUnifiedEntityFilter();
                if (TreemapItems.Count == 0) RebuildTreemap();
            }
        }
        return RestoreCachedDataOrLoadAsync(
            restored, _stateService, _appEventService, LoadDataAsync);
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
        });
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
        var isSingleDay = start.Date == end.Date;
        Task<IEnumerable<AppSessionModel>>? sessionsTask = isSingleDay
            ? _dataService.GetAppSessionsAsync(start.Date, start.Date.AddDays(1).AddSeconds(-1), cancellationToken)
            : null;

        HasEntityError = false;
        EntityErrorText = string.Empty;

        EntityListModel? entity;
        EntityListModel? prevEntity;
        EntityHoursModel? hours;
        EntityHoursModel? prevHours;
        try
        {
            await Task.WhenAll(entityTask, prevEntityTask, hoursTask, prevHoursTask, pageCountTask,
                prevPageCountTask, categoriesTask, sessionsTask ?? Task.CompletedTask);
            cancellationToken.ThrowIfCancellationRequested();

            entity = await entityTask;
            prevEntity = await prevEntityTask;
            hours = await hoursTask;
            prevHours = await prevHoursTask;
            _daySessions = sessionsTask != null ? (await sessionsTask).ToList() : null;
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
        CompareCaption = compareCaption;
        HourLabels = labels;

        // 概览卡片：总额取实体表的总额
        TotalTime = entity?.TotalSeconds ?? 0;
        LastTotalTime = prevEntity?.TotalSeconds ?? 0;
        TotalTimeText = Time.ToString((int)TotalTime);

        var previousRows = prevEntity?.Rows ?? [];
        WebSiteCount = rows.Count(row => row.Kind == "site");
        LastWebSiteCount = previousRows.Count(row => row.Kind == "site");
        AppCount = rows.Count - WebSiteCount;
        LastAppCount = previousRows.Count - LastWebSiteCount;
        WebTime = rows.Sum(row => row.Kind == "site" ? (double)row.Seconds : 0);
        LastWebTime = previousRows.Sum(row => row.Kind == "site" ? (double)row.Seconds : 0);
        WebTimeText = Time.ToString((int)WebTime);
        WebPageCount = await pageCountTask;
        LastWebPageCount = await prevPageCountTask;

        // 缓存原始矩阵，换主题时本地重建即可
        _entityRows = rows;
        _entityHours = hours;
        _prevEntityHours = prevHours;
        _columnCategories = await categoriesTask;
        _compareTotalsAll = ChartDataMapper.SumAllBuckets(prevHours, labels.Length);
        IsSingleDayPeriod = isSingleDay;

        var iconPaths = _entityRows.Select(r => r.Icon);
        if (_daySessions != null)
            iconPaths = iconPaths.Concat(_daySessions.Select(s => s.AppModel?.IconFile));
        var prewarmIcons = iconPaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(32);
        await Imager.EnsureDominantColorsAsync(prewarmIcons, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        RebuildUnifiedOverview();
        var apps = new List<ChartsDataModel>();
        var sites = new List<ChartsDataModel>();
        foreach (var item in UnifiedEntities)
            (item.Data is EntityModel { Kind: "site" } ? sites : apps).Add(item);
        WeekData = apps;
        (AppFrequentUseData, WebFrequentUseData, MoreData) = BuildOverviewRankings(apps, sites, FrequentUseNum, MoreNum);
        ApplyChartSeries();
        RebuildHeroSummaries();
        RebuildDayClock();
    }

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
        if (_entityRows.Count > 0) RebuildUnifiedOverview();
        RebuildDayClock();
        if (_entityHours == null) return;
        ApplyChartSeries();
    }

    private void OnEntityColorChanged(string _, string? __)
    {
        if (_entityRows.Count > 0) RebuildUnifiedOverview();
        RebuildDayClock();
    }

    private void RebuildHeroSummaries()
    {
        var total = Math.Max(1d, TotalTime);
        var topEntity = _entityRows.FirstOrDefault(r => r.Seconds > 0);
        TopEntitySummary = topEntity != null
            ? string.Format(ResourceStrings.OverviewTopEntityFormat,
                $"{topEntity.Name} · {FormatSharePercent(topEntity.Seconds, total)}")
            : string.Empty;

        var topCat = CategorySeries.FirstOrDefault(c => c.Value > 0);
        TopCategorySummary = topCat != null
            ? string.Format(ResourceStrings.OverviewTopCategoryFormat,
                $"{topCat.Name} · {topCat.Tag}")
            : string.Empty;
    }

    private void RebuildDayClock()
    {
        if (!IsSingleDayPeriod || _daySessions == null)
        {
            DayClock = ClockRingData.Empty;
            return;
        }

        var dayStart = _activeStart.Date;
        var dayEnd = dayStart.AddDays(1);
        var categoryMap = (_columnCategories ?? []).ToDictionary(c => c.ID);
        var isDark = EntityColorResolver.IsDarkTheme();
        var segments = DataPageViewModel.BuildDayClockSegments(dayStart, _daySessions, _entityHours, categoryMap, isDark);
        DayClock = DataPageViewModel.BuildRingData(
            segments,
            ClockTickMode.Hour,
            dayStart,
            dayEnd,
            DataPageViewModel.FormatClockCaption(0, dayStart, dayEnd),
            UseCategoryClockColor);
    }

    private void RebuildUnifiedOverview()
    {
        var isDark = EntityColorResolver.IsDarkTheme();
        var totalSeconds = _entityRows.Sum(r => (double)r.Seconds);
        var mapped = _entityRows
            .Select(entity =>
            {
                var model = ChartDataMapper.MapFromEntity(entity, includeBadges: true);
                model.ShareText = FormatSharePercent(entity.Seconds, totalSeconds);
                model.BarColor = EntityColorResolver.ResolveEntityColor(entity.Key, entity.Name, entity.Icon, isDark);
                return model;
            })
            .ToList();

        UnifiedEntities = mapped;
        SelectedTreemapKey = null;
        SelectedTreemapChipText = string.Empty;
        ApplyUnifiedEntityFilter();
        RebuildTreemap();
    }

    private void RebuildTreemap()
    {
        var categoryMap = (_columnCategories ?? []).ToDictionary(c => c.ID);
        var isDark = ShiJian.Client.Servicers.ThemeServicer.IsDarkVariant(Application.Current?.ActualThemeVariant);
        TreemapItems = BuildTreemapItems(_entityRows, categoryMap, UseCategoryTreemap, isDark);
    }

    internal static List<TreemapItem> BuildTreemapItems(
        IReadOnlyList<EntityModel>? rows,
        IReadOnlyDictionary<int, CategoryModel> categoryMap,
        bool useCategoryMode,
        bool isDark,
        int maxIndividualTiles = 11)
    {
        if (rows == null || rows.Count == 0) return [];

        var positive = rows.Where(r => r.Seconds > 0).OrderByDescending(r => r.Seconds).ToList();
        var total = positive.Sum(r => (double)r.Seconds);
        if (total <= 0) return [];

        if (useCategoryMode)
        {
            var grouped = positive
                .GroupBy(r =>
                {
                    if (r.CategoryId > 0 && categoryMap.TryGetValue(r.CategoryId, out var cat))
                        return (Id: cat.ID, Name: cat.Name, Color: cat.Color, IsSystem: cat.IsSystem, HasCat: true);
                    if (r.CategoryId > 0 && !string.IsNullOrWhiteSpace(r.CategoryName))
                        return (Id: r.CategoryId, Name: r.CategoryName!, Color: r.CategoryColor, IsSystem: false, HasCat: true);
                    return (Id: 0, Name: ResourceStrings.Uncategorized, Color: (string?)null, IsSystem: true, HasCat: false);
                })
                .Select(g => new
                {
                    g.Key.Id,
                    g.Key.Name,
                    g.Key.Color,
                    g.Key.IsSystem,
                    g.Key.HasCat,
                    Seconds = g.Sum(r => (double)r.Seconds)
                })
                .OrderByDescending(g => g.Seconds)
                .ToList();

            const int maxCatTiles = 8;
            var result = new List<TreemapItem>();
            foreach (var g in grouped.Take(maxCatTiles))
            {
                var hex = g.HasCat
                    ? ChartColorHelper.Resolve(g.Color, g.IsSystem)
                    : ChartColorHelper.Resolve(null, true);
                var catName = g.Name ?? ResourceStrings.Uncategorized;
                result.Add(new TreemapItem
                {
                    Key = $"cat:{g.Id}:{catName}",
                    Name = catName,
                    CategoryName = catName,
                    Value = g.Seconds,
                    DurationText = Time.ToString((int)Math.Round(g.Seconds)),
                    ShareText = FormatSharePercent(g.Seconds, total),
                    Color = hex,
                    CategoryId = g.Id,
                    Data = g.Id > 0
                        ? new ChartBadgeModel { CategoryId = g.Id, Name = catName, Type = ChartBadgeType.Category }
                        : null
                });
            }

            var restCats = grouped.Skip(maxCatTiles).ToList();
            if (restCats.Count > 0)
            {
                var restSeconds = restCats.Sum(g => g.Seconds);
                if (restSeconds > 0)
                {
                    var otherName = string.Format(ResourceStrings.TreemapOtherFormat, restCats.Count);
                    result.Add(new TreemapItem
                    {
                        Key = "cat:other",
                        Name = otherName,
                        CategoryName = ResourceStrings.Uncategorized,
                        Value = restSeconds,
                        DurationText = Time.ToString((int)Math.Round(restSeconds)),
                        ShareText = FormatSharePercent(restSeconds, total),
                        Color = "#8B949E",
                        IsOther = true
                    });
                }
            }

            return result;
        }

        var items = new List<TreemapItem>();
        foreach (var row in positive.Take(maxIndividualTiles))
        {
            items.Add(new TreemapItem
            {
                Key = row.Key,
                Name = row.Name,
                CategoryName = string.IsNullOrWhiteSpace(row.CategoryName) ? ResourceStrings.Uncategorized : row.CategoryName,
                Value = row.Seconds,
                DurationText = Time.ToString(row.Seconds),
                ShareText = FormatSharePercent(row.Seconds, total),
                Color = EntityColorResolver.ResolveEntityColor(row.Key, row.Name, row.Icon, isDark),
                CategoryId = row.CategoryId,
                Data = row
            });
        }

        var restRows = positive.Skip(maxIndividualTiles).ToList();
        if (restRows.Count > 0)
        {
            var restSeconds = restRows.Sum(r => (double)r.Seconds);
            if (restSeconds > 0)
            {
                var otherName = string.Format(ResourceStrings.TreemapOtherFormat, restRows.Count);
                items.Add(new TreemapItem
                {
                    Key = "entity:other",
                    Name = otherName,
                    CategoryName = ResourceStrings.ClockLegendOther,
                    Value = restSeconds,
                    DurationText = Time.ToString((int)Math.Round(restSeconds)),
                    ShareText = FormatSharePercent(restSeconds, total),
                    Color = "#8B949E",
                    IsOther = true
                });
            }
        }

        return items;
    }

    internal static string FormatSharePercent(double value, double total)
    {
        if (total <= 0 || value <= 0) return "0%";
        var pct = value / total * 100d;
        if (pct < 0.1) return "<0.1%";
        if (pct >= 10) return $"{Math.Round(pct, 1):0.#}%";
        return $"{Math.Round(pct, 1):0.0}%";
    }

    private void ApplyUnifiedEntityFilter()
    {
        var source = UnifiedEntities;
        if (source.Count == 0)
        {
            FilteredUnifiedEntities = [];
            UnifiedEntityCountText = "0";
            return;
        }

        var keyword = EntitySearchText?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(keyword))
        {
            FilteredUnifiedEntities = source;
            UnifiedEntityCountText = source.Count.ToString();
            return;
        }

        var filtered = source
            .Where(item =>
                (item.Name?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (item.CategoryName?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (item.PopupText?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false))
            .ToList();

        FilteredUnifiedEntities = filtered;
        UnifiedEntityCountText = $"{filtered.Count}/{source.Count}";
    }

    private void ClearTreemapSelection()
    {
        SelectedTreemapKey = null;
        SelectedTreemapChipText = string.Empty;
        foreach (var item in UnifiedEntities)
            item.IsSelected = false;
    }

    private void OnTreemapClick(object? param)
    {
        if (param is not TreemapItem tile)
        {
            ClearTreemapSelection();
            return;
        }

        SelectedTreemapChipText = string.Format(ResourceStrings.TreemapSelectedFormat, tile.Name);

        if (tile.IsOther)
        {
            foreach (var item in UnifiedEntities) item.IsSelected = false;
            return;
        }

        ChartsDataModel? scrollTarget = null;
        if (UseCategoryTreemap)
        {
            var isUncategorized = tile.CategoryId <= 0;
            foreach (var item in UnifiedEntities)
            {
                var matched = item.Data is EntityModel entity && (isUncategorized
                    ? entity.CategoryId <= 0
                    : entity.CategoryId == tile.CategoryId);
                item.IsSelected = matched;
                if (matched && scrollTarget == null)
                    scrollTarget = item;
            }
        }
        else
        {
            foreach (var item in UnifiedEntities)
            {
                var matched = item.Data is EntityModel entity &&
                              string.Equals(entity.Key, tile.Key, StringComparison.Ordinal);
                item.IsSelected = matched;
                if (matched) scrollTarget = item;
            }
        }

        if (scrollTarget != null)
        {
            if (!FilteredUnifiedEntities.Contains(scrollTarget))
                EntitySearchText = string.Empty;
            ScrollTargetEntity = scrollTarget;
        }
    }

    private async Task OnTreemapDoubleClickAsync(object? param)
    {
        if (param is not TreemapItem tile) return;

        if (tile.IsOther)
        {
            OnOpenRanking("all");
            return;
        }

        if (tile.Data is ChartBadgeModel badge && badge.CategoryId > 0)
        {
            OnCategoryClick(badge);
            return;
        }

        if (tile.Data is EntityModel entity)
        {
            await OnToDetailAsync(new ChartsDataModel { Data = entity });
        }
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
        if (obj is ClockSegment { Data: EntityModel clockEntity })
        {
            obj = new ChartsDataModel { Data = clockEntity };
        }
        else if (obj is ClockSegment { Data: AppModel clockApp })
        {
            _navigationService.NavigateTo(nameof(DetailPage), DetailNavigationContext.Create(clockApp, TabbarSelectedIndex, _activeStart));
            return;
        }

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
        EntityColorResolver.EntityColorChanged -= OnEntityColorChanged;
        _entityHours = null;
        _prevEntityHours = null;
        _daySessions = null;
        DayClock = ClockRingData.Empty;
        _compareTotalsAll = [];
        CompareValues = [];
        WeekData = [];
        AppFrequentUseData = [];
        WebFrequentUseData = [];
        MoreData = [];
        TreemapItems = [];
        UnifiedEntities = [];
        FilteredUnifiedEntities = [];
        _entityRows = [];
        HourSeries = [];
        HourLabels = [];
        CategorySeries = [];
        base.Dispose();
    }

}
