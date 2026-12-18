using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using ShiJian.Client.Controls.Charts;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.Events;
using ShiJian.Client.Foundation;
using ShiJian.Client.Foundation.Rx;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Image;
using ShiJian.Client.Models;
using ShiJian.Client.Models.Navigation;
using ShiJian.Client.Servicers;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Helpers;
using ShiJian.Client.Shared.Librarys;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Web;
using ShiJian.Client.Shared.Servicers.Interfaces;

namespace ShiJian.Client.ViewModels;

public class WebSiteDetailPageViewModel : WebSiteDetailPageModel
{
    private readonly IAppConfig _appConfig;
    private readonly IClipboardService _clipboardService;
    private readonly IDialogService _dialogService;
    private readonly IProcessService _processService;
    private readonly IToastService _toastService;
    private readonly INavigationDataService _navigationData;
    private readonly IWebData _webData;
    private readonly IWebSiteData _webSiteData;
    private readonly ICategorys _categorys;
    private readonly IContextMenuServicer _contextMenuService;
    private readonly IAppEventService _appEventService;
    private readonly IEntityColorStore _entityColorStore;
    private IDisposable? _languageSubscription;
    private bool _isSyncingEntityColor;

    public WebSiteDetailPageViewModel(
        IWebData webData,
        IWebSiteData webSiteData,
        ICategorys categorys,
        INavigationDataService navigationData,
        IAppConfig appConfig,
        IDialogService dialogService,
        IClipboardService clipboardService,
        IProcessService processService,
        IToastService toastService,
        IContextMenuServicer contextMenuService,
        IAppEventService appEventService,
        IEntityColorStore entityColorStore)
    {
        _webData = webData;
        _webSiteData = webSiteData;
        _categorys = categorys;
        _navigationData = navigationData;
        _appConfig = appConfig;
        _dialogService = dialogService;
        _clipboardService = clipboardService;
        _processService = processService;
        _toastService = toastService;
        _contextMenuService = contextMenuService;
        _appEventService = appEventService;
        _entityColorStore = entityColorStore;

        PageCommand = AsyncRelayCommand.CreateFromTask<object>(OnPageCommandAsync).DisposeWith(Disposables);
        ResetEntityColorCommand = AsyncRelayCommand.CreateFromTask<object>(_ => ResetEntityColorAsync()).DisposeWith(Disposables);

        ChartColorHelper.ThemeChanged += OnThemeChanged;
        Initialize();
    }

    public ICommand PageCommand { get; private set; }
    public ICommand ResetEntityColorCommand { get; }

    private void Initialize()
    {
        TabbarData = [ResourceStrings.Daily, ResourceStrings.Weekly, ResourceStrings.Monthly, ResourceStrings.Yearly];
        PeriodOptions =
        [
            new SelectItemModel { Id = 0, Name = ResourceStrings.Daily },
            new SelectItemModel { Id = 1, Name = ResourceStrings.Weekly },
            new SelectItemModel { Id = 2, Name = ResourceStrings.Monthly },
            new SelectItemModel { Id = 3, Name = ResourceStrings.Yearly }
        ];

        _languageSubscription = _appConfig.WhenLanguageChanged(UpdateMenuTexts);

        WhenPropertyChanged(this, x => x.TabbarSelectedIndex, _ => LoadDataAsync());
        WhenPropertyChanged(this, x => x.ChartDate, _ => LoadDataAsync());
        WhenPropertyChanged(this, x => x.WeekDate, _ => LoadDataAsync());
        WhenPropertyChanged(this, x => x.MonthDate, _ => LoadDataAsync());
        WhenPropertyChanged(this, x => x.YearDate, _ => LoadDataAsync());
        WhenPropertyChanged(this, x => x.SelectedPeriod, p =>
        {
            if (p != null) TabbarSelectedIndex = p.Id;
            return Task.CompletedTask;
        });
        WhenPropertyChanged(this, x => x.Category, async category =>
        {
            if (category == null || WebSite == null) return;
            if (category.Id == WebSite.CategoryID) return;
            await UpdateCategoryAsync(category.Id);
        });
    }

    public override async Task OnNavigatedToAsync()
    {
        WebSiteModel? webSite = null;
        int periodType = 0;
        DateTime date = DateTime.Now;

        if (_navigationData.Data is WebSiteDetailNavigationContext context)
        {
            webSite = context.WebSite;
            periodType = context.PeriodType;
            date = context.Date;
        }
        else if (_navigationData.Data is WebSiteModel model)
        {
            webSite = model;
        }

        if (webSite == null)
        {
            _toastService.Error(ResourceStrings.InvalidParameter);
            return;
        }

        IsRestoringState = true;
        WebSite = webSite;
        ApplyLifetimeStats(null, webSite.Duration);
        await RefreshEntityColorAsync(prewarmIcon: true);

        _appEventService.WebSiteChanged
            .Where(e => e.WebSite.ID == WebSite?.ID)
            .Subscribe(e => OnWebSiteChanged(e.WebSite, e.ChangeType))
            .DisposeWith(Disposables);

        ChartDate = date;
        WeekDate = date;
        MonthDate = date;
        YearDate = date;
        TabbarSelectedIndex = periodType;
        SelectedPeriod = PeriodOptions[periodType];
        IsRestoringState = false;

        // 设置 ContextMenu 的数据
        await UpdateContextMenuDataAsync();

        var lifetimeTask = LoadLifetimeStatsAsync(webSite.ID, webSite.Duration);
        await ExecuteAsync(LoadDataCoreAsync);
        await lifetimeTask;
    }

    internal async Task LoadLifetimeStatsAsync(int siteId, int fallbackTotalSeconds)
    {
        var stats = await _webSiteData.GetWebSiteLifetimeStatsAsync(siteId);
        ApplyLifetimeStats(stats, fallbackTotalSeconds);
    }

    internal void ApplyLifetimeStats(EntityLifetimeStatsModel? stats, long fallbackTotalSeconds)
    {
        var display = LifetimeStatsFormatter.Format(stats, fallbackTotalSeconds);
        LifetimeTotalText = display.TotalText;
        LifetimeActiveDaysText = display.ActiveDaysText;
        LifetimeDailyAvgText = display.DailyAvgText;
        LifetimeLongestDayText = display.LongestDayText;
        LifetimeLongestDayDateText = display.LongestDayDateText;
        LifetimeFirstDateText = display.FirstDateText;
        LifetimeLastActiveText = display.LastActiveText;
    }

    /// <summary>
    /// 更新 ContextMenu 的数据上下文
    /// </summary>
    private async Task UpdateContextMenuDataAsync()
    {
        if (WebSite == null) return;

        var chartData = new ChartsDataModel
        {
            Name = WebSite.Title,
            Data = WebSite
        };
        WebSiteContextMenu = await _contextMenuService.CreateContextMenuAsync(ContextMenuType.WebSiteDetail, chartData);
    }

    private void UpdateMenuTexts()
    {
    }

    private void OnWebSiteChanged(WebSiteModel updatedSite, AppChangeType changeType)
    {
        WebSite = updatedSite;

        if (changeType.HasFlag(AppChangeType.WebSiteCategory))
        {
            _ = ReloadCategoryAndRefreshAsync(updatedSite.CategoryID);
        }
        else
        {
            _ = UpdateContextMenuDataAsync();
        }
    }

    private async Task ReloadCategoryAndRefreshAsync(int categoryId)
    {
        await LoadCategoriesAsync(CancellationToken.None);
        await UpdateContextMenuDataAsync();
        await LoadDataAsync();
    }

    private Task LoadDataAsync() => ExecuteAsync(LoadDataCoreAsync);

    public override Task RefreshAsync() => LoadDataAsync();

    private async Task LoadDataCoreAsync(CancellationToken cancellationToken)
    {
        if (WebSite == null) return;
        IsIgnore = IsUrlIgnore(WebSite.Domain);

        var startDate = DateTime.Now;
        var endDate = DateTime.Now;
        var colNames = Array.Empty<string>();
        NameIndexStart = 0;

        if (TabbarSelectedIndex == 0)
        {
            startDate = endDate = ChartDate;
        }
        else if (TabbarSelectedIndex == 1)
        {
            NameIndexStart = 0;
            var weekDateArr = GetWeekRange(WeekDate);

            startDate = weekDateArr.Start;
            endDate = weekDateArr.End;
            colNames =
            [
                ResourceStrings.Monday, ResourceStrings.Tuesday, ResourceStrings.Wednesday, ResourceStrings.Thursday,
                ResourceStrings.Friday, ResourceStrings.Saturday, ResourceStrings.Sunday
            ];
        }
        else if (TabbarSelectedIndex == 2)
        {
            var dateArr = Time.GetMonthDate(MonthDate);
            startDate = dateArr[0];
            endDate = dateArr[1];
            NameIndexStart = 1;
        }
        else if (TabbarSelectedIndex == 3)
        {
            NameIndexStart = 1;
            startDate = new DateTime(YearDate.Year, 1, 1);
            endDate = new DateTime(YearDate.Year, 12, DateTime.DaysInMonth(YearDate.Year, 12), 23, 59, 59);

            colNames = new string[12];
            for (var i = 0; i < 12; i++)
                colNames[i] = Application.Current?.Resources[$"{i + 1}Month"] as string ?? $"{i + 1}";
        }

        cancellationToken.ThrowIfCancellationRequested();

        var list = await _webData.GetBrowseDataStatisticsAsync(startDate, endDate, WebSite.ID, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        ChartData =
        [
            new ChartsDataModel
            {
                Name = !string.IsNullOrEmpty(WebSite.Alias) ? WebSite.Alias : WebSite.Title,
                Values = list.Select(m => m.Value).ToArray(),
                ColumnNames = colNames,
                Color = EntityAccentColor
            }
        ];

        WebPageData = (await _webData.GetBrowseLogListAsync(startDate, endDate, WebSite.ID))
            .OrderByDescending(m => m.ID)
            .ToList();
        cancellationToken.ThrowIfCancellationRequested();

        await LoadCategoriesAsync(cancellationToken);
    }

    private async Task LoadCategoriesAsync(CancellationToken cancellationToken)
    {
        if (WebSite == null) return;
        var data = await _categorys.GetCategoriesAsync(cancellationToken);
        var list = new List<SelectItemModel>();
        foreach (var category in data)
        {
            list.Add(new SelectItemModel
            {
                Name = category.Name,
                Img = category.IconFile,
                IconColor = ChartColorHelper.Resolve(category.Color, category.IsSystem),
                Id = category.ID,
                Data = category
            });
        }

        cancellationToken.ThrowIfCancellationRequested();

        Categories = list;
        Category = Categories.FirstOrDefault(m => m.Id == WebSite.CategoryID);
    }

    private async Task UpdateCategoryAsync(int categoryId)
    {
        if (WebSite == null) return;

        CategoryModel? category;
        var categories = await _categorys.GetCategoriesAsync();
        if (categoryId > 0)
        {
            category = categories.FirstOrDefault(c => c.ID == categoryId);
        }
        else
        {
            category = categories.FirstOrDefault(c => c.IsSystem);
            categoryId = category?.ID ?? 0;
        }

        await _webData.UpdateWebSitesCategoryAsync(new[] { WebSite.ID }, categoryId);
        var webCategory = category == null
            ? null
            : new WebSiteCategoryModel
            {
                ID = category.ID,
                Name = category.Name ?? string.Empty,
                IconFile = category.IconFile,
                Color = category.Color,
                IsUrlMatch = category.IsUrlMatch,
                UrlPatterns = category.UrlPatterns,
                IsSystem = category.IsSystem
            };
        WebSite = WebSite with { CategoryID = categoryId, Category = webCategory };
        if (Category == null || categoryId != Category.Id)
            Category = Categories.FirstOrDefault(m => m.Id == categoryId);
        await UpdateContextMenuDataAsync();
        if (WebSite != null)
            _appEventService.PublishWebSiteChanged(WebSite, AppChangeType.WebSiteCategory);
    }

    private async Task OnPageCommandAsync(object obj)
    {
        if (WebPageSelectedItem?.Url == null) return;

        var url = WebPageSelectedItem.Url.Url;
        if (string.IsNullOrEmpty(url)) return;
        if (!url.Contains("://")) url = "http://" + url;

        switch (obj.ToString())
        {
            case "Open":
                _processService.OpenUrl(url);
                break;
            case "CopyURL":
                await _clipboardService.SetTextAsync(url);
                break;
            case "CopyTitle":
                if (WebPageSelectedItem.Url.Title != null)
                    await _clipboardService.SetTextAsync(WebPageSelectedItem.Url.Title);
                break;
        }
    }

    private bool IsUrlIgnore(string url)
    {
        var ignoreUrlList = _appConfig.GetConfig().Behavior.IgnoreUrlList;
        return ignoreUrlList.Any(item => IsUrlMatch(url, item));
    }

    private bool IsUrlRegexIgnore(string url)
    {
        var ignoreUrlList = _appConfig.GetConfig().Behavior.IgnoreUrlList;
        return ignoreUrlList.Any(item => IsRegexPattern(item) && IsRegexMatch(url, item));
    }

    private static bool IsUrlMatch(string url, string pattern)
    {
        if (IsRegexPattern(pattern))
            return IsRegexMatch(url, pattern);
        return url.Contains(pattern);
    }

    private static bool IsRegexMatch(string input, string pattern)
    {
        try
        {
            return Regex.IsMatch(input, pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsRegexPattern(string pattern)
    {
        if (string.IsNullOrEmpty(pattern))
            return false;
        return Regex.IsMatch(pattern, @"[\.\*\?\{\\\[\^\|]");
    }

    private static (DateTime Start, DateTime End) GetWeekRange(DateTime date)
    {
        var dayOfWeek = (int)date.DayOfWeek;
        dayOfWeek = dayOfWeek == 0 ? 7 : dayOfWeek;
        var start = date.Date.AddDays(-(dayOfWeek - 1));
        var end = start.AddDays(6).Date.AddHours(23).AddMinutes(59).AddSeconds(59);
        return (start, end);
    }

    private async Task RefreshEntityColorAsync(bool prewarmIcon)
    {
        if (WebSite == null) return;

        if (prewarmIcon && !string.IsNullOrWhiteSpace(WebSite.IconFile))
            await Imager.EnsureDominantColorsAsync([WebSite.IconFile]);

        var key = $"site:{WebSite.ID}";
        var displayName = !string.IsNullOrWhiteSpace(WebSite.Alias) ? WebSite.Alias : (WebSite.Title ?? WebSite.Domain);
        var resolved = EntityColorResolver.ResolveEntityColorDetailed(
            key,
            displayName,
            WebSite.IconFile,
            EntityColorResolver.IsDarkTheme());

        _isSyncingEntityColor = true;
        try
        {
            EntityAccentColor = resolved.Hex;
            SelectedEntityColor = resolved.RawHex;
            IsCustomEntityColor = resolved.Source == EntityColorSource.ManualOverride;
            EntityColorSourceText = resolved.Source switch
            {
                EntityColorSource.ManualOverride => ResourceStrings.EntityColorCustom,
                EntityColorSource.IconExtracted => ResourceStrings.EntityColorAutoIcon,
                _ => ResourceStrings.EntityColorAutoFallback
            };
        }
        finally
        {
            _isSyncingEntityColor = false;
        }

        ApplyAccentToChartData();
    }

    public async Task ApplyCustomEntityColorAsync(string? hex)
    {
        if (_isSyncingEntityColor || WebSite == null || string.IsNullOrWhiteSpace(hex)) return;
        if (IsCustomEntityColor && string.Equals(SelectedEntityColor, hex, StringComparison.OrdinalIgnoreCase)) return;

        await _entityColorStore.SetOverrideAsync($"site:{WebSite.ID}", hex);
        await RefreshEntityColorAsync(prewarmIcon: false);
    }

    private async Task ResetEntityColorAsync()
    {
        if (WebSite == null) return;
        await _entityColorStore.ClearOverrideAsync($"site:{WebSite.ID}");
        await RefreshEntityColorAsync(prewarmIcon: true);
    }

    private void ApplyAccentToChartData()
    {
        if (ChartData == null || ChartData.Count == 0) return;
        ChartData = ChartData
            .Select(m =>
            {
                m.Color = EntityAccentColor;
                return m;
            })
            .ToList();
    }

    private void OnThemeChanged()
    {
        _ = RefreshEntityColorAsync(prewarmIcon: false);
    }

    public override void Dispose()
    {
        ChartColorHelper.ThemeChanged -= OnThemeChanged;
        _languageSubscription?.Dispose();
        base.Dispose();
    }
}
