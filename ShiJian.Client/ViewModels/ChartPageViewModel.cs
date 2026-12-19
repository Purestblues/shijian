using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Controls.Select;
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
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Models.Data;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Models.Web;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.Views;

namespace ShiJian.Client.ViewModels;

public partial class ChartPageViewModel : ChartPageModel
{
    private readonly ConfigModel _config;
    private readonly IEntityData _entityData;
    private readonly IData _dataService;
    private readonly IAppData _appDataService;
    private readonly IWebData _webDataService;
    private readonly ICategorys _categoryService;
    private readonly INavigationService _navigationService;
    private readonly IStateService _stateService;
    private readonly IAppEventService _appEventService;
    private EntityHoursModel? _cachedEntityHours;
    private EntityHoursModel? _cachedPrevEntityHours;
    private EntityListModel? _cachedEntityList;
    private EntityListModel? _cachedPrevEntityList;
    private double[] _cachedBucketTotals = [];
    private double[] _cachedCompareTotals = [];
    private DateTime _activeStart = DateTime.Now.Date;
    private DateTime _activeEnd = DateTime.Now.Date;
    private string _activePeriodLabel = string.Empty;
    private int _appCount;
    private double _totalTime;

    public ChartPageViewModel(
        IEntityData entityData,
        IData dataService,
        IAppData appData,
        ICategorys categories,
        INavigationService navigationService,
        IWebData webData,
        IAppConfig appConfig,
        IStateService stateService,
        IAppEventService appEventService)
    {
        _entityData = entityData;
        _dataService = dataService;
        _appDataService = appData;
        _categoryService = categories;
        _navigationService = navigationService;
        _webDataService = webData;
        _stateService = stateService;
        _config = appConfig.GetConfig();
        _appEventService = appEventService;

        ToDetailCommand = AsyncRelayCommand.CreateFromTask<object>(OnToDetailAsync).DisposeWith(Disposables);
        OpenEntityDetailCommand = AsyncRelayCommand.CreateFromTask<object>(OnOpenEntityDetailAsync).DisposeWith(Disposables);
        RefreshCommand = AsyncRelayCommand.CreateFromTask<object>(OnRefreshAsync).DisposeWith(Disposables);
        OpenRankingCommand = AsyncRelayCommand.Create<object>(OnOpenRanking).DisposeWith(Disposables);
        CategoryClickCommand = AsyncRelayCommand.Create<object>(OnCategoryClick).DisposeWith(Disposables);
        ClearColumnSelectionCommand = AsyncRelayCommand.Create(() => { ColumnSelectedIndex = -1; }).DisposeWith(Disposables);

        Initialize();

        ChartColorHelper.ThemeChanged += OnThemeChanged;
        EntityColorResolver.EntityColorChanged += OnEntityColorChanged;

        RefreshOnChange(
            _appEventService.AppChanged,
            _appEventService.WebSiteChanged,
            RefreshAsync);
    }

    public ICommand ToDetailCommand { get; }
    public ICommand OpenEntityDetailCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand OpenRankingCommand { get; }
    public ICommand CategoryClickCommand { get; }
    public ICommand ClearColumnSelectionCommand { get; }

    private void Initialize()
    {
        TabbarData = [ResourceStrings.Daily, ResourceStrings.Weekly, ResourceStrings.Monthly, ResourceStrings.Yearly];

        PeriodOptions =
        [
            new() { Id = 0, Name = ResourceStrings.Daily },
            new() { Id = 1, Name = ResourceStrings.Weekly },
            new() { Id = 2, Name = ResourceStrings.Monthly },
            new() { Id = 3, Name = ResourceStrings.Yearly }
        ];

        SelectedPeriod = PeriodOptions[0];
        RankingFilterOptions =
        [
            new() { Id = 0, Name = ResourceStrings.ChartFilterAll },
            new() { Id = 1, Name = ResourceStrings.ChartFilterApps },
            new() { Id = 2, Name = ResourceStrings.ChartFilterSites }
        ];
        SelectedRankingFilter = RankingFilterOptions[0];
        Date = DateTime.Now;
        WeekDate = DateTime.Now;
        MonthDate = DateTime.Now;
        YearDate = DateTime.Now;
        TabbarSelectedIndex = 0;

        WhenPropertyChanged(this, x => x.Date, _ => OnDateChangedAsync());
        WhenPropertyChanged(this, x => x.TabbarSelectedIndex, _ => OnTabbarChangedAsync());
        WhenPropertyChanged(this, x => x.WeekDate, _ => OnWeekDateChangedAsync());
        WhenPropertyChanged(this, x => x.MonthDate, _ => OnMonthDateChangedAsync());
        WhenPropertyChanged(this, x => x.YearDate, _ => OnYearDateChangedAsync());
        WhenPropertyChanged(this, x => x.SelectedRankingFilter, _ =>
        {
            RebuildRankingFromCache();
            return Task.CompletedTask;
        });
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.ColumnSelectedIndex)
            .ObserveOn(AvaloniaContextScheduler.Instance)
            .Select(_ => RxObservable.FromAsync(async ct => await LoadSelectedColDataAsync(ct)))
            .Switch()
            .Subscribe()
            .DisposeWith(Disposables);


        WhenPropertyChanged(this, x => x.SelectedPeriod, p =>
        {
            if (p != null) TabbarSelectedIndex = p.Id;
            return Task.CompletedTask;
        });
    }

    public override Task OnNavigatedToAsync()
    {
        var restored = TryRestoreState(_navigationService, _stateService);
        var hasInMemoryCache = restored && _cachedEntityHours != null && _cachedEntityList != null;
        return RestoreCachedDataOrLoadAsync(
            hasInMemoryCache,
            _stateService,
            _appEventService,
            () => ExecuteAsync(LoadDataAsync));
    }

    public override void OnNavigatedFrom()
    {
        SaveState(_stateService);
        SaveCachedDataVersion(_stateService, _appEventService);
        base.OnNavigatedFrom();
    }

    private Task OnDateChangedAsync() => ExecuteAsync(LoadDayDataAsync);

    private Task OnTabbarChangedAsync() => ExecuteAsync(async ct =>
    {
        IsCanColumnSelect = true;
        await LoadDataAsync(ct);
    });

    private Task OnWeekDateChangedAsync() => ExecuteAsync(async ct =>
    {
        if (TabbarSelectedIndex != 1) return;
        await LoadWeekDataAsync(ct);
    });

    private Task OnMonthDateChangedAsync() => ExecuteAsync(async ct =>
    {
        if (TabbarSelectedIndex != 2) return;
        await LoadMonthlyDataAsync(ct);
    });

    private Task OnYearDateChangedAsync() => ExecuteAsync(async ct =>
    {
        if (TabbarSelectedIndex != 3) return;
        await LoadYearDataAsync(ct);
    });

    private Task OnRefreshAsync(object _) => ExecuteAsync(LoadDataAsync);

    public override Task RefreshAsync() => ExecuteAsync(LoadDataAsync);



    /// <summary>主题切换后分类色要按新背景重算：重拉当前页面数据（本地服务，开销可忽略）</summary>
    private void OnThemeChanged()
    {
        if ((Data?.Count ?? 0) == 0) return;
        _ = ExecuteAsync(LoadDataAsync);
    }

    private async Task OnToDetailAsync(object obj)
    {
        if (obj is not ChartsDataModel chartData) return;

        var date = GetCurrentPeriodDate();
        try
        {
            if (chartData.Data is EntityModel entity)
            {
                await NavigateToEntityAsync(entity, date);
                return;
            }

            if (chartData.Data is WebSiteModel webSite)
                _navigationService.NavigateTo(nameof(WebSiteDetailPage), WebSiteDetailNavigationContext.Create(webSite, TabbarSelectedIndex, date));
            else if (chartData.Data is DailyLogModel { AppModel: not null } daily)
                _navigationService.NavigateTo(nameof(DetailPage), DetailNavigationContext.Create(daily.AppModel, TabbarSelectedIndex, date));
            else if (chartData.Data is HoursLogModel { AppModel: not null } hours)
                _navigationService.NavigateTo(nameof(DetailPage), DetailNavigationContext.Create(hours.AppModel, 0, Date));
        }
        catch (Exception ex)
        {
            Logger.Error("打开详情页失败", ex);
        }
    }

    private async Task OnOpenEntityDetailAsync(object obj)
    {
        EntityModel? entity = obj switch
        {
            ChartRankingRowItem row => row.Entity,
            ChartMoverItem mover => mover.Entity,
            EntityModel e => e,
            _ => null
        };
        if (entity == null) return;

        try
        {
            await NavigateToEntityAsync(entity, GetCurrentPeriodDate());
        }
        catch (Exception ex)
        {
            Logger.Error("打开详情页失败", ex);
        }
    }

    private async Task NavigateToEntityAsync(EntityModel entity, DateTime date)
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
    }

    private DateTime GetCurrentPeriodDate() =>
        TabbarSelectedIndex switch { 0 => Date, 1 => WeekDate, 2 => MonthDate, 3 => YearDate, _ => DateTime.Now };

    private void OnOpenRanking(object? param)
    {
        var filter = param switch
        {
            UsageRankingFilter f => f,
            string s when s.Equals("apps", StringComparison.OrdinalIgnoreCase) => UsageRankingFilter.Apps,
            string s when s.Equals("sites", StringComparison.OrdinalIgnoreCase) => UsageRankingFilter.Sites,
            string s when s.Equals("ranking", StringComparison.OrdinalIgnoreCase) => SelectedRankingFilter?.Id switch
            {
                1 => UsageRankingFilter.Apps,
                2 => UsageRankingFilter.Sites,
                _ => UsageRankingFilter.All
            },
            _ => UsageRankingFilter.All
        };

        _navigationService.NavigateTo(
            nameof(UsageRankingPage),
            new UsageRankingNavigationContext(
                _activeStart,
                _activeEnd,
                string.IsNullOrEmpty(_activePeriodLabel) ? _activeStart.ToString("d", SystemLanguage.CurrentCultureInfo) : _activePeriodLabel,
                TabbarSelectedIndex,
                false,
                filter));
    }

    private void OnCategoryClick(object? param)
    {
        var (categoryId, name) = param switch
        {
            ChartCategoryBreakdownItem item when item.CategoryId > 0 => (item.CategoryId, item.Name),
            ChartRankingRowItem row when row.CategoryId > 0 => (row.CategoryId, row.CategoryName ?? string.Empty),
            ChartBadgeModel badge when badge.CategoryId > 0 => (badge.CategoryId, badge.Name),
            _ => (0, string.Empty)
        };
        if (categoryId <= 0) return;

        _navigationService.NavigateTo(
            nameof(CategorySummaryPage),
            CategorySummaryNavigationContext.Create(CategorySummaryKind.Unified, categoryId, name));
    }

    private async Task LoadDataAsync(CancellationToken cancellationToken)
    {
        switch (TabbarSelectedIndex)
        {
            case 0:
                NameIndexStart = 0;
                await LoadDayDataAsync(cancellationToken);
                break;
            case 1:
                NameIndexStart = 0;
                await LoadWeekDataAsync(cancellationToken);
                break;
            case 2:
                NameIndexStart = 1;
                await LoadMonthlyDataAsync(cancellationToken);
                break;
            case 3:
                NameIndexStart = 1;
                await LoadYearDataAsync(cancellationToken);
                break;
        }
    }

    private Task LoadDayDataAsync(CancellationToken cancellationToken)
    {
        var start = Date.Date;
        var prev = start.AddDays(-1);
        return LoadPeriodDataAsync(start, start, prev, prev, "hour", null, cancellationToken);
    }

    private Task LoadWeekDataAsync(CancellationToken cancellationToken)
    {
        var culture = SystemLanguage.CurrentCultureInfo;
        var weekDateArr = GetWeekRange(WeekDate);
        var prevWeek = GetWeekRange(WeekDate.AddDays(-7));
        var toText = Application.Current?.Resources["To"] as string ?? "To";
        WeekDateStr = $"{weekDateArr.Start.ToString("d", culture)} {toText} {weekDateArr.End.ToString("d", culture)}";

        string[] weekNames =
        [
            ResourceStrings.Monday, ResourceStrings.Tuesday, ResourceStrings.Wednesday,
            ResourceStrings.Thursday, ResourceStrings.Friday, ResourceStrings.Saturday, ResourceStrings.Sunday
        ];
        return LoadPeriodDataAsync(weekDateArr.Start, weekDateArr.End, prevWeek.Start, prevWeek.End,
            "day", weekNames, cancellationToken);
    }

    private Task LoadMonthlyDataAsync(CancellationToken cancellationToken)
    {
        var dateArr = Time.GetMonthDate(MonthDate);
        var prevArr = Time.GetMonthDate(MonthDate.AddMonths(-1));
        return LoadPeriodDataAsync(dateArr[0], dateArr[1], prevArr[0], prevArr[1],
            "day", null, cancellationToken);
    }

    private Task LoadYearDataAsync(CancellationToken cancellationToken)
    {
        var yearArr = Time.GetYearDate(YearDate);
        var prevArr = Time.GetYearDate(YearDate.AddYears(-1));
        var names = new string[12];
        for (var i = 0; i < 12; i++)
            names[i] = Application.Current?.Resources[$"{i + 1}Month"] as string ?? $"{i + 1}";

        return LoadPeriodDataAsync(yearArr[0], yearArr[1], prevArr[0], prevArr[1],
            "month", names, cancellationToken);
    }

    private async Task LoadPeriodDataAsync(
        DateTime start, DateTime end, DateTime prevStart, DateTime prevEnd,
        string buckets, string[]? columnNames, CancellationToken cancellationToken)
    {
        ColumnSelectedIndex = -1;
        DataMaximum = 0;
        HasEntityError = false;
        EntityErrorText = string.Empty;
        SelectedColumnSummary = string.Empty;
        HasSelectedColumn = false;

        // 统计页统一展示应用与网站：取站点独立成行口径并合并聚合所有分类与实体榜单
        var hoursTask = _entityData.GetEntityHoursAsync(start, end, buckets, false, cancellationToken);
        var prevHoursTask = _entityData.GetEntityHoursAsync(prevStart, prevEnd, buckets, false, cancellationToken);
        var listTask = _entityData.GetEntityListAsync(start, end, false, cancellationToken);
        var prevListTask = _entityData.GetEntityListAsync(prevStart, prevEnd, false, cancellationToken);
        var summaryTask = _entityData.GetEntitySummaryAsync(start, end, false, cancellationToken);
        var prevSummaryTask = _entityData.GetEntitySummaryAsync(prevStart, prevEnd, false, cancellationToken);
        var categoriesTask = _categoryService.GetCategoriesAsync(cancellationToken);
        var sessionStart = start.Date;
        var sessionEnd = end.Date.AddDays(1).AddSeconds(-1);
        Task<IEnumerable<AppSessionModel>>? sessionsTask = TabbarSelectedIndex != 2
            ? _dataService.GetAppSessionsAsync(sessionStart, sessionEnd, cancellationToken)
            : null;

        EntityHoursModel? entityHours;
        EntityHoursModel? prevEntityHours;
        EntityListModel? entityList;
        EntityListModel? prevEntityList;
        EntitySummaryModel? summary;
        EntitySummaryModel? prevSummary;
        IReadOnlyList<CategoryModel> categories;
        List<AppSessionModel> sessions;
        try
        {
            await Task.WhenAll(hoursTask, prevHoursTask, listTask, prevListTask, summaryTask, prevSummaryTask, categoriesTask);
            entityHours = await hoursTask;
            prevEntityHours = await prevHoursTask;
            entityList = await listTask;
            prevEntityList = await prevListTask;
            summary = await summaryTask;
            prevSummary = await prevSummaryTask;
            categories = await categoriesTask;
            sessions = sessionsTask != null ? (await sessionsTask).ToList() : [];
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            HasEntityError = true;
            EntityErrorText = ChartDataMapper.FormatEntityLoadError(ex);
            Logger.Warn($"统计页实体数据加载失败：{ex.Message}");
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        _cachedEntityHours = entityHours;
        _cachedPrevEntityHours = prevEntityHours;
        _cachedEntityList = entityList;
        _cachedPrevEntityList = prevEntityList;
        _activeStart = start;
        _activeEnd = end;

        var prewarmIcons = (entityList?.Rows
                .OrderByDescending(r => r.Seconds)
                .Select(r => r.Icon) ?? [])
            .Concat(entityHours?.Rows.Select(r => r.Icon) ?? [])
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(32);
        await Imager.EnsureDominantColorsAsync(prewarmIcons, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var culture = SystemLanguage.CurrentCultureInfo;
        var compareLabel = TabbarSelectedIndex switch
        {
            0 => ResourceStrings.Yesterday,
            1 => ResourceStrings.LastWeek,
            2 => ResourceStrings.LastMonth,
            3 => ResourceStrings.LastYear,
            _ => ResourceStrings.Yesterday
        };
        _activePeriodLabel = TabbarSelectedIndex switch
        {
            0 => start.ToString("d", culture),
            1 => WeekDateStr,
            2 => start.ToString("yyyy/MM", culture),
            3 => start.ToString("yyyy", culture),
            _ => start.ToString("d", culture)
        };
        PeriodSubtitle = $"{_activePeriodLabel} · {string.Format(ResourceStrings.ChartComparedToFormat, compareLabel)}";

        var visualMap = ChartDataMapper.ToVisualMap(categories, ResourceStrings.Uncategorized);
        var categoryData = ChartDataMapper.BuildUnifiedCategorySeries(
            entityHours,
            visualMap,
            ResourceStrings.Uncategorized,
            columnNames);

        var prevCategoryData = ChartDataMapper.BuildUnifiedCategorySeries(
            prevEntityHours,
            visualMap,
            ResourceStrings.Uncategorized,
            columnNames);

        var totalUse = categoryData.Sum(m => m.Value);
        if (totalUse <= 0 && (entityList?.TotalSeconds ?? 0) > 0)
            totalUse = entityList!.TotalSeconds;
        _totalTime = totalUse;
        Data = categoryData;
        RadarData = categoryData;
        PrevRadarData = prevCategoryData;
        RadarCompareLabel = compareLabel;
        HasRadarCompare = categoryData.Count > 2 && prevCategoryData.Any(m => m.Value > 0);
        HasRadarData = categoryData.Count > 2;
        TotalHours = Time.ToHoursString(totalUse);
        TotalDurationText = Time.ToString((int)totalUse);

        var bucketCount = ResolveBucketCount(TabbarSelectedIndex, start, entityHours, columnNames);
        var bucketTotals = ChartDataMapper.SumAllBuckets(entityHours, bucketCount);
        var compareTotals = ChartDataMapper.SumAllBuckets(prevEntityHours, bucketCount);
        _cachedBucketTotals = bucketTotals;
        _cachedCompareTotals = compareTotals;
        CompareValues = compareTotals;

        TrendTitle = TabbarSelectedIndex switch
        {
            0 => ResourceStrings.ChartTrendDayTitle,
            1 => ResourceStrings.ChartTrendWeekTitle,
            2 => ResourceStrings.ChartTrendMonthTitle,
            3 => ResourceStrings.ChartTrendYearTitle,
            _ => ResourceStrings.ChartTrendDayTitle
        };
        CompareToggleText = $"{ResourceStrings.ChartComparePrefix}{compareLabel}";

        var peakAndAvg = ComputePeakAndAverage(bucketTotals, TabbarSelectedIndex, start, columnNames);
        PeakOrAvgCaption = peakAndAvg.Caption;
        PeakOrAvgValue = peakAndAvg.Value;
        PeakOrAvgUnit = peakAndAvg.Unit;
        PeakOrAvgSubText = peakAndAvg.SubText;
        TrendPeakText = peakAndAvg.PeakSummary;
        TrendAvgText = peakAndAvg.AvgSummary;

        var rows = entityList?.Rows ?? [];
        var topRows = rows.OrderByDescending(r => r.Seconds).Take(5).ToList();
        TopData = ChartDataMapper.MapFromEntities(topRows, includeBadges: false);
        TopHours = TopData.Count > 0 ? Time.ToHoursString(TopData[0].Value) : "0";

        var appRowsCount = rows.Count(r => r.Kind != "site");
        var siteRowsCount = rows.Count(r => r.Kind == "site");
        _appCount = rows.Count > 0 ? rows.Count : ((summary?.AppCount ?? 0) + (summary?.SiteCount ?? 0));
        AppCount = _appCount.ToString();
        EntitySplitText = string.Format(ResourceStrings.ChartEntitySplitFormat,
            rows.Count > 0 ? appRowsCount : summary?.AppCount ?? 0,
            rows.Count > 0 ? siteRowsCount : summary?.SiteCount ?? 0);

        var topEntity = topRows.FirstOrDefault() ?? summary?.TopApp;
        Top1App = topEntity != null
            ? new AppModel { ID = topEntity.EntityId, Description = topEntity.Name, IconFile = topEntity.Icon ?? string.Empty }
            : null!;

        PopulateFocusCard(summary, topEntity);
        PopulateActiveSpanAndHeatmap(summary, sessions, bucketTotals, sessionStart, sessionEnd);
        ApplyDiffData(prevSummary, prevEntityList, compareLabel);

        CategoryBreakdown = BuildCategoryBreakdown(
            entityHours,
            prevEntityHours,
            visualMap,
            ResourceStrings.Uncategorized,
            compareLabel,
            ResourceStrings.ChartNewLabel);

        RebuildRankingFromCache();

        MoversTitle = string.Format(ResourceStrings.ChartMoversPeriodFormat, compareLabel);
        var (rising, falling) = BuildTopMovers(entityList, prevEntityList, take: 3);
        RisingMovers = rising;
        FallingMovers = falling;
        HasRisingMovers = rising.Count > 0;
        HasFallingMovers = falling.Count > 0;

        PopulateMixAndRhythm(rows, summary, bucketTotals, start);
    }

    private void PopulateFocusCard(EntitySummaryModel? summary, EntityModel? topEntity)
    {
        var longestFocus = summary?.LongestSessionSeconds > 0
            ? summary.LongestSessionSeconds
            : (long)(topEntity?.Seconds ?? 0);
        FocusValue = Time.ToString((int)longestFocus);
        FocusSubLabel = topEntity?.Name ?? string.Empty;

        var avgText = $"{ResourceStrings.ChartAvgSession} {Time.ToString((int)(summary?.AverageSessionSeconds ?? 0))}";
        if (TabbarSelectedIndex == 0 &&
            summary?.FirstSessionStart is { } firstStart &&
            summary.LastSessionEnd is { } lastEnd)
        {
            var span = $"{ToLocal(firstStart):HH:mm}–{ToLocal(lastEnd):HH:mm}";
            FocusDetailText = $"{avgText} · {span}";
        }
        else
        {
            var sessionText = string.Format(ResourceStrings.ChartSessionsCount, summary?.SessionCount ?? 0);
            FocusDetailText = $"{avgText} · {sessionText}";
        }
    }

    private void PopulateActiveSpanAndHeatmap(
        EntitySummaryModel? summary,
        IReadOnlyList<AppSessionModel> sessions,
        double[] bucketTotals,
        DateTime rangeStart,
        DateTime rangeEnd)
    {
        var namedSpans = sessions
            .Select(s => (Start: ToLocal(s.StartTime), End: ToLocal(s.EndTime), Name: s.AppModel?.GetDisplayName() ?? string.Empty))
            .Where(x => x.End > x.Start)
            .ToList();
        var spans = namedSpans.Select(x => (x.Start, x.End)).ToList();

        Heatmap = HeatmapBuilder.Build(TabbarSelectedIndex, namedSpans, spans, bucketTotals, rangeStart, rangeEnd);

        DateTime? first = summary?.FirstSessionStart is { } fs ? ToLocal(fs)
            : (spans.Count > 0 ? spans.Min(s => s.Start) : null);
        DateTime? last = summary?.LastSessionEnd is { } le ? ToLocal(le)
            : (spans.Count > 0 ? spans.Max(s => s.End) : null);

        if (TabbarSelectedIndex == 0)
        {
            var activeHours = bucketTotals.Count(v => v > 0);
            if (first.HasValue && last.HasValue)
            {
                ActiveSpanValue = $"{first.Value:HH:mm} – {last.Value:HH:mm}";
                ActiveSpanSubText = string.Format(
                    ResourceStrings.ChartActiveSpanDaySubFormat,
                    first.Value.ToString("HH:mm"),
                    last.Value.ToString("HH:mm"),
                    activeHours);
            }
            else
            {
                ActiveSpanValue = "—";
                ActiveSpanSubText = ResourceStrings.NoData;
            }
            return;
        }

        int activeDays;
        if (TabbarSelectedIndex is 1 or 2)
        {
            activeDays = bucketTotals.Count(v => v > 0);
        }
        else
        {
            activeDays = spans.Select(s => s.Start.Date).Distinct().Count();
        }

        ActiveSpanValue = activeDays > 0
            ? string.Format(ResourceStrings.ChartActiveDaysValueFormat, activeDays)
            : "—";
        ActiveSpanSubText = first.HasValue && last.HasValue
            ? string.Format(
                ResourceStrings.ChartActiveSpanMultiSubFormat,
                first.Value.ToString("MM/dd HH:mm"),
                last.Value.ToString("MM/dd HH:mm"))
            : ResourceStrings.NoData;
    }

    private void PopulateMixAndRhythm(
        IReadOnlyList<EntityModel> rows,
        EntitySummaryModel? summary,
        double[] bucketTotals,
        DateTime start)
    {
        long appSeconds = rows.Count > 0
            ? rows.Where(r => r.Kind != "site").Sum(r => (long)r.Seconds)
            : summary?.AppNetSeconds ?? 0;
        long siteSeconds = rows.Count > 0
            ? rows.Where(r => r.Kind == "site").Sum(r => (long)r.Seconds)
            : summary?.SiteSeconds ?? 0;
        var sumMix = appSeconds + siteSeconds;

        var appPct = sumMix > 0 ? Math.Round((double)appSeconds / sumMix * 100) : 0;
        var sitePct = sumMix > 0 ? 100 - appPct : 0;

        AppMixDurationText = Time.ToString((int)appSeconds);
        AppMixShareText = $"{appPct:0}%";
        AppMixRatio = sumMix > 0 ? (double)appSeconds / sumMix : 0;

        SiteMixDurationText = Time.ToString((int)siteSeconds);
        SiteMixShareText = $"{sitePct:0}%";
        SiteMixRatio = sumMix > 0 ? (double)siteSeconds / sumMix : 0;
        HasMixData = sumMix > 0;

        WebPageCountText = string.Format(ResourceStrings.ChartWebPagesCount, summary?.WebPageCount ?? 0);

        var rhythm = BuildRhythmBands(bucketTotals, TabbarSelectedIndex, start);
        RhythmBands = rhythm;
        RhythmColumns = TabbarSelectedIndex is 1 or 2 ? 2 : 4;
    }

    private void RebuildRankingFromCache()
    {
        var filterId = SelectedRankingFilter?.Id ?? 0;
        var rows = BuildRankingRows(
            _cachedEntityList,
            _cachedPrevEntityList,
            filterId,
            take: 8,
            ResourceStrings.ChartNewLabel,
            EntityColorResolver.IsDarkTheme());
        RankingRows = rows;
        HasRankingRows = rows.Count > 0;
    }

    private void OnEntityColorChanged(string _, string? __)
    {
        RebuildRankingFromCache();
        if (HasSelectedColumn)
            DayHoursData = SliceBucketEntities(_cachedEntityHours, ColumnSelectedIndex, EntityColorResolver.IsDarkTheme());
    }

    private void ApplyDiffData(EntitySummaryModel? prevSummary, EntityListModel? prevEntityList, string compareLabel)
    {
        var lastAppCount = (prevEntityList?.Rows.Count > 0)
            ? prevEntityList.Rows.Count
            : (prevSummary?.AppCount ?? 0) + (prevSummary?.SiteCount ?? 0);
        double lastTotalTime = (prevEntityList?.TotalSeconds ?? 0) > 0
            ? prevEntityList!.TotalSeconds
            : prevSummary?.TotalSeconds ?? 0;

        var diffTotalTime = lastTotalTime == 0
            ? (_totalTime > 0 ? 100 : 0)
            : (_totalTime - lastTotalTime) / lastTotalTime * 100;

        DiffTotalTimeType = diffTotalTime > 0 ? "1" : diffTotalTime < 0 ? "-1" : "0";
        DiffTotalTimeValue = DiffTotalTimeType == "0" ? string.Empty :
            diffTotalTime >= 100 ? "100%" : Math.Abs(diffTotalTime).ToString("f1") + "%";

        var signedDeltaSeconds = (int)Math.Round(_totalTime - lastTotalTime);
        TotalDeltaDiffText = signedDeltaSeconds == 0
            ? string.Empty
            : $"{compareLabel} {(signedDeltaSeconds > 0 ? "+" : "-")}{Time.ToString(Math.Abs(signedDeltaSeconds))}";

        var diffAppCount = _appCount - lastAppCount;
        DiffAppCountType = diffAppCount > 0 ? "1" : diffAppCount < 0 ? "-1" : "0";
        DiffAppCountValue = DiffAppCountType == "0" ? string.Empty : Math.Abs(diffAppCount).ToString();
    }

    private Task LoadSelectedColDataAsync(CancellationToken cancellationToken = default)
    {
        if (ColumnSelectedIndex < 0)
        {
            DayHoursSelectedTime = string.Empty;
            DayHoursData = [];
            SelectedColumnSummary = string.Empty;
            HasSelectedColumn = false;
            return Task.CompletedTask;
        }

        DayHoursSelectedTime = FormatSelectedColumnTime(ColumnSelectedIndex);
        DayHoursData = SliceBucketEntities(_cachedEntityHours, ColumnSelectedIndex, EntityColorResolver.IsDarkTheme());

        var curSec = ColumnSelectedIndex < _cachedBucketTotals.Length ? (int)_cachedBucketTotals[ColumnSelectedIndex] : 0;
        var prevSec = ColumnSelectedIndex < _cachedCompareTotals.Length ? (int)_cachedCompareTotals[ColumnSelectedIndex] : 0;
        SelectedColumnSummary = prevSec > 0
            ? $"{DayHoursSelectedTime} · {Time.ToString(curSec)} ({RadarCompareLabel} {Time.ToString(prevSec)})"
            : $"{DayHoursSelectedTime} · {Time.ToString(curSec)}";
        HasSelectedColumn = true;
        return Task.CompletedTask;
    }

    private string FormatSelectedColumnTime(int index)
    {
        var culture = SystemLanguage.CurrentCultureInfo;
        if (TabbarSelectedIndex == 0)
        {
            var time = new DateTime(Date.Year, Date.Month, Date.Day, Math.Clamp(index, 0, 23), 0, 0);
            return time.ToString($"{culture.DateTimeFormat.ShortDatePattern} HH", culture);
        }
        if (TabbarSelectedIndex == 1)
        {
            var weekDateArr = GetWeekRange(WeekDate);
            return weekDateArr.Start.AddDays(index).ToString("d", culture);
        }
        if (TabbarSelectedIndex == 2)
        {
            var dateArr = Time.GetMonthDate(MonthDate);
            return dateArr[0].AddDays(index).ToString("d", culture);
        }
        var monthStart = new DateTime(YearDate.Year, Math.Clamp(index + 1, 1, 12), 1);
        return monthStart.ToString(culture.DateTimeFormat.YearMonthPattern, culture);
    }

    private static List<ChartsDataModel> SliceBucketEntities(EntityHoursModel? hours, int bucketIndex, bool isDark)
    {
        if (hours == null || bucketIndex < 0) return [];

        var entities = hours.Rows
            .Where(r => bucketIndex < r.Values.Length && r.Values[bucketIndex] > 0)
            .Select(r => r.ToEntityModel((int)r.Values[bucketIndex]));

        var mapped = ChartDataMapper.MapFromEntities(entities, includeBadges: true);
        foreach (var item in mapped)
        {
            if (item.Data is EntityModel entity)
                item.BarColor = EntityColorResolver.ResolveEntityColor(entity.Key, entity.Name, entity.Icon, isDark);
        }
        return mapped;
    }

    private static (DateTime Start, DateTime End) GetWeekRange(DateTime date)
    {
        var dayOfWeek = (int)date.DayOfWeek;
        dayOfWeek = dayOfWeek == 0 ? 7 : dayOfWeek;
        var start = date.Date.AddDays(-(dayOfWeek - 1));
        var end = start.AddDays(6).Date.AddHours(23).AddMinutes(59).AddSeconds(59);
        return (start, end);
    }

    private static DateTime ToLocal(DateTime utc) =>
        utc.Kind == DateTimeKind.Local ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();

    private static int ResolveBucketCount(
        int periodType,
        DateTime start,
        EntityHoursModel? hours,
        string[]? columnNames)
    {
        var fromHours = hours?.BucketCount ?? 0;
        var fromRows = hours?.Rows.Count > 0 ? hours.Rows.Max(r => r.Values?.Length ?? 0) : 0;
        var fallback = periodType switch
        {
            0 => 24,
            1 => 7,
            2 => DateTime.DaysInMonth(start.Year, start.Month),
            3 => 12,
            _ => columnNames?.Length ?? 0
        };
        return Math.Max(fallback, Math.Max(fromHours, fromRows));
    }

    internal static (string Text, int Direction) FormatPercentDelta(double current, double previous, string newLabel)
    {
        if (previous <= 0)
            return current > 0 ? (newLabel, 1) : ("—", 0);

        var pct = (current - previous) / previous * 100;
        var rounded = (int)Math.Round(pct);
        if (rounded == 0) return ("0%", 0);
        if (rounded > 0) return ($"+{Math.Min(999, rounded)}%", 1);
        return ($"{Math.Max(-100, rounded)}%", -1);
    }

    private static Dictionary<int, (int CategoryId, string Name, string? Icon, string Color, double Total)> AggregateCategoryTotals(
        EntityHoursModel? hours,
        IReadOnlyDictionary<int, ChartDataMapper.CategoryVisualInfo> visualMap,
        string uncategorizedName)
    {
        var result = new Dictionary<int, (int CategoryId, string Name, string? Icon, string Color, double Total)>();
        if (hours == null || hours.Rows.Count == 0) return result;

        foreach (var row in hours.Rows)
        {
            ChartDataMapper.CategoryVisualInfo found = default;
            var hasVisual = row.CategoryId > 0 && visualMap.TryGetValue(row.CategoryId, out found);
            var isUncategorized = !hasVisual || found.IsSystem;
            var bucketId = isUncategorized ? -1 : row.CategoryId;
            var sum = row.Values?.Sum() ?? 0;
            if (sum <= 0) continue;

            if (result.TryGetValue(bucketId, out var entry))
            {
                result[bucketId] = (entry.CategoryId, entry.Name, entry.Icon, entry.Color, entry.Total + sum);
            }
            else
            {
                var visual = isUncategorized
                    ? new ChartDataMapper.CategoryVisualInfo(
                        hasVisual ? found.Name : uncategorizedName,
                        hasVisual ? found.Icon : null,
                        null,
                        true)
                    : found;
                result[bucketId] = (
                    isUncategorized ? 0 : row.CategoryId,
                    visual.Name,
                    visual.Icon,
                    ChartColorHelper.Resolve(visual.Color, visual.IsSystem),
                    sum);
            }
        }
        return result;
    }

    internal static List<ChartCategoryBreakdownItem> BuildCategoryBreakdown(
        EntityHoursModel? current,
        EntityHoursModel? previous,
        IReadOnlyDictionary<int, ChartDataMapper.CategoryVisualInfo> visualMap,
        string uncategorizedName,
        string compareLabel,
        string newLabel)
    {
        var curMap = AggregateCategoryTotals(current, visualMap, uncategorizedName);
        if (curMap.Count == 0) return [];

        var prevMap = AggregateCategoryTotals(previous, visualMap, uncategorizedName);
        var ordered = curMap.Values.OrderByDescending(v => v.Total).ToList();
        var totalCurrent = ordered.Sum(v => v.Total);
        var maxScale = ordered.Max(v =>
        {
            var bucketKey = v.CategoryId > 0 ? v.CategoryId : -1;
            var prevVal = prevMap.TryGetValue(bucketKey, out var prevEntry) ? prevEntry.Total : 0;
            return Math.Max(v.Total, prevVal);
        });

        var result = new List<ChartCategoryBreakdownItem>(ordered.Count);
        foreach (var item in ordered)
        {
            var bucketKey = item.CategoryId > 0 ? item.CategoryId : -1;
            var prevVal = prevMap.TryGetValue(bucketKey, out var prevEntry) ? prevEntry.Total : 0;
            var curSec = (int)Math.Round(item.Total);
            var prevSec = (int)Math.Round(prevVal);
            var sharePct = totalCurrent > 0 ? item.Total / totalCurrent * 100 : 0;
            var shareText = $"{sharePct:0.#}%";
            var durText = Time.ToString(curSec);
            var (deltaText, direction) = FormatPercentDelta(item.Total, prevVal, newLabel);
            var tip = prevSec > 0
                ? $"{item.Name} · {durText} ({shareText}) · {compareLabel} {Time.ToString(prevSec)}"
                : $"{item.Name} · {durText} ({shareText})";

            result.Add(new ChartCategoryBreakdownItem
            {
                CategoryId = item.CategoryId,
                Name = item.Name,
                Icon = item.Icon,
                Color = item.Color,
                CompareColor = ChartColorHelper.WithAlpha(item.Color, 0x4D),
                CurrentSeconds = curSec,
                PreviousSeconds = prevSec,
                Ratio = maxScale > 0 ? Math.Clamp(item.Total / maxScale, 0, 1) : 0,
                CompareRatio = maxScale > 0 && prevVal > 0 ? Math.Clamp(prevVal / maxScale, 0, 1) : 0,
                DurationText = durText,
                ShareText = shareText,
                DeltaText = deltaText,
                DeltaDirection = direction,
                TooltipText = tip
            });
        }
        return result;
    }

    internal static Dictionary<string, int> BuildEntitySecondsLookup(EntityListModel? list)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        if (list == null) return map;
        foreach (var row in list.Rows)
        {
            if (string.IsNullOrEmpty(row.Key)) continue;
            map[row.Key] = map.TryGetValue(row.Key, out var existing) ? existing + row.Seconds : row.Seconds;
        }
        return map;
    }

    internal static List<ChartRankingRowItem> BuildRankingRows(
        EntityListModel? current,
        EntityListModel? previous,
        int filterId,
        int take,
        string newLabel,
        bool isDark = false)
    {
        if (current == null || current.Rows.Count == 0) return [];

        IEnumerable<EntityModel> filtered = filterId switch
        {
            1 => current.Rows.Where(r => r.Kind != "site"),
            2 => current.Rows.Where(r => r.Kind == "site"),
            _ => current.Rows
        };

        var orderedAll = filtered.Where(r => r.Seconds > 0).OrderByDescending(r => r.Seconds).ToList();
        if (orderedAll.Count == 0) return [];

        var totalSeconds = orderedAll.Sum(r => (double)r.Seconds);
        var top = orderedAll.Take(take).ToList();
        var maxSeconds = (double)top[0].Seconds;
        var prevLookup = BuildEntitySecondsLookup(previous);

        var result = new List<ChartRankingRowItem>(top.Count);
        foreach (var row in top)
        {
            var prevSec = prevLookup.TryGetValue(row.Key, out var found) ? found : 0;
            var (deltaText, direction) = FormatPercentDelta(row.Seconds, prevSec, newLabel);
            var sharePct = totalSeconds > 0 ? row.Seconds / totalSeconds * 100 : 0;
            var catColor = string.IsNullOrWhiteSpace(row.CategoryColor)
                ? null
                : ChartColorHelper.Resolve(row.CategoryColor, false);

            result.Add(new ChartRankingRowItem
            {
                Entity = row,
                Name = row.Name,
                Icon = row.Icon ?? string.Empty,
                FallbackText = row.Name,
                CategoryName = row.CategoryName,
                CategoryColor = catColor,
                CategoryBgColor = catColor != null ? ChartColorHelper.WithAlpha(catColor, 0x2E) : null,
                CategoryId = row.CategoryId,
                BarColor = EntityColorResolver.ResolveEntityColor(row.Key, row.Name, row.Icon, isDark),
                Seconds = row.Seconds,
                BarRatio = maxSeconds > 0 ? Math.Clamp(row.Seconds / maxSeconds, 0, 1) : 0,
                DurationText = Time.ToString(row.Seconds),
                ShareText = $"{Math.Round(sharePct):0}%",
                DeltaText = deltaText,
                DeltaDirection = direction
            });
        }
        return result;
    }

    internal static (List<ChartMoverItem> Rising, List<ChartMoverItem> Falling) BuildTopMovers(
        EntityListModel? current,
        EntityListModel? previous,
        int take = 3)
    {
        if (current == null && previous == null) return ([], []);

        var curEntities = new Dictionary<string, EntityModel>(StringComparer.Ordinal);
        if (current != null)
        {
            foreach (var row in current.Rows)
            {
                if (string.IsNullOrEmpty(row.Key)) continue;
                curEntities[row.Key] = row;
            }
        }

        var prevEntities = new Dictionary<string, EntityModel>(StringComparer.Ordinal);
        if (previous != null)
        {
            foreach (var row in previous.Rows)
            {
                if (string.IsNullOrEmpty(row.Key)) continue;
                prevEntities[row.Key] = row;
            }
        }

        var keys = new HashSet<string>(curEntities.Keys, StringComparer.Ordinal);
        keys.UnionWith(prevEntities.Keys);

        var diffs = new List<(EntityModel Entity, int CurSeconds, int Delta)>();
        foreach (var key in keys)
        {
            curEntities.TryGetValue(key, out var cur);
            prevEntities.TryGetValue(key, out var prev);
            var entity = cur ?? prev;
            if (entity == null || string.IsNullOrWhiteSpace(entity.Name)) continue;

            var curSec = cur?.Seconds ?? 0;
            var prevSec = prev?.Seconds ?? 0;
            var delta = curSec - prevSec;
            if (Math.Abs(delta) < 60) continue;
            diffs.Add((entity, curSec, delta));
        }

        var rising = diffs
            .Where(d => d.Delta > 0)
            .OrderByDescending(d => d.Delta)
            .Take(take)
            .Select(d => new ChartMoverItem
            {
                Entity = d.Entity,
                Name = d.Entity.Name,
                Icon = d.Entity.Icon ?? string.Empty,
                FallbackText = d.Entity.Name,
                DeltaSeconds = d.Delta,
                CurrentText = Time.ToString(d.CurSeconds),
                DeltaText = "+" + Time.ToString(d.Delta)
            })
            .ToList();

        var falling = diffs
            .Where(d => d.Delta < 0)
            .OrderBy(d => d.Delta)
            .Take(take)
            .Select(d => new ChartMoverItem
            {
                Entity = d.Entity,
                Name = d.Entity.Name,
                Icon = d.Entity.Icon ?? string.Empty,
                FallbackText = d.Entity.Name,
                DeltaSeconds = d.Delta,
                CurrentText = Time.ToString(d.CurSeconds),
                DeltaText = "-" + Time.ToString(Math.Abs(d.Delta))
            })
            .ToList();

        return (rising, falling);
    }

    internal static List<ChartRhythmBandItem> BuildRhythmBands(
        double[] bucketTotals,
        int periodType,
        DateTime periodStart)
    {
        if (periodType == 0)
        {
            var bands = new (string Label, int Start, int End)[]
            {
                (ResourceStrings.ChartBandDawn, 0, 5),
                (ResourceStrings.ChartBandMorning, 6, 11),
                (ResourceStrings.ChartBandAfternoon, 12, 17),
                (ResourceStrings.ChartBandEvening, 18, 23)
            };
            var sums = new double[4];
            for (var i = 0; i < 4; i++)
            {
                double s = 0;
                for (var h = bands[i].Start; h <= bands[i].End && h < bucketTotals.Length; h++)
                    s += bucketTotals[h];
                sums[i] = s;
            }
            var total = sums.Sum();
            var max = sums.Max();
            return bands.Select((b, i) => new ChartRhythmBandItem
            {
                Label = b.Label,
                ValueText = Time.ToString((int)Math.Round(sums[i])),
                SubText = total > 0 ? $"{Math.Round(sums[i] / total * 100):0}%" : "0%",
                Ratio = max > 0 ? Math.Clamp(sums[i] / max, 0, 1) : 0
            }).ToList();
        }

        if (periodType is 1 or 2)
        {
            double workSum = 0, weekendSum = 0;
            int workDays = 0, weekendDays = 0;
            for (var i = 0; i < bucketTotals.Length; i++)
            {
                var day = periodStart.AddDays(i).DayOfWeek;
                if (day is DayOfWeek.Saturday or DayOfWeek.Sunday)
                {
                    weekendSum += bucketTotals[i];
                    if (bucketTotals[i] > 0) weekendDays++;
                }
                else
                {
                    workSum += bucketTotals[i];
                    if (bucketTotals[i] > 0) workDays++;
                }
            }
            var total = workSum + weekendSum;
            var max = Math.Max(workSum, weekendSum);
            var workAvg = workDays > 0 ? workSum / workDays : 0;
            var weekendAvg = weekendDays > 0 ? weekendSum / weekendDays : 0;
            var workPct = total > 0 ? Math.Round(workSum / total * 100) : 0;
            var weekendPct = total > 0 ? 100 - workPct : 0;

            return
            [
                new ChartRhythmBandItem
                {
                    Label = ResourceStrings.ChartWorkdays,
                    ValueText = Time.ToString((int)Math.Round(workSum)),
                    SubText = $"{workPct:0}% · {Time.ToString((int)Math.Round(workAvg))}{ResourceStrings.ChartPerDayUnit}",
                    Ratio = max > 0 ? Math.Clamp(workSum / max, 0, 1) : 0
                },
                new ChartRhythmBandItem
                {
                    Label = ResourceStrings.ChartWeekend,
                    ValueText = Time.ToString((int)Math.Round(weekendSum)),
                    SubText = $"{weekendPct:0}% · {Time.ToString((int)Math.Round(weekendAvg))}{ResourceStrings.ChartPerDayUnit}",
                    Ratio = max > 0 ? Math.Clamp(weekendSum / max, 0, 1) : 0
                }
            ];
        }

        var quarters = new (string Label, int Start, int End)[]
        {
            ("Q1 (1–3)", 0, 2),
            ("Q2 (4–6)", 3, 5),
            ("Q3 (7–9)", 6, 8),
            ("Q4 (10–12)", 9, 11)
        };
        var qSums = new double[4];
        for (var i = 0; i < 4; i++)
        {
            double s = 0;
            for (var m = quarters[i].Start; m <= quarters[i].End && m < bucketTotals.Length; m++)
                s += bucketTotals[m];
            qSums[i] = s;
        }
        var qTotal = qSums.Sum();
        var qMax = qSums.Max();
        return quarters.Select((q, i) => new ChartRhythmBandItem
        {
            Label = q.Label,
            ValueText = Time.ToString((int)Math.Round(qSums[i])),
            SubText = qTotal > 0 ? $"{Math.Round(qSums[i] / qTotal * 100):0}%" : "0%",
            Ratio = qMax > 0 ? Math.Clamp(qSums[i] / qMax, 0, 1) : 0
        }).ToList();
    }

    internal static (string Caption, string Value, string Unit, string SubText, string PeakSummary, string AvgSummary)
        ComputePeakAndAverage(double[] bucketTotals, int periodType, DateTime periodStart, string[]? columnNames)
    {
        if (bucketTotals.Length == 0)
            return (ResourceStrings.ChartPeakPeriod, "0s", string.Empty, ResourceStrings.NoData, string.Empty, string.Empty);

        var total = bucketTotals.Sum();
        var peakIdx = 0;
        var peakVal = 0d;
        var activeCount = 0;
        for (var i = 0; i < bucketTotals.Length; i++)
        {
            if (bucketTotals[i] > 0) activeCount++;
            if (bucketTotals[i] > peakVal)
            {
                peakVal = bucketTotals[i];
                peakIdx = i;
            }
        }

        var peakLabel = periodType switch
        {
            0 => $"{peakIdx:00}:00",
            1 when columnNames != null && peakIdx < columnNames.Length => columnNames[peakIdx],
            2 => periodStart.AddDays(peakIdx).ToString("M/d", CultureInfo.InvariantCulture),
            3 when columnNames != null && peakIdx < columnNames.Length => columnNames[peakIdx],
            _ => (peakIdx + 1).ToString()
        };

        var peakSummary = peakVal > 0
            ? string.Format(ResourceStrings.ChartPeakSummary, peakLabel, Time.ToString((int)Math.Round(peakVal)))
            : string.Empty;

        var slotAvg = bucketTotals.Length > 0 ? total / bucketTotals.Length : 0;

        if (periodType == 0)
        {
            var activeAvg = activeCount > 0 ? total / activeCount : 0;
            return (
                ResourceStrings.ChartPeakPeriod,
                peakVal > 0 ? $"{peakIdx:00}:00" : "—",
                peakVal > 0 ? Time.ToString((int)Math.Round(peakVal)) : string.Empty,
                activeCount > 0
                    ? string.Format(ResourceStrings.ChartActiveHoursSummary, activeCount, Time.ToString((int)Math.Round(activeAvg)))
                    : ResourceStrings.NoData,
                peakSummary,
                slotAvg > 0 ? string.Format(ResourceStrings.ChartAvgSummary, Time.ToString((int)Math.Round(slotAvg))) : string.Empty);
        }

        var avg = activeCount > 0 ? total / activeCount : 0;
        var caption = periodType == 3 ? ResourceStrings.ChartMonthlyAverage : ResourceStrings.ChartDailyAverage;
        var unit = periodType == 3 ? ResourceStrings.ChartPerMonthUnit : ResourceStrings.ChartPerDayUnit;
        var activeSummary = string.Format(ResourceStrings.ChartActiveSummary, activeCount, bucketTotals.Length);
        var subText = activeCount > 0 && !string.IsNullOrEmpty(peakSummary)
            ? $"{activeSummary} · {peakSummary}"
            : ResourceStrings.NoData;
        var avgSummary = slotAvg > 0
            ? string.Format(ResourceStrings.ChartAvgSummary, Time.ToString((int)Math.Round(slotAvg)))
            : string.Empty;

        return (caption, Time.ToString((int)Math.Round(avg)), unit, subText, peakSummary, avgSummary);
    }

    public override void Dispose()
    {
        ChartColorHelper.ThemeChanged -= OnThemeChanged;
        EntityColorResolver.EntityColorChanged -= OnEntityColorChanged;
        _cachedEntityHours = null;
        _cachedPrevEntityHours = null;
        _cachedEntityList = null;
        _cachedPrevEntityList = null;
        _cachedBucketTotals = [];
        _cachedCompareTotals = [];
        Data = [];
        RadarData = [];
        PrevRadarData = [];
        TopData = [];
        CompareValues = [];
        CategoryBreakdown = [];
        RankingRows = [];
        RisingMovers = [];
        FallingMovers = [];
        RhythmBands = [];
        Heatmap = HeatmapData.Empty;
        base.Dispose();
    }
}
