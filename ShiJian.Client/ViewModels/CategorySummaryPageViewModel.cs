using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Threading;
using ShiJian.Client.Controls.Charts;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.Foundation;
using ShiJian.Client.Foundation.Rx;
using ShiJian.Client.Librarys;
using ShiJian.Client.Logging;
using ShiJian.Client.Models;
using ShiJian.Client.Models.Navigation;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Librarys;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Category;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.Views;
using CategoryCardItem = ShiJian.Client.Models.Category.CategoryModel;

namespace ShiJian.Client.ViewModels;

public class CategorySummaryPageViewModel : ModelBase
{
    private const string DefaultAccentColor = "#527CE6";

    private readonly ICategorySummaryData _summaryData;
    private readonly ICategorys _categorys;
    private readonly IWebData _webData;
    private readonly IAppData _appData;
    private readonly INavigationDataService _navigationData;
    private readonly IEntityData _entityData;
    private readonly INavigationService _navigationService;
    private readonly IToastService _toastService;

    private CancellationTokenSource? _lifetimeCts;
    private CancellationTokenSource? _chartCts;
    private CancellationTokenSource? _monthlyCts;
    private CancellationTokenSource? _membersCts;
    private CancellationTokenSource? _countsCts;

    private bool _isSyncingCategoryColor;
    private bool _isSyncingCategoryOption;
    private int _appCount;
    private int _siteCount;

    private CategorySummaryKind _kind = CategorySummaryKind.Unified;
    private int _categoryId;
    private CategoryModel? _currentCategory;
    private string _categoryName = string.Empty;
    private string? _categoryIcon;
    private string _categoryAccentColor = DefaultAccentColor;
    private string _selectedCategoryColor = DefaultAccentColor;
    private string _categoryColorHexText = string.Empty;
    private string _memberCountSummary = string.Empty;
    private string _ruleSummaryText = string.Empty;

    private List<SelectItemModel> _categoryOptions = [];
    private SelectItemModel? _selectedCategoryOption;

    private SelectItemModel _selectedKind;
    private SelectItemModel _selectedPeriod;
    private int _tabbarSelectedIndex;
    private DateTime _chartDate = DateTime.Today;
    private DateTime _weekDate = DateTime.Today;
    private DateTime _monthDate = DateTime.Today;
    private DateTime _yearDate = DateTime.Today;
    private DateTime _monthlyOverviewDate = DateTime.Today;
    private int _nameIndexStart;
    private double _dataMaximum = 3600;
    private string _rangeLabel = string.Empty;

    // 生涯总览 4 卡
    private string _lifetimeTotalText = "—";
    private string _lifetimeActiveDaysText = "—";
    private string _lifetimeDailyAvgText = "—";
    private string _lifetimeLongestDayText = "—";
    private string _lifetimeLongestDayDateText = "—";
    private string _lifetimeFirstDateText = "—";
    private string _lifetimeLastActiveText = "—";

    // 时长统计折线图 + 节点选择
    private List<ChartsDataModel> _chartData = [];
    private int _columnSelectedIndex = -1;
    private bool _isCanColumnSelect = true;
    private DateTime _rangeStart = DateTime.Today;
    private DateTime _rangeEnd = DateTime.Today;

    // 月度总览
    private List<ChartsDataModel>? _monthlyHeatmapData;
    private string _monthlyTotalText = "—";
    private string _monthlyLongDayText = string.Empty;
    private string _monthlyRatioText = "—";

    // 成员列表
    private List<ChartsDataModel> _selectedMembers = [];
    private string? _selectedColumnLabel;
    private string _membersCountText = string.Empty;
    private bool _isMembersLoading;

    public CategorySummaryPageViewModel(
        ICategorySummaryData summaryData,
        ICategorys categorys,
        IWebData webData,
        IAppData appData,
        INavigationDataService navigationData,
        IEntityData entityData,
        INavigationService navigationService,
        IToastService toastService)
    {
        _summaryData = summaryData;
        _categorys = categorys;
        _webData = webData;
        _appData = appData;
        _navigationData = navigationData;
        _entityData = entityData;
        _navigationService = navigationService;
        _toastService = toastService;

        BackCommand = AsyncRelayCommand.Create<object?>(_ => OnBack()).DisposeWith(Disposables);
        ManageMembersCommand = AsyncRelayCommand.Create<object?>(_ => OnManageMembers()).DisposeWith(Disposables);
        ClearColumnSelectionCommand = AsyncRelayCommand.Create<object?>(_ => ClearColumnSelection()).DisposeWith(Disposables);

        KindOptions = BuildKindOptions();
        _selectedKind = KindOptions.FirstOrDefault(o => o.Id == (int)Kind) ?? KindOptions[0];

        PeriodOptions = BuildPeriodOptions();
        _selectedPeriod = PeriodOptions[0];

        WhenPropertyChanged(this, x => x.SelectedKind, _ => OnKindChangedAsync());
        WhenPropertyChanged(this, x => x.SelectedCategoryOption, opt => OnCategoryOptionChangedAsync(opt));
        WhenPropertyChanged(this, x => x.SelectedPeriod, p =>
        {
            if (p != null) TabbarSelectedIndex = p.Id;
            return Task.CompletedTask;
        });
        WhenPropertyChanged(this, x => x.TabbarSelectedIndex, _ => LoadChartAndMembersAsync());
        WhenPropertyChanged(this, x => x.ChartDate, _ => _tabbarSelectedIndex == 0 ? LoadChartAndMembersAsync() : Task.CompletedTask);
        WhenPropertyChanged(this, x => x.WeekDate, _ => _tabbarSelectedIndex == 1 ? LoadChartAndMembersAsync() : Task.CompletedTask);
        WhenPropertyChanged(this, x => x.MonthDate, _ => _tabbarSelectedIndex == 2 ? LoadChartAndMembersAsync() : Task.CompletedTask);
        WhenPropertyChanged(this, x => x.YearDate, _ => _tabbarSelectedIndex == 3 ? LoadChartAndMembersAsync() : Task.CompletedTask);
        WhenPropertyChanged(this, x => x.MonthlyOverviewDate, _ => LoadMonthlyOverviewAsync());

        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.ColumnSelectedIndex)
            .Skip(1)
            .ObserveOn(AvaloniaContextScheduler.Instance)
            .Subscribe(idx =>
            {
                OnPropertyChanged(nameof(HasColumnSelection));
                if (!IsRestoringState)
                    _ = LoadMembersAsync();
            })
            .DisposeWith(Disposables);

        ChartColorHelper.ThemeChanged += OnThemeChanged;
    }

    public ICommand BackCommand { get; }
    public ICommand ManageMembersCommand { get; }
    public ICommand ClearColumnSelectionCommand { get; }

    public List<SelectItemModel> KindOptions { get; }
    public List<SelectItemModel> PeriodOptions { get; }

    public SelectItemModel SelectedKind
    {
        get => _selectedKind;
        set
        {
            if (_selectedKind == value || value == null) return;
            _selectedKind = value;
            OnPropertyChanged();
        }
    }

    public CategorySummaryKind Kind
    {
        get => _kind;
        set
        {
            if (_kind == value) return;
            _kind = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsAppKind));
            OnPropertyChanged(nameof(IsWebKind));
            OnPropertyChanged(nameof(MembersMenuType));
            if (_selectedKind.Id != (int)value)
            {
                _selectedKind = KindOptions.FirstOrDefault(o => o.Id == (int)value) ?? KindOptions[0];
                OnPropertyChanged(nameof(SelectedKind));
            }
        }
    }

    public bool IsAppKind => Kind == CategorySummaryKind.App;
    public bool IsWebKind => Kind == CategorySummaryKind.Web;

    public ContextMenuType MembersMenuType =>
        Kind == CategorySummaryKind.App ? ContextMenuType.App : ContextMenuType.WebSite;

    public int CategoryId
    {
        get => _categoryId;
        set
        {
            if (_categoryId == value) return;
            _categoryId = value;
            OnPropertyChanged();
        }
    }

    public CategoryModel? CurrentCategory
    {
        get => _currentCategory;
        private set
        {
            _currentCategory = value;
            OnPropertyChanged();
        }
    }

    public string CategoryName
    {
        get => _categoryName;
        set { _categoryName = value; OnPropertyChanged(); }
    }

    public string? CategoryIcon
    {
        get => _categoryIcon;
        set { _categoryIcon = value; OnPropertyChanged(); }
    }

    public string CategoryAccentColor
    {
        get => _categoryAccentColor;
        set { _categoryAccentColor = value; OnPropertyChanged(); }
    }

    public string SelectedCategoryColor
    {
        get => _selectedCategoryColor;
        set { _selectedCategoryColor = value; OnPropertyChanged(); }
    }

    public string CategoryColorHexText
    {
        get => _categoryColorHexText;
        set { _categoryColorHexText = value; OnPropertyChanged(); }
    }

    public string MemberCountSummary
    {
        get => _memberCountSummary;
        set { _memberCountSummary = value; OnPropertyChanged(); }
    }

    public string RuleSummaryText
    {
        get => _ruleSummaryText;
        set
        {
            _ruleSummaryText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasRuleSummary));
        }
    }

    public bool HasRuleSummary => !string.IsNullOrWhiteSpace(_ruleSummaryText);

    public List<SelectItemModel> CategoryOptions
    {
        get => _categoryOptions;
        set { _categoryOptions = value; OnPropertyChanged(); }
    }

    public SelectItemModel? SelectedCategoryOption
    {
        get => _selectedCategoryOption;
        set
        {
            if (_selectedCategoryOption == value) return;
            _selectedCategoryOption = value;
            OnPropertyChanged();
        }
    }

    // 生涯总览 4 卡属性
    public string LifetimeTotalText { get => _lifetimeTotalText; set { _lifetimeTotalText = value; OnPropertyChanged(); } }
    public string LifetimeActiveDaysText { get => _lifetimeActiveDaysText; set { _lifetimeActiveDaysText = value; OnPropertyChanged(); } }
    public string LifetimeDailyAvgText { get => _lifetimeDailyAvgText; set { _lifetimeDailyAvgText = value; OnPropertyChanged(); } }
    public string LifetimeLongestDayText { get => _lifetimeLongestDayText; set { _lifetimeLongestDayText = value; OnPropertyChanged(); } }
    public string LifetimeLongestDayDateText { get => _lifetimeLongestDayDateText; set { _lifetimeLongestDayDateText = value; OnPropertyChanged(); } }
    public string LifetimeFirstDateText { get => _lifetimeFirstDateText; set { _lifetimeFirstDateText = value; OnPropertyChanged(); } }
    public string LifetimeLastActiveText { get => _lifetimeLastActiveText; set { _lifetimeLastActiveText = value; OnPropertyChanged(); } }

    // 时长统计属性
    public SelectItemModel SelectedPeriod
    {
        get => _selectedPeriod;
        set
        {
            if (_selectedPeriod == value || value == null) return;
            _selectedPeriod = value;
            OnPropertyChanged();
        }
    }

    public int TabbarSelectedIndex
    {
        get => _tabbarSelectedIndex;
        set
        {
            if (_tabbarSelectedIndex == value) return;
            _tabbarSelectedIndex = value;
            OnPropertyChanged();
        }
    }

    public DateTime ChartDate
    {
        get => _chartDate;
        set { if (_chartDate == value) return; _chartDate = value; OnPropertyChanged(); }
    }

    public DateTime WeekDate
    {
        get => _weekDate;
        set { if (_weekDate == value) return; _weekDate = value; OnPropertyChanged(); }
    }

    public DateTime MonthDate
    {
        get => _monthDate;
        set { if (_monthDate == value) return; _monthDate = value; OnPropertyChanged(); }
    }

    public DateTime YearDate
    {
        get => _yearDate;
        set { if (_yearDate == value) return; _yearDate = value; OnPropertyChanged(); }
    }

    public int NameIndexStart
    {
        get => _nameIndexStart;
        set { if (_nameIndexStart == value) return; _nameIndexStart = value; OnPropertyChanged(); }
    }

    public double DataMaximum
    {
        get => _dataMaximum;
        set { if (Math.Abs(_dataMaximum - value) < 0.001) return; _dataMaximum = value; OnPropertyChanged(); }
    }

    public string RangeLabel
    {
        get => _rangeLabel;
        set { _rangeLabel = value; OnPropertyChanged(); }
    }

    public List<ChartsDataModel> ChartData
    {
        get => _chartData;
        set { _chartData = value; OnPropertyChanged(); }
    }

    public int ColumnSelectedIndex
    {
        get => _columnSelectedIndex;
        set
        {
            if (_columnSelectedIndex == value) return;
            _columnSelectedIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasColumnSelection));
        }
    }

    public bool HasColumnSelection => _columnSelectedIndex >= 0;

    public bool IsCanColumnSelect
    {
        get => _isCanColumnSelect;
        set { _isCanColumnSelect = value; OnPropertyChanged(); }
    }

    // 月度总览属性
    public DateTime MonthlyOverviewDate
    {
        get => _monthlyOverviewDate;
        set { if (_monthlyOverviewDate == value) return; _monthlyOverviewDate = value; OnPropertyChanged(); }
    }

    public List<ChartsDataModel>? MonthlyHeatmapData
    {
        get => _monthlyHeatmapData;
        set { _monthlyHeatmapData = value; OnPropertyChanged(); }
    }

    public string MonthlyTotalText
    {
        get => _monthlyTotalText;
        set { _monthlyTotalText = value; OnPropertyChanged(); }
    }

    public string MonthlyLongDayText
    {
        get => _monthlyLongDayText;
        set { _monthlyLongDayText = value; OnPropertyChanged(); }
    }

    public string MonthlyRatioText
    {
        get => _monthlyRatioText;
        set { _monthlyRatioText = value; OnPropertyChanged(); }
    }

    // 成员列表属性
    public List<ChartsDataModel> SelectedMembers
    {
        get => _selectedMembers;
        set { _selectedMembers = value; OnPropertyChanged(); }
    }

    public string? SelectedColumnLabel
    {
        get => _selectedColumnLabel;
        set { _selectedColumnLabel = value; OnPropertyChanged(); }
    }

    public string MembersCountText
    {
        get => _membersCountText;
        set { _membersCountText = value; OnPropertyChanged(); }
    }

    public bool IsMembersLoading
    {
        get => _isMembersLoading;
        set { _isMembersLoading = value; OnPropertyChanged(); }
    }

    public override async Task OnNavigatedToAsync()
    {
        if (_navigationData.Data is not CategorySummaryNavigationContext ctx) return;

        IsRestoringState = true;
        try
        {
            Kind = ctx.Kind;
            CategoryId = ctx.CategoryId;
            CategoryName = ctx.CategoryName ?? string.Empty;

            var today = DateTime.Today;
            ChartDate = today;
            WeekDate = today;
            MonthDate = today;
            YearDate = today;
            MonthlyOverviewDate = today;
            TabbarSelectedIndex = 0;
            SelectedPeriod = PeriodOptions[0];
            ColumnSelectedIndex = -1;
            ApplyLifetimeStats(null);
        }
        finally
        {
            IsRestoringState = false;
        }

        await LoadCategoryOptionsAsync().ConfigureAwait(false);
        await LoadAllSectionsAsync().ConfigureAwait(false);
    }

    public override Task RefreshAsync() => LoadAllSectionsAsync();

    public async Task ApplyCategoryColorAsync(string? hex)
    {
        if (_isSyncingCategoryColor || CurrentCategory == null || string.IsNullOrWhiteSpace(hex)) return;
        if (string.Equals(SelectedCategoryColor, hex, StringComparison.OrdinalIgnoreCase)) return;

        try
        {
            var updated = CurrentCategory with { Color = hex };
            await _categorys.UpdateAsync(updated).ConfigureAwait(false);

            await RunOnUiAsync(() =>
            {
                CurrentCategory = updated;
                SyncCategoryVisuals(updated);
                UpdateCategoryOptionColor(updated.ID, CategoryAccentColor);
                ApplyAccentToChartData();
            });
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to update category color: {ex.Message}", ex);
            _toastService.Error(ex.Message);
        }
    }

    private async Task LoadAllSectionsAsync()
    {
        await Task.WhenAll(
            LoadMemberCountsAsync(),
            LoadLifetimeStatsAsync(),
            LoadChartAndMembersAsync(),
            LoadMonthlyOverviewAsync()).ConfigureAwait(false);
    }

    private async Task OnKindChangedAsync()
    {
        var nextKind = (CategorySummaryKind)_selectedKind.Id;
        if (nextKind == Kind) return;

        Kind = nextKind;
        await Task.WhenAll(
            LoadLifetimeStatsAsync(),
            LoadChartAndMembersAsync(),
            LoadMonthlyOverviewAsync()).ConfigureAwait(false);
    }

    private async Task OnCategoryOptionChangedAsync(SelectItemModel? option)
    {
        if (_isSyncingCategoryOption || option == null || option.Id == CategoryId) return;

        CategoryId = option.Id;
        if (option.Data is CategoryModel cat)
        {
            CurrentCategory = cat;
            await RunOnUiAsync(() => SyncCategoryVisuals(cat));
        }
        else
        {
            CategoryName = option.Name ?? string.Empty;
        }

        ColumnSelectedIndex = -1;
        await LoadAllSectionsAsync().ConfigureAwait(false);
    }

    private async Task LoadCategoryOptionsAsync()
    {
        try
        {
            var cats = await _categorys.GetCategoriesAsync().ConfigureAwait(false);
            await RunOnUiAsync(() =>
            {
                _isSyncingCategoryOption = true;
                try
                {
                    var options = new List<SelectItemModel>(cats.Count);
                    SelectItemModel? matched = null;
                    foreach (var c in cats)
                    {
                        var item = new SelectItemModel
                        {
                            Id = c.ID,
                            Name = c.Name,
                            Img = c.IconFile,
                            IconColor = ChartColorHelper.Resolve(c.Color, c.IsSystem),
                            Data = c
                        };
                        options.Add(item);
                        if (c.ID == CategoryId)
                            matched = item;
                    }

                    CategoryOptions = options;
                    SelectedCategoryOption = matched ?? options.FirstOrDefault();
                    if (SelectedCategoryOption?.Data is CategoryModel activeCat)
                    {
                        CategoryId = activeCat.ID;
                        CurrentCategory = activeCat;
                        SyncCategoryVisuals(activeCat);
                    }
                }
                finally
                {
                    _isSyncingCategoryOption = false;
                }
            });
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load categories: {ex.Message}", ex);
        }
    }

    private void SyncCategoryVisuals(CategoryModel cat)
    {
        CategoryName = cat.Name ?? string.Empty;
        CategoryIcon = cat.IconFile;
        var resolved = ChartColorHelper.Resolve(cat.Color, cat.IsSystem);
        var raw = !string.IsNullOrWhiteSpace(cat.Color) ? cat.Color : resolved;

        _isSyncingCategoryColor = true;
        try
        {
            CategoryAccentColor = resolved;
            SelectedCategoryColor = raw;
            CategoryColorHexText = !string.IsNullOrWhiteSpace(cat.Color)
                ? cat.Color.ToUpperInvariant()
                : resolved.ToUpperInvariant();
        }
        finally
        {
            _isSyncingCategoryColor = false;
        }

        UpdateRuleSummary(cat);
        UpdateMemberCountSummary();
    }

    private void UpdateCategoryOptionColor(int categoryId, string resolvedHex)
    {
        var updated = new List<SelectItemModel>(CategoryOptions.Count);
        SelectItemModel? matched = null;
        foreach (var opt in CategoryOptions)
        {
            if (opt.Id == categoryId)
            {
                var next = new SelectItemModel
                {
                    Id = opt.Id,
                    Name = opt.Name,
                    Img = opt.Img,
                    IconColor = resolvedHex,
                    Data = CurrentCategory ?? opt.Data
                };
                updated.Add(next);
                matched = next;
            }
            else
            {
                updated.Add(opt);
            }
        }

        _isSyncingCategoryOption = true;
        try
        {
            CategoryOptions = updated;
            if (matched != null)
                SelectedCategoryOption = matched;
        }
        finally
        {
            _isSyncingCategoryOption = false;
        }
    }

    private void UpdateRuleSummary(CategoryModel cat)
    {
        if (cat.IsSystem)
        {
            RuleSummaryText = FormatOrFallback(ResourceStrings.CategorySystemDefaultDesc, "系统默认分类");
            return;
        }

        var dirCount = cat.IsDirectoryMatch ? SafeCount(() => cat.DirectoryList.Count) : 0;
        var urlCount = cat.IsUrlMatch ? SafeCount(() => cat.UrlPatternList.Count) : 0;
        if (dirCount > 0 || urlCount > 0)
        {
            var fmt = FormatOrFallback(ResourceStrings.CategoryRuleSummaryFormat, "目录规则 {0} 条 · 网址规则 {1} 条");
            RuleSummaryText = string.Format(fmt, dirCount, urlCount);
        }
        else
        {
            RuleSummaryText = string.Empty;
        }
    }

    private void UpdateMemberCountSummary()
    {
        var fmt = FormatOrFallback(ResourceStrings.CategoryMemberCountsFormat, "{0} 个应用 · {1} 个网站");
        MemberCountSummary = string.Format(fmt, _appCount, _siteCount);
    }

    private async Task LoadMemberCountsAsync()
    {
        var (cts, ct) = ReplaceCts(ref _countsCts);
        var categoryId = CategoryId;
        try
        {
            var appsTask = _appData.GetAppsByCategoryIDAsync(categoryId, ct);
            var sitesTask = _webData.GetWebSitesAsync(categoryId, ct);
            await Task.WhenAll(appsTask, sitesTask).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            var appCount = (await appsTask).Count;
            var siteCount = (await sitesTask).Count;

            await RunOnUiAsync(() =>
            {
                if (ct.IsCancellationRequested || CategoryId != categoryId) return;
                _appCount = appCount;
                _siteCount = siteCount;
                UpdateMemberCountSummary();
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load category member counts: {ex.Message}", ex);
        }
        finally
        {
            DisposeIfCurrent(ref _countsCts, cts);
        }
    }

    private async Task LoadLifetimeStatsAsync()
    {
        var (cts, ct) = ReplaceCts(ref _lifetimeCts);
        var categoryId = CategoryId;
        var kind = Kind;
        try
        {
            var stats = await _summaryData.GetLifetimeStatsAsync(kind, categoryId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            await RunOnUiAsync(() =>
            {
                if (ct.IsCancellationRequested || CategoryId != categoryId || Kind != kind) return;
                ApplyLifetimeStats(stats);
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load category lifetime stats: {ex.Message}", ex);
            await RunOnUiAsync(() => ApplyLifetimeStats(null));
        }
        finally
        {
            DisposeIfCurrent(ref _lifetimeCts, cts);
        }
    }

    internal void ApplyLifetimeStats(EntityLifetimeStatsModel? stats)
    {
        var display = LifetimeStatsFormatter.Format(stats, 0);
        LifetimeTotalText = display.TotalText;
        LifetimeActiveDaysText = display.ActiveDaysText;
        LifetimeDailyAvgText = display.DailyAvgText;
        LifetimeLongestDayText = display.LongestDayText;
        LifetimeLongestDayDateText = display.LongestDayDateText;
        LifetimeFirstDateText = display.FirstDateText;
        LifetimeLastActiveText = display.LastActiveText;
    }

    private async Task LoadChartAndMembersAsync()
    {
        var (cts, ct) = ReplaceCts(ref _chartCts);
        var categoryId = CategoryId;
        var kind = Kind;
        var periodId = TabbarSelectedIndex;
        DateTime start = default;
        DateTime end = default;
        string label = string.Empty;
        int nameIndexStart = 0;

        await RunOnUiAsync(() =>
        {
            (start, end, label, nameIndexStart) = ResolvePeriodRange(periodId);
            _rangeStart = start;
            _rangeEnd = end;
            RangeLabel = label;
            NameIndexStart = nameIndexStart;
            IsRestoringState = true;
            try
            {
                ColumnSelectedIndex = -1;
            }
            finally
            {
                IsRestoringState = false;
            }
            SelectedColumnLabel = label;
        });

        try
        {
            var summary = await _summaryData
                .GetSummaryAsync(kind, categoryId, start, end, null, null, ct)
                .ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            await RunOnUiAsync(() =>
            {
                if (ct.IsCancellationRequested || CategoryId != categoryId || Kind != kind) return;
                if (!string.IsNullOrEmpty(summary.CategoryName) && summary.CategoryName != "?" && string.IsNullOrEmpty(CategoryName))
                    CategoryName = summary.CategoryName;

                var (chartData, dataMax) = BuildLineChartData(summary, periodId);
                DataMaximum = dataMax;
                ChartData = chartData;
            });

            await LoadMembersAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load category chart data: {ex.Message}", ex);
        }
        finally
        {
            DisposeIfCurrent(ref _chartCts, cts);
        }
    }

    private async Task LoadMonthlyOverviewAsync()
    {
        var (cts, ct) = ReplaceCts(ref _monthlyCts);
        var categoryId = CategoryId;
        var kind = Kind;
        var monthAnchor = MonthlyOverviewDate;
        var monthStart = new DateTime(monthAnchor.Year, monthAnchor.Month, 1);
        var monthEnd = new DateTime(monthAnchor.Year, monthAnchor.Month, DateTime.DaysInMonth(monthAnchor.Year, monthAnchor.Month));

        try
        {
            var summaryTask = _summaryData.GetSummaryAsync(kind, categoryId, monthStart, monthEnd, null, null, ct);
            var entitySummaryTask = _entityData.GetEntitySummaryAsync(monthStart, monthEnd, browserMerged: false, ct);
            await Task.WhenAll(summaryTask, entitySummaryTask).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            var summary = await summaryTask;
            var entitySummary = await entitySummaryTask;

            var monthTotal = summary.TotalSeconds;
            var totalText = Time.ToString((int)Math.Min(monthTotal, int.MaxValue));
            var bestDay = summary.DailyTrend.Where(d => d.Seconds > 0).OrderByDescending(d => d.Seconds).FirstOrDefault();

            var denominator = kind switch
            {
                CategorySummaryKind.App => entitySummary?.AppSeconds ?? 0,
                CategorySummaryKind.Web => entitySummary?.SiteSeconds ?? 0,
                _ => entitySummary?.TotalSeconds ?? 0
            };

            var heatmap = new List<ChartsDataModel>();
            foreach (var point in summary.DailyTrend)
            {
                if (point.Seconds <= 0) continue;
                heatmap.Add(new ChartsDataModel
                {
                    DateTime = point.Date,
                    Value = point.Seconds,
                    Tag = Time.ToString((int)Math.Min(point.Seconds, int.MaxValue))
                });
            }
            if (heatmap.Count == 0)
                heatmap.Add(new ChartsDataModel { DateTime = monthStart });

            await RunOnUiAsync(() =>
            {
                if (ct.IsCancellationRequested || CategoryId != categoryId || Kind != kind) return;
                var noData = FormatOrFallback(ResourceStrings.NoData, "—");
                var longDayText = noData;
                if (bestDay != null)
                {
                    var fmt = FormatOrFallback(ResourceStrings.LongDayTips, "{0}: {1}");
                    longDayText = string.Format(fmt, bestDay.Date.ToString("dd"), Time.ToString((int)Math.Min(bestDay.Seconds, int.MaxValue)));
                }
                var ratioText = denominator > 0
                    ? Math.Min(1.0, monthTotal / (double)denominator).ToString("0.00%", CultureInfo.InvariantCulture)
                    : noData;

                MonthlyTotalText = totalText;
                MonthlyLongDayText = longDayText;
                MonthlyRatioText = ratioText;
                MonthlyHeatmapData = heatmap;
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load category monthly overview: {ex.Message}", ex);
        }
        finally
        {
            DisposeIfCurrent(ref _monthlyCts, cts);
        }
    }

    private async Task LoadMembersAsync()
    {
        var (cts, ct) = ReplaceCts(ref _membersCts);
        var categoryId = CategoryId;
        var kind = Kind;
        var selectedIndex = ColumnSelectedIndex;
        var periodId = TabbarSelectedIndex;

        DateTime subStart;
        DateTime subEnd;
        string label;

        if (selectedIndex < 0)
        {
            subStart = _rangeStart.Date;
            subEnd = _rangeEnd.Date.AddDays(1);
            label = RangeLabel;
        }
        else
        {
            (subStart, subEnd, label) = ResolveColumnRange(periodId, selectedIndex);
        }

        await RunOnUiAsync(() =>
        {
            SelectedColumnLabel = label;
            IsMembersLoading = true;
        });

        try
        {
            var members = await _summaryData.GetMembersAsync(kind, categoryId, subStart, subEnd, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            Dictionary<int, object>? appMap = null;
            Dictionary<int, object>? siteMap = null;
            if (members.Any(m => m.Id > 0))
            {
                if (kind is CategorySummaryKind.App or CategorySummaryKind.Unified)
                {
                    var apps = await _appData.GetAppsByCategoryIDAsync(categoryId, ct).ConfigureAwait(false);
                    appMap = apps.Where(a => a.ID > 0).ToDictionary(a => a.ID, a => (object)a);
                }
                if (kind is CategorySummaryKind.Web or CategorySummaryKind.Unified)
                {
                    var sites = await _webData.GetWebSitesAsync(categoryId, ct).ConfigureAwait(false);
                    siteMap = sites.Where(s => s.ID > 0).ToDictionary(s => s.ID, s => (object)s);
                }
            }

            await RunOnUiAsync(() =>
            {
                if (ct.IsCancellationRequested || CategoryId != categoryId || Kind != kind) return;

                var list = new List<ChartsDataModel>(members.Count);
                foreach (var m in members)
                {
                    object? model = null;
                    if (m.Id > 0)
                    {
                        var isSite = m.Kind == "site" || kind == CategorySummaryKind.Web;
                        if (isSite)
                            siteMap?.TryGetValue(m.Id, out model);
                        else
                            appMap?.TryGetValue(m.Id, out model);
                    }
                    list.Add(new ChartsDataModel
                    {
                        Name = m.Name,
                        Value = m.Seconds,
                        Icon = m.IconFile,
                        Tag = m.Seconds > 0 ? Time.ToString((int)Math.Min(m.Seconds, int.MaxValue)) : string.Empty,
                        Data = model
                    });
                }

                SelectedMembers = list;
                var countFmt = FormatOrFallback(ResourceStrings.CategoryMembersCountFormat, "{0} items");
                MembersCountText = string.Format(countFmt, list.Count);
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load category members: {ex.Message}", ex);
        }
        finally
        {
            await RunOnUiAsync(() =>
            {
                if (ReferenceEquals(_membersCts, cts))
                    IsMembersLoading = false;
            });
            DisposeIfCurrent(ref _membersCts, cts);
        }
    }

    private (List<ChartsDataModel> Data, double DataMax) BuildLineChartData(CategorySummaryModel summary, int periodId)
    {
        double[] values;
        string[] colNames = [];
        double dataMax = 0;

        if (periodId == 0)
        {
            var hours = summary.HourlyDistribution;
            values = new double[24];
            double peak = 0;
            for (var i = 0; i < 24; i++)
            {
                var v = i < hours.Count ? hours[i] : 0;
                values[i] = v;
                if (v > peak) peak = v;
            }
            dataMax = peak > 3600 ? 0 : 3600;
        }
        else if (periodId == 1)
        {
            var trend = summary.DailyTrend;
            values = new double[7];
            for (var i = 0; i < 7; i++)
                values[i] = i < trend.Count ? trend[i].Seconds : 0;
            colNames =
            [
                FormatOrFallback(ResourceStrings.Monday, "Mon"),
                FormatOrFallback(ResourceStrings.Tuesday, "Tue"),
                FormatOrFallback(ResourceStrings.Wednesday, "Wed"),
                FormatOrFallback(ResourceStrings.Thursday, "Thu"),
                FormatOrFallback(ResourceStrings.Friday, "Fri"),
                FormatOrFallback(ResourceStrings.Saturday, "Sat"),
                FormatOrFallback(ResourceStrings.Sunday, "Sun")
            ];
        }
        else if (periodId == 3)
        {
            values = new double[12];
            colNames = new string[12];
            for (var m = 0; m < 12; m++)
                colNames[m] = Application.Current?.Resources[$"{m + 1}Month"] as string ?? $"{m + 1}";
            foreach (var p in summary.DailyTrend)
            {
                if (p.Date.Month >= 1 && p.Date.Month <= 12)
                    values[p.Date.Month - 1] += p.Seconds;
            }
        }
        else
        {
            var trend = summary.DailyTrend;
            values = new double[trend.Count];
            for (var i = 0; i < trend.Count; i++)
                values[i] = trend[i].Seconds;
        }

        return (
            [
                new ChartsDataModel
                {
                    Name = CategoryName,
                    Color = CategoryAccentColor,
                    Values = values,
                    ColumnNames = colNames
                }
            ],
            dataMax);
    }

    private (DateTime Start, DateTime End, string Label, int NameIndexStart) ResolvePeriodRange(int periodId)
    {
        var today = DateTime.Today;
        switch (periodId)
        {
            case 1:
                var ws = StartOfWeek(WeekDate.Date);
                var we = ws.AddDays(6);
                var weekLabel = ws == StartOfWeek(today)
                    ? FormatOrFallback(ResourceStrings.ThisWeek, "This Week")
                    : $"{ws:M/d}–{we:M/d}";
                return (ws, we, weekLabel, 0);
            case 2:
                var ms = new DateTime(MonthDate.Year, MonthDate.Month, 1);
                var me = ms.AddMonths(1).AddDays(-1);
                var monthLabel = ms.Year == today.Year && ms.Month == today.Month
                    ? FormatOrFallback(ResourceStrings.ThisMonth, "This Month")
                    : ms.ToString("yyyy/MM");
                return (ms, me, monthLabel, 1);
            case 3:
                var ys = new DateTime(YearDate.Year, 1, 1);
                var ye = new DateTime(YearDate.Year, 12, 31);
                var yearLabel = ys.Year == today.Year
                    ? FormatOrFallback(ResourceStrings.ThisYear, "This Year")
                    : ys.Year.ToString();
                return (ys, ye, yearLabel, 1);
            default:
                var d = ChartDate.Date;
                var dayLabel = d == today
                    ? FormatOrFallback(ResourceStrings.Today, "Today")
                    : d.ToString("yyyy/MM/dd");
                return (d, d, dayLabel, 0);
        }
    }

    private (DateTime Start, DateTime End, string Label) ResolveColumnRange(int periodId, int colIndex)
    {
        if (periodId == 0)
        {
            var day = _rangeStart.Date;
            var start = day.AddHours(Math.Clamp(colIndex, 0, 23));
            return (start, start.AddHours(1), start.ToString("HH:00"));
        }
        if (periodId == 3)
        {
            var year = _rangeStart.Year;
            var month = Math.Clamp(colIndex + 1, 1, 12);
            var start = new DateTime(year, month, 1);
            return (start, start.AddMonths(1), start.ToString("yyyy/MM"));
        }
        var d = _rangeStart.Date.AddDays(Math.Max(0, colIndex));
        return (d, d.AddDays(1), d.ToString("M/d"));
    }

    private void ClearColumnSelection()
    {
        ColumnSelectedIndex = -1;
    }

    private void OnManageMembers()
    {
        if (CurrentCategory == null) return;
        _navigationService.NavigateTo(nameof(CategoryMembersPage), new CategoryCardItem
        {
            Data = CurrentCategory,
            Count = _appCount + _siteCount
        });
    }

    private void OnBack()
    {
        _navigationService.GoBack();
    }

    private void ApplyAccentToChartData()
    {
        if (ChartData.Count == 0) return;
        ChartData = ChartData.Select(m =>
        {
            m.Color = CategoryAccentColor;
            return m;
        }).ToList();
    }

    private void OnThemeChanged()
    {
        if (CurrentCategory == null) return;
        _ = RunOnUiAsync(() =>
        {
            SyncCategoryVisuals(CurrentCategory);
            UpdateCategoryOptionColor(CurrentCategory.ID, CategoryAccentColor);
            ApplyAccentToChartData();
        });
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        var diff = (7 + (int)date.DayOfWeek - (int)DayOfWeek.Monday) % 7;
        return date.AddDays(-diff).Date;
    }

    private static List<SelectItemModel> BuildKindOptions() =>
    [
        new() { Id = (int)CategorySummaryKind.Unified, Name = FormatOrFallback(ResourceStrings.FilterAll, "All") },
        new() { Id = (int)CategorySummaryKind.App, Name = FormatOrFallback(ResourceStrings.App, "App") },
        new() { Id = (int)CategorySummaryKind.Web, Name = FormatOrFallback(ResourceStrings.Website, "Website") }
    ];

    private static List<SelectItemModel> BuildPeriodOptions() =>
    [
        new() { Id = 0, Name = FormatOrFallback(ResourceStrings.Daily, "Daily") },
        new() { Id = 1, Name = FormatOrFallback(ResourceStrings.Weekly, "Weekly") },
        new() { Id = 2, Name = FormatOrFallback(ResourceStrings.Monthly, "Monthly") },
        new() { Id = 3, Name = FormatOrFallback(ResourceStrings.Yearly, "Yearly") }
    ];

    private static string FormatOrFallback(string value, string fallback) =>
        string.IsNullOrEmpty(value) ? fallback : value;

    private static int SafeCount(Func<int> getter)
    {
        try { return getter(); }
        catch { return 0; }
    }

    private static (CancellationTokenSource Cts, CancellationToken Token) ReplaceCts(ref CancellationTokenSource? field)
    {
        var prev = Interlocked.Exchange(ref field, null);
        if (prev != null)
        {
            prev.Cancel();
            prev.Dispose();
        }
        var next = new CancellationTokenSource();
        field = next;
        return (next, next.Token);
    }

    private static void DisposeIfCurrent(ref CancellationTokenSource? field, CancellationTokenSource cts)
    {
        if (ReferenceEquals(field, cts))
        {
            field = null;
            cts.Dispose();
        }
    }

    private static Task RunOnUiAsync(Action action)
    {
        if (Application.Current == null || Dispatcher.UIThread.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }
        return Dispatcher.UIThread.InvokeAsync(action).GetTask();
    }

    public override void Dispose()
    {
        ChartColorHelper.ThemeChanged -= OnThemeChanged;
        _lifetimeCts?.Cancel();
        _lifetimeCts?.Dispose();
        _chartCts?.Cancel();
        _chartCts?.Dispose();
        _monthlyCts?.Cancel();
        _monthlyCts?.Dispose();
        _membersCts?.Cancel();
        _membersCts?.Dispose();
        _countsCts?.Cancel();
        _countsCts?.Dispose();
        base.Dispose();
    }
}
