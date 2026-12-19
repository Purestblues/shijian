using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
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
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Models.Web;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.Views;

namespace ShiJian.Client.ViewModels;

public class AppsPageViewModel : AppsPageModel
{
    private readonly IAppData _appDataService;
    private readonly IWebSiteData _webSiteDataService;
    private readonly IWebData _webDataService;
    private readonly ICategorys _categoryService;
    private readonly IEntityData _entityData;
    private readonly IAppMergeService _appMergeService;
    private readonly IAppUpdateService _appUpdateService;
    private readonly INavigationService _navigationService;
    private readonly IStateService _stateService;
    private readonly IToastService _toastService;
    private readonly IAppEventService _appEventService;

    private List<AppsLibraryItem> _allItems = [];
    private List<AppsLibraryItem> _filteredList = [];
    private volatile Dictionary<string, List<AppsLibraryItem>> _itemsByIconKey = new(StringComparer.OrdinalIgnoreCase);
    private List<Shared.Models.CategoryModel> _categories = [];
    private volatile bool _disposed;

    /// <summary>筛选/搜索/排序切换后通知视图将虚拟化列表复位到顶部</summary>
    public event Action? FilterResetRequested;

    public AppsPageViewModel(
        IAppData appData,
        IWebSiteData webSiteData,
        IWebData webData,
        ICategorys categories,
        IEntityData entityData,
        IAppMergeService appMergeService,
        IAppUpdateService appUpdateService,
        INavigationService navigationService,
        IStateService stateService,
        IToastService toastService,
        IAppEventService appEventService)
    {
        _appDataService = appData;
        _webSiteDataService = webSiteData;
        _webDataService = webData;
        _categoryService = categories;
        _entityData = entityData;
        _appMergeService = appMergeService;
        _appUpdateService = appUpdateService;
        _navigationService = navigationService;
        _stateService = stateService;
        _toastService = toastService;
        _appEventService = appEventService;

        RefreshCommand = AsyncRelayCommand.CreateFromTask<object>(_ => LoadDataAsync(default)).DisposeWith(Disposables);
        OpenDetailCommand = AsyncRelayCommand.CreateFromTask<object?>(OnOpenDetailAsync).DisposeWith(Disposables);

        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.SearchInput)
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(180))
            .ObserveOn(AvaloniaContextScheduler.Instance)
            .Subscribe(_ => ApplyFilterAndSort(resetScroll: true))
            .DisposeWith(Disposables);
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.TypeMode)
            .Skip(1)
            .Subscribe(_ => ApplyFilterAndSort(resetScroll: true))
            .DisposeWith(Disposables);
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.FilterMode)
            .Skip(1)
            .Subscribe(_ => ApplyFilterAndSort(resetScroll: true))
            .DisposeWith(Disposables);
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.SortMode)
            .Skip(1)
            .Subscribe(_ => ApplyFilterAndSort(resetScroll: true))
            .DisposeWith(Disposables);
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.Columns)
            .Skip(1)
            .Subscribe(_ => RebuildRows())
            .DisposeWith(Disposables);

        ChartColorHelper.ThemeChanged += OnThemeChanged;
        EntityColorResolver.EntityColorChanged += OnEntityColorChanged;
        Imager.IconColorExtracted += OnIconColorExtracted;

        RefreshOnChange(
            _appEventService.AppChanged,
            _appEventService.WebSiteChanged,
            () => LoadDataAsync(default));
    }

    public ICommand RefreshCommand { get; }
    public ICommand OpenDetailCommand { get; }

    public IReadOnlyList<Shared.Models.CategoryModel> Categories => _categories;

    public override Task OnNavigatedToAsync()
    {
        var restored = TryRestoreState(_navigationService, _stateService);
        return RestoreCachedDataOrLoadAsync(
            restored && _allItems.Count > 0,
            _stateService,
            _appEventService,
            () => LoadDataAsync(default));
    }

    public override void OnNavigatedFrom()
    {
        SaveState(_stateService);
        SaveCachedDataVersion(_stateService, _appEventService);
        base.OnNavigatedFrom();
    }

    public override Task RefreshAsync() => LoadDataAsync(default);

    /// <summary>
    /// 近 3 日加权分：今日 * 0.6 + 昨日 * 0.25 + 前天 * 0.15
    /// </summary>
    public static double ComputeWeighted3DayScore(double todaySeconds, double yesterdaySeconds, double twoDaysAgoSeconds) =>
        Math.Max(0, todaySeconds) * 0.6
        + Math.Max(0, yesterdaySeconds) * 0.25
        + Math.Max(0, twoDaysAgoSeconds) * 0.15;

    public static List<AppsLibraryItem> FilterAndSortItems(
        IEnumerable<AppsLibraryItem> source,
        string? keyword,
        int typeModeId,
        int filterModeId,
        int sortModeId)
    {
        var filtered = source.Where(item =>
        {
            if (typeModeId == 1 && item.IsSite) return false;
            if (typeModeId == 2 && !item.IsSite) return false;
            if (filterModeId == 1 && !item.IsUncategorized) return false;
            return CategoryEntityViewHelper.MatchesSearchWithAlias(
                keyword, item.Name, item.Subtitle, item.CategoryName, item.MemberTooltip);
        });

        return sortModeId switch
        {
            1 => filtered
                .OrderByDescending(i => i.TotalSeconds)
                .ThenByDescending(i => i.Weighted3DayScore)
                .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList(),
            2 => filtered
                .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenByDescending(i => i.TotalSeconds)
                .ToList(),
            _ => filtered
                .OrderByDescending(i => i.Weighted3DayScore)
                .ThenByDescending(i => i.TotalSeconds)
                .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList()
        };
    }

    private Task LoadDataAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(LoadDataCoreAsync);

    private async Task LoadDataCoreAsync(CancellationToken cancellationToken)
    {
        var today = DateTime.Today;
        var start7 = today.AddDays(-6);

        var appsTask = _appDataService.GetAllAppsAsync(cancellationToken);
        var sitesTask = _webSiteDataService.GetAllWebSitesAsync(cancellationToken);
        var categoriesTask = _categoryService.GetCategoriesAsync(cancellationToken);
        var groupsTask = _appMergeService.GetGroupsAsync(false, cancellationToken);
        var hours7Task = _entityData.GetEntityHoursAsync(start7, today, "day", false, cancellationToken);

        await Task.WhenAll(appsTask, sitesTask, categoriesTask, groupsTask, hours7Task);
        cancellationToken.ThrowIfCancellationRequested();

        var apps = appsTask.Result;
        var sites = sitesTask.Result;
        var categories = categoriesTask.Result;
        var groups = groupsTask.Result;
        var hours7 = hours7Task.Result;

        _categories = categories;
        var isDark = EntityColorResolver.IsDarkTheme();
        var items = BuildLibraryItems(
            apps,
            sites,
            categories,
            groups,
            hours7,
            today,
            ResourceStrings.SystemCategoryUncategorized,
            isDark);

        _allItems = items;
        _itemsByIconKey = BuildIconIndex(items);

        var totalRecorded = items.Sum(i => i.TotalSeconds);
        AllRecordedTotalText = totalRecorded > 0 ? Time.ToString((int)Math.Round(totalRecorded)) : "0s";

        var appCount = items.Count(i => !i.IsSite);
        var siteCount = items.Count(i => i.IsSite);
        TrackedSummaryText = string.Format(ResourceStrings.AppsTrackedFormat, appCount, siteCount);

        var topItem = items.OrderByDescending(i => i.TotalSeconds).FirstOrDefault(i => i.TotalSeconds > 0);
        HasTopLifetime = topItem != null;
        TopLifetimeText = topItem != null
            ? string.Format(ResourceStrings.AppsTopLifetimeFormat, topItem.Name, topItem.TotalText)
            : string.Empty;

        ApplyFilterAndSort(resetScroll: false);
    }

    /// <summary>将过滤排序后的卡片列表按列数打包为按行虚拟化模型</summary>
    public static List<AppsLibraryRow> PackIntoRows(IReadOnlyList<AppsLibraryItem> items, int columns)
    {
        if (items == null || items.Count == 0) return [];

        var cols = columns >= 2 ? 2 : 1;
        var rows = new List<AppsLibraryRow>(cols == 2 ? (items.Count + 1) / 2 : items.Count);
        for (var i = 0; i < items.Count; i += cols)
        {
            rows.Add(new AppsLibraryRow
            {
                Left = items[i],
                Right = cols == 2 && i + 1 < items.Count ? items[i + 1] : null,
                IsTwoColumn = cols == 2
            });
        }
        return rows;
    }

    private static Dictionary<string, List<AppsLibraryItem>> BuildIconIndex(IReadOnlyList<AppsLibraryItem> items)
    {
        var index = new Dictionary<string, List<AppsLibraryItem>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Icon)) continue;
            var key = Imager.NormalizeFailureKey(item.Icon);
            if (!index.TryGetValue(key, out var list))
            {
                list = [];
                index[key] = list;
            }
            list.Add(item);
        }
        return index;
    }

    internal static List<AppsLibraryItem> BuildLibraryItems(
        IReadOnlyCollection<AppModel> apps,
        IReadOnlyCollection<WebSiteModel> sites,
        IReadOnlyList<Shared.Models.CategoryModel> categories,
        IReadOnlyList<AppMergeGroup> groups,
        EntityHoursModel? hours7,
        DateTime today,
        string fallbackUncategorizedName,
        bool isDark)
    {
        var categoryMap = categories.GroupBy(c => c.ID).ToDictionary(g => g.Key, g => g.First());

        var labels7 = new string[7];
        for (var i = 0; i < 7; i++)
        {
            labels7[i] = today.AddDays(-(6 - i)).ToString("M/d");
        }

        // 将 /api/entity/hours?buckets=day (7天) 映射为每个 appId / siteId 的 7 天秒数数组
        var appSeriesById = new Dictionary<int, double[]>();
        var siteSeriesById = new Dictionary<int, double[]>();
        if (hours7?.Rows != null)
        {
            foreach (var row in hours7.Rows)
            {
                if (row.EntityId <= 0 || row.Values == null || row.Values.Length == 0) continue;
                var isSite = row.Kind == "site" || row.Key.StartsWith("site:", StringComparison.Ordinal);
                var targetMap = isSite ? siteSeriesById : appSeriesById;
                if (!targetMap.TryGetValue(row.EntityId, out var arr))
                {
                    arr = new double[7];
                    targetMap[row.EntityId] = arr;
                }
                var copyLen = Math.Min(7, row.Values.Length);
                var offset = Math.Max(0, 7 - row.Values.Length);
                for (var i = 0; i < copyLen; i++)
                {
                    arr[offset + i] += Math.Max(0, row.Values[i]);
                }
            }
        }

        var appGroupMap = new Dictionary<int, AppMergeGroup>();
        var siteGroupMap = new Dictionary<int, AppMergeGroup>();
        foreach (var group in groups)
        {
            if (group.PrimaryAppId > 0) appGroupMap[group.PrimaryAppId] = group;
            else if (group.PrimarySiteId > 0) siteGroupMap[group.PrimarySiteId] = group;
        }

        var appRows = CategoryEntityViewHelper.BuildAppRows(apps, categories, groups, null, fallbackUncategorizedName);
        var siteRows = CategoryEntityViewHelper.BuildSiteRows(sites, categories, groups, null, fallbackUncategorizedName);

        var items = new List<AppsLibraryItem>(appRows.Count + siteRows.Count);
        foreach (var row in appRows.Concat(siteRows))
        {
            var days7 = new double[7];
            if (!row.IsSite)
            {
                if (appGroupMap.TryGetValue(row.PrimaryId, out var grp) && grp.MemberAppIds.Count > 0)
                {
                    foreach (var id in grp.MemberAppIds)
                        AddSeries(days7, appSeriesById.GetValueOrDefault(id));
                }
                else
                {
                    AddSeries(days7, appSeriesById.GetValueOrDefault(row.PrimaryId));
                }
            }
            else
            {
                if (siteGroupMap.TryGetValue(row.PrimaryId, out var grp) && grp.MemberSiteIds.Count > 0)
                {
                    foreach (var id in grp.MemberSiteIds)
                        AddSeries(days7, siteSeriesById.GetValueOrDefault(id));
                }
                else
                {
                    AddSeries(days7, siteSeriesById.GetValueOrDefault(row.PrimaryId));
                }
            }

            var key = $"{(row.IsSite ? "site" : "app")}:{row.PrimaryId}";
            var catIcon = row.CategoryId > 0 && categoryMap.TryGetValue(row.CategoryId, out var catModel)
                ? catModel.IconFile
                : null;
            var past7Total = days7.Sum();
            var todaySec = days7[6];
            var weighted3 = ComputeWeighted3DayScore(days7[6], days7[5], days7[4]);

            items.Add(new AppsLibraryItem
            {
                IsSite = row.IsSite,
                PrimaryId = row.PrimaryId,
                Key = key,
                Name = row.Name,
                Subtitle = row.Subtitle,
                Icon = row.Icon,
                MemberCount = row.MemberCount,
                MemberTooltip = row.MemberTooltip,
                TotalSeconds = row.TotalSeconds,
                TodaySeconds = todaySec,
                Past7DaysSeconds = days7,
                Past7DaysLabels = labels7,
                Past7DaysTotalSeconds = past7Total,
                Weighted3DayScore = weighted3,
                CategoryId = row.CategoryId,
                CategoryName = row.CategoryName,
                CategoryColor = row.CategoryColor,
                CategoryIcon = catIcon,
                IsUncategorized = row.IsUncategorized,
                SeriesColorHex = EntityColorResolver.ResolveEntityColor(
                    key, row.Name, row.Icon, isDark)
            });
        }

        return items;
    }

    private static void AddSeries(double[] target, double[]? source)
    {
        if (source == null) return;
        for (var i = 0; i < 7 && i < source.Length; i++)
        {
            target[i] += source[i];
        }
    }

    private void ApplyFilterAndSort(bool resetScroll = false)
    {
        _filteredList = FilterAndSortItems(
            _allItems,
            SearchInput,
            TypeMode?.Id ?? 0,
            FilterMode?.Id ?? 0,
            SortMode?.Id ?? 0);
        FilteredItems = new ObservableCollection<AppsLibraryItem>(_filteredList);
        RebuildRows();
        if (resetScroll)
            FilterResetRequested?.Invoke();
    }

    private void RebuildRows()
    {
        FilteredRows = new ObservableCollection<AppsLibraryRow>(PackIntoRows(_filteredList, Columns));
    }

    private void OnIconColorExtracted(string normalizedIconKey, string _)
    {
        if (_disposed || string.IsNullOrWhiteSpace(normalizedIconKey)) return;
        var index = _itemsByIconKey;
        if (!index.TryGetValue(normalizedIconKey, out var affected) || affected.Count == 0)
            return;

        // 拷贝小列表引用，避免 UI 线程执行前集合发生变化
        var targets = affected.ToArray();
        void UpdateColors()
        {
            if (_disposed) return;
            var isDark = EntityColorResolver.IsDarkTheme();
            foreach (var item in targets)
            {
                item.SeriesColorHex = EntityColorResolver.ResolveEntityColor(
                    item.Key, item.Name, item.Icon, isDark);
            }
        }

        if (Dispatcher.UIThread.CheckAccess())
            UpdateColors();
        else
            Dispatcher.UIThread.Post(UpdateColors, DispatcherPriority.Background);
    }

    private void OnThemeChanged()
    {
        var isDark = EntityColorResolver.IsDarkTheme();
        foreach (var item in _allItems)
        {
            item.SeriesColorHex = EntityColorResolver.ResolveEntityColor(
                item.Key, item.Name, item.Icon, isDark);
        }
    }

    private void OnEntityColorChanged(string key, string? _)
    {
        var isDark = EntityColorResolver.IsDarkTheme();
        foreach (var item in _allItems)
        {
            if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                item.SeriesColorHex = EntityColorResolver.ResolveEntityColor(
                    item.Key, item.Name, item.Icon, isDark);
            }
        }
    }

    public async Task AssignCategoryAsync(AppsLibraryItem item, Shared.Models.CategoryModel category)
    {
        if (item == null || category == null || item.CategoryId == category.ID) return;

        try
        {
            if (item.IsSite)
                await _webDataService.UpdateWebSitesCategoryAsync([item.PrimaryId], category.ID);
            else
                await _appUpdateService.UpdateCategoryAsync(item.PrimaryId, category.ID);

            var color = string.IsNullOrWhiteSpace(category.Color) ? "#8A8A8A" : category.Color!;
            item.CategoryId = category.ID;
            item.CategoryName = category.Name ?? ResourceStrings.SystemCategoryUncategorized;
            item.CategoryColor = color;
            item.CategoryIcon = category.IconFile;
            item.IsUncategorized = category.IsSystem;

            if (FilterMode?.Id == 1 || !string.IsNullOrWhiteSpace(SearchInput))
                ApplyFilterAndSort(resetScroll: false);
            _toastService.Success(ResourceStrings.EntityTagChanged);
        }
        catch (Exception ex)
        {
            Logger.Error($"应用页设置分类失败：{ex.Message}", ex);
            _toastService.Error(ResourceStrings.OperationFailedRetry);
        }
    }

    private async Task OnOpenDetailAsync(object? obj)
    {
        if (obj is not AppsLibraryItem item) return;

        try
        {
            if (item.IsSite)
            {
                var site = await _webSiteDataService.GetWebSiteAsync(item.PrimaryId);
                if (site != null)
                    _navigationService.NavigateTo(nameof(WebSiteDetailPage),
                        WebSiteDetailNavigationContext.Create(site, 0, DateTime.Today));
                return;
            }

            var app = await _appDataService.GetAppAsync(item.PrimaryId);
            if (app != null)
                _navigationService.NavigateTo(nameof(DetailPage),
                    DetailNavigationContext.Create(app, 0, DateTime.Today));
        }
        catch (Exception ex)
        {
            Logger.Error($"打开详情页失败：{ex.Message}", ex);
        }
    }

    public override void Dispose()
    {
        _disposed = true;
        ChartColorHelper.ThemeChanged -= OnThemeChanged;
        EntityColorResolver.EntityColorChanged -= OnEntityColorChanged;
        Imager.IconColorExtracted -= OnIconColorExtracted;
        _itemsByIconKey = new(StringComparer.OrdinalIgnoreCase);
        _allItems = [];
        _filteredList = [];
        FilteredItems.Clear();
        FilteredRows.Clear();
        base.Dispose();
    }
}
