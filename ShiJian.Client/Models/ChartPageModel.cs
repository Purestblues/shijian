using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Controls;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.PageState;
using ShiJian.Client.Platform;
using ShiJian.Client.Shared.Models;

namespace ShiJian.Client.Models;

[GeneratePageState]
public partial class ChartPageModel : ModelBase
{
    private double _rowWidth;

    /// <summary>
    /// 图表行的实际宽度，由视图行为（RowWidthBehavior）回写
    /// </summary>
    public double RowWidth
    {
        get => _rowWidth;
        set
        {
            _rowWidth = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ColumnChartWidth));
            OnPropertyChanged(nameof(RadarChartWidth));
            OnPropertyChanged(nameof(TopListWidth));
            OnPropertyChanged(nameof(CardsWidth));
        }
    }

    private double BaseRadarWidth => OperatingSystem.IsMacOS() ? 366 : 350;
    private double BaseTopListWidth => OperatingSystem.IsMacOS() ? 336 : 320;
    private bool IsThreeColumnLayout =>
        _rowWidth > 0 && _rowWidth - (BaseRadarWidth + BaseTopListWidth + 40) >= 560;

    /// <summary>
    /// 雷达图宽度：三栏并排维持紧凑基线；两行布局（柱图独占首行）与「最为频繁」平分第二行，避免右侧大片留白
    /// </summary>
    public double RadarChartWidth
    {
        get
        {
            if (_rowWidth <= 0) return BaseRadarWidth;
            if (IsThreeColumnLayout) return BaseRadarWidth;
            if (_rowWidth < 680) return Math.Max(260, _rowWidth - 20);
            return Math.Max(280, Math.Floor((_rowWidth - 30) * 0.46));
        }
    }

    /// <summary>
    /// 「最为频繁」列表宽度：两行布局下占满第二行剩余空间
    /// </summary>
    public double TopListWidth
    {
        get
        {
            if (_rowWidth <= 0) return BaseTopListWidth;
            if (IsThreeColumnLayout) return BaseTopListWidth;
            if (_rowWidth < 680) return Math.Max(260, _rowWidth - 20);
            return Math.Max(280, Math.Floor(_rowWidth - 30 - RadarChartWidth));
        }
    }

    /// <summary>
    /// 行内柱状图宽度：空间足够（合并后 ≥560）时与雷达、最为频繁拼一行，
    /// 否则独占一行铺满
    /// </summary>
    public double ColumnChartWidth
    {
        get
        {
            if (_rowWidth <= 0) return double.NaN;
            var rest = BaseRadarWidth + BaseTopListWidth + 40; // 两块宽度 + 各自左margin + WrapPanel 外扩
            var merged = _rowWidth - rest;
            return merged >= 560 ? merged : Math.Max(320, _rowWidth - 20);
        }
    }

    /// <summary>
    /// 统计卡片行宽度：仅 macOS 下跟随内容区，其它平台维持固定 680
    /// </summary>
    public double CardsWidth
    {
        get
        {
            if (!PlatformHelper.IsMacOS) return 680;
            if (_rowWidth <= 0) return double.NaN;
            return _rowWidth - 20;
        }
    }

    private string _appCount;

    private int _columnSelectedIndex = -1;
    private List<ChartsDataModel> _data;

    private double _dataMaximum;
    private DateTime _date;
    private List<ChartsDataModel> _dayHoursData;
    private string _dayHoursSelectedTime;
    private string _diffAppCountType;
    private string _diffAppCountValue;

    private string _diffTotalTimeType;
    private string _diffTotalTimeValue;
    private bool _isCanColumnSelect = true;
    private double _lastWebPageCount;
    private double _lastWebSiteCount;

    private double _lastWebTotalTime;

    private DateTime _monthDate;

    private int _nameIndexStart;

    private List<ChartsDataModel> _radarData;
    private List<ChartsDataModel> _prevRadarData = [];
    private string _radarCompareLabel = string.Empty;
    private bool _hasRadarCompare;

    private DateTime _weekDate;

    private ObservableCollection<string> _tabbarData;

    private int _tabbarSelectedIndex;

    private AppModel _top1App;

    private List<ChartsDataModel> _topData;

    private string _topHours;

    private string _totalHours;

    private List<ChartsDataModel> _webBrowseStatisticsData;

    private List<ChartsDataModel> _webCategoriesPieData;

    private int _webColSelectedIndex = -1;
    private double _webPageCount;
    private double _webSiteCount;

    private List<ChartsDataModel> _webSitesColSelectedData;

    private string _webSitesColSelectedTimeText;

    private List<ChartsDataModel> _webSitesTopData;
    private double _webTotalTime;

    private string _webTotalTimeText;
    private string _weekDateStr;
    private bool _hasEntityError;
    private string _entityErrorText = string.Empty;

    private string _periodSubtitle = string.Empty;
    private string _totalDurationText = "0s";
    private string _activeSpanValue = "—";
    private string _activeSpanSubText = string.Empty;
    private HeatmapData _heatmap = HeatmapData.Empty;
    private string _totalDeltaDiffText = string.Empty;
    private string _entitySplitText = string.Empty;
    private string _peakOrAvgCaption = string.Empty;
    private string _peakOrAvgValue = "0s";
    private string _peakOrAvgUnit = string.Empty;
    private string _peakOrAvgSubText = string.Empty;
    private string _focusValue = "0s";
    private string _focusSubLabel = string.Empty;
    private string _focusDetailText = string.Empty;
    private string _trendTitle = string.Empty;
    private string _trendPeakText = string.Empty;
    private string _trendAvgText = string.Empty;
    private string _compareToggleText = string.Empty;
    private double[] _compareValues = [];
    private bool _isCompareEnabled = true;
    private string _selectedColumnSummary = string.Empty;
    private bool _hasSelectedColumn;
    private List<ChartCategoryBreakdownItem> _categoryBreakdown = [];
    private bool _hasRadarData;
    private SelectItemModel? _selectedRankingFilter;
    private List<ChartRankingRowItem> _rankingRows = [];
    private bool _hasRankingRows;
    private string _moversTitle = string.Empty;
    private List<ChartMoverItem> _risingMovers = [];
    private List<ChartMoverItem> _fallingMovers = [];
    private bool _hasRisingMovers;
    private bool _hasFallingMovers;
    private string _appMixDurationText = "0s";
    private string _appMixShareText = "0%";
    private double _appMixRatio;
    private string _siteMixDurationText = "0s";
    private string _siteMixShareText = "0%";
    private double _siteMixRatio;
    private string _webPageCountText = string.Empty;
    private bool _hasMixData;
    private List<ChartRhythmBandItem> _rhythmBands = [];
    private int _rhythmColumns = 4;

    private DateTime _yearDate;

    public List<SelectItemModel> PeriodOptions { get; set; } = [];
    public List<SelectItemModel> RankingFilterOptions { get; set; } = [];

    [PageState(LookupFrom = nameof(ShowTypeOptions))]
    public new SelectItemModel ShowType
    {
        get => base.ShowType;
        set => base.ShowType = value;
    }


    [PageState(DataCache = true)]
    public List<ChartsDataModel> Data
    {
        get => _data;
        set
        {
            _data = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// tabbar data
    /// </summary>
    public ObservableCollection<string> TabbarData
    {
        get => _tabbarData;
        set
        {
            _tabbarData = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// tabbar selected item index
    /// </summary>
    [PageState]
    public int TabbarSelectedIndex
    {
        get => _tabbarSelectedIndex;
        set
        {
            _tabbarSelectedIndex = value;
            OnPropertyChanged();
        }
    }

    private SelectItemModel? _selectedPeriod;
    [PageState(LookupFrom = nameof(PeriodOptions))]
    public SelectItemModel? SelectedPeriod
    {
        get => _selectedPeriod;
        set { _selectedPeriod = value; OnPropertyChanged(); }
    }

    [PageState]
    public string WeekDateStr
    {
        get => _weekDateStr;
        set
        {
            _weekDateStr = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public DateTime Date
    {
        get => _date;
        set
        {
            _date = value;
            OnPropertyChanged();
        }
    }



    [PageState]
    public DateTime WeekDate
    {
        get => _weekDate;
        set
        {
            _weekDate = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public DateTime MonthDate
    {
        get => _monthDate;
        set
        {
            _monthDate = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public DateTime YearDate
    {
        get => _yearDate;
        set
        {
            _yearDate = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public int NameIndexStart
    {
        get => _nameIndexStart;
        set
        {
            _nameIndexStart = value;
            OnPropertyChanged();
        }
    }

    [PageState(DataCache = true)]
    public List<ChartsDataModel> TopData
    {
        get => _topData;
        set
        {
            _topData = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public double DataMaximum
    {
        get => _dataMaximum;
        set
        {
            _dataMaximum = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public string TotalHours
    {
        get => _totalHours;
        set
        {
            _totalHours = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public string TopHours
    {
        get => _topHours;
        set
        {
            _topHours = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public string AppCount
    {
        get => _appCount;
        set
        {
            _appCount = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 柱状图选中列索引
    /// </summary>
    [PageState]
    public int ColumnSelectedIndex
    {
        get => _columnSelectedIndex;
        set
        {
            _columnSelectedIndex = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 指定时段app数据
    /// </summary>
    [PageState(DataCache = true)]
    public List<ChartsDataModel> DayHoursData
    {
        get => _dayHoursData;
        set
        {
            _dayHoursData = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 选中时段
    /// </summary>
    [PageState]
    public string DayHoursSelectedTime
    {
        get => _dayHoursSelectedTime;
        set
        {
            _dayHoursSelectedTime = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 是否允许选择
    /// </summary>
    [PageState]
    public bool IsCanColumnSelect
    {
        get => _isCanColumnSelect;
        set
        {
            _isCanColumnSelect = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 雷达图数据
    /// </summary>
    [PageState(DataCache = true)]
    public List<ChartsDataModel> RadarData
    {
        get => _radarData;
        set
        {
            _radarData = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 上一周期雷达图对比数据（昨日 / 上周 / 上月 / 去年）
    /// </summary>
    [PageState(DataCache = true)]
    public List<ChartsDataModel> PrevRadarData
    {
        get => _prevRadarData;
        set
        {
            _prevRadarData = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public string RadarCompareLabel
    {
        get => _radarCompareLabel;
        set
        {
            _radarCompareLabel = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public bool HasRadarCompare
    {
        get => _hasRadarCompare;
        set
        {
            _hasRadarCompare = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 使用时间最长的应用
    /// </summary>
    [PageState]
    public AppModel Top1App
    {
        get => _top1App;
        set
        {
            _top1App = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 时长对比上一周期变化（0无变化，1增加，-1减少）
    /// </summary>
    [PageState]
    public string DiffTotalTimeType
    {
        get => _diffTotalTimeType;
        set
        {
            _diffTotalTimeType = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 应用量对比上一周期变化（0无变化，1增加，-1减少）
    /// </summary>
    [PageState]
    public string DiffAppCountType
    {
        get => _diffAppCountType;
        set
        {
            _diffAppCountType = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 时长差异值
    /// </summary>
    [PageState]
    public string DiffTotalTimeValue
    {
        get => _diffTotalTimeValue;
        set
        {
            _diffTotalTimeValue = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 应用量差异值
    /// </summary>
    [PageState]
    public string DiffAppCountValue
    {
        get => _diffAppCountValue;
        set
        {
            _diffAppCountValue = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页分类统计饼图数据
    /// </summary>
    [PageState(DataCache = true)]
    public List<ChartsDataModel> WebCategoriesPieData
    {
        get => _webCategoriesPieData;
        set
        {
            _webCategoriesPieData = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页浏览时长统计数据（柱状图）
    /// </summary>
    [PageState(DataCache = true)]
    public List<ChartsDataModel> WebBrowseStatisticsData
    {
        get => _webBrowseStatisticsData;
        set
        {
            _webBrowseStatisticsData = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页浏览总时长
    /// </summary>
    [PageState]
    public string WebTotalTimeText
    {
        get => _webTotalTimeText;
        set
        {
            _webTotalTimeText = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页浏览总时长
    /// </summary>
    [PageState]
    public double WebTotalTime
    {
        get => _webTotalTime;
        set
        {
            _webTotalTime = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 站点浏览数量
    /// </summary>
    [PageState]
    public double WebSiteCount
    {
        get => _webSiteCount;
        set
        {
            _webSiteCount = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页浏览数量
    /// </summary>
    [PageState]
    public double WebPageCount
    {
        get => _webPageCount;
        set
        {
            _webPageCount = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 上一个周期网页浏览总时长
    /// </summary>
    [PageState]
    public double LastWebTotalTime
    {
        get => _lastWebTotalTime;
        set
        {
            _lastWebTotalTime = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 上一个周期站点浏览数量
    /// </summary>
    [PageState]
    public double LastWebSiteCount
    {
        get => _lastWebSiteCount;
        set
        {
            _lastWebSiteCount = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 上一个周期网页浏览数量
    /// </summary>
    [PageState]
    public double LastWebPageCount
    {
        get => _lastWebPageCount;
        set
        {
            _lastWebPageCount = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页站点最为频繁
    /// </summary>
    [PageState(DataCache = true)]
    public List<ChartsDataModel> WebSitesTopData
    {
        get => _webSitesTopData;
        set
        {
            _webSitesTopData = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页浏览数据柱状图选中列索引
    /// </summary>
    [PageState]
    public int WebColSelectedIndex
    {
        get => _webColSelectedIndex;
        set
        {
            _webColSelectedIndex = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页浏览数据柱状图选中列数据
    /// </summary>
    [PageState(DataCache = true)]
    public List<ChartsDataModel> WebSitesColSelectedData
    {
        get => _webSitesColSelectedData;
        set
        {
            _webSitesColSelectedData = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// 网页浏览数据柱状图选择列时间
    /// </summary>
    [PageState]
    public string WebSitesColSelectedTimeText
    {
        get => _webSitesColSelectedTimeText;
        set
        {
            _webSitesColSelectedTimeText = value;
            OnPropertyChanged();
        }
    }

    public bool HasEntityError
    {
        get => _hasEntityError;
        set
        {
            _hasEntityError = value;
            OnPropertyChanged();
        }
    }

    public string EntityErrorText
    {
        get => _entityErrorText;
        set
        {
            _entityErrorText = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public string PeriodSubtitle
    {
        get => _periodSubtitle;
        set { _periodSubtitle = value; OnPropertyChanged(); }
    }

    [PageState]
    public string TotalDurationText
    {
        get => _totalDurationText;
        set { _totalDurationText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string TotalDeltaDiffText
    {
        get => _totalDeltaDiffText;
        set { _totalDeltaDiffText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string EntitySplitText
    {
        get => _entitySplitText;
        set { _entitySplitText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string PeakOrAvgCaption
    {
        get => _peakOrAvgCaption;
        set { _peakOrAvgCaption = value; OnPropertyChanged(); }
    }

    [PageState]
    public string PeakOrAvgValue
    {
        get => _peakOrAvgValue;
        set { _peakOrAvgValue = value; OnPropertyChanged(); }
    }

    [PageState]
    public string PeakOrAvgUnit
    {
        get => _peakOrAvgUnit;
        set { _peakOrAvgUnit = value; OnPropertyChanged(); }
    }

    [PageState]
    public string PeakOrAvgSubText
    {
        get => _peakOrAvgSubText;
        set { _peakOrAvgSubText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string FocusValue
    {
        get => _focusValue;
        set { _focusValue = value; OnPropertyChanged(); }
    }

    [PageState]
    public string FocusSubLabel
    {
        get => _focusSubLabel;
        set { _focusSubLabel = value; OnPropertyChanged(); }
    }

    [PageState]
    public string FocusDetailText
    {
        get => _focusDetailText;
        set { _focusDetailText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string TrendTitle
    {
        get => _trendTitle;
        set { _trendTitle = value; OnPropertyChanged(); }
    }

    [PageState]
    public string TrendPeakText
    {
        get => _trendPeakText;
        set { _trendPeakText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string TrendAvgText
    {
        get => _trendAvgText;
        set { _trendAvgText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string CompareToggleText
    {
        get => _compareToggleText;
        set { _compareToggleText = value; OnPropertyChanged(); }
    }

    [PageState(DataCache = true)]
    public double[] CompareValues
    {
        get => _compareValues;
        set { _compareValues = value; OnPropertyChanged(); }
    }

    [PageState]
    public bool IsCompareEnabled
    {
        get => _isCompareEnabled;
        set { _isCompareEnabled = value; OnPropertyChanged(); }
    }

    [PageState]
    public string SelectedColumnSummary
    {
        get => _selectedColumnSummary;
        set { _selectedColumnSummary = value; OnPropertyChanged(); }
    }

    [PageState]
    public bool HasSelectedColumn
    {
        get => _hasSelectedColumn;
        set { _hasSelectedColumn = value; OnPropertyChanged(); }
    }

    [PageState(DataCache = true)]
    public List<ChartCategoryBreakdownItem> CategoryBreakdown
    {
        get => _categoryBreakdown;
        set { _categoryBreakdown = value; OnPropertyChanged(); }
    }

    [PageState]
    public bool HasRadarData
    {
        get => _hasRadarData;
        set { _hasRadarData = value; OnPropertyChanged(); }
    }

    [PageState(LookupFrom = nameof(RankingFilterOptions))]
    public SelectItemModel? SelectedRankingFilter
    {
        get => _selectedRankingFilter;
        set { _selectedRankingFilter = value; OnPropertyChanged(); }
    }

    [PageState(DataCache = true)]
    public List<ChartRankingRowItem> RankingRows
    {
        get => _rankingRows;
        set { _rankingRows = value; OnPropertyChanged(); }
    }

    [PageState]
    public bool HasRankingRows
    {
        get => _hasRankingRows;
        set { _hasRankingRows = value; OnPropertyChanged(); }
    }

    [PageState]
    public string MoversTitle
    {
        get => _moversTitle;
        set { _moversTitle = value; OnPropertyChanged(); }
    }

    [PageState(DataCache = true)]
    public List<ChartMoverItem> RisingMovers
    {
        get => _risingMovers;
        set { _risingMovers = value; OnPropertyChanged(); }
    }

    [PageState(DataCache = true)]
    public List<ChartMoverItem> FallingMovers
    {
        get => _fallingMovers;
        set { _fallingMovers = value; OnPropertyChanged(); }
    }

    [PageState]
    public bool HasRisingMovers
    {
        get => _hasRisingMovers;
        set { _hasRisingMovers = value; OnPropertyChanged(); }
    }

    [PageState]
    public bool HasFallingMovers
    {
        get => _hasFallingMovers;
        set { _hasFallingMovers = value; OnPropertyChanged(); }
    }

    [PageState]
    public string AppMixDurationText
    {
        get => _appMixDurationText;
        set { _appMixDurationText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string AppMixShareText
    {
        get => _appMixShareText;
        set { _appMixShareText = value; OnPropertyChanged(); }
    }

    [PageState]
    public double AppMixRatio
    {
        get => _appMixRatio;
        set { _appMixRatio = value; OnPropertyChanged(); }
    }

    [PageState]
    public string SiteMixDurationText
    {
        get => _siteMixDurationText;
        set { _siteMixDurationText = value; OnPropertyChanged(); }
    }

    [PageState]
    public string SiteMixShareText
    {
        get => _siteMixShareText;
        set { _siteMixShareText = value; OnPropertyChanged(); }
    }

    [PageState]
    public double SiteMixRatio
    {
        get => _siteMixRatio;
        set { _siteMixRatio = value; OnPropertyChanged(); }
    }

    [PageState]
    public string WebPageCountText
    {
        get => _webPageCountText;
        set { _webPageCountText = value; OnPropertyChanged(); }
    }

    [PageState]
    public bool HasMixData
    {
        get => _hasMixData;
        set { _hasMixData = value; OnPropertyChanged(); }
    }

    [PageState(DataCache = true)]
    public List<ChartRhythmBandItem> RhythmBands
    {
        get => _rhythmBands;
        set { _rhythmBands = value; OnPropertyChanged(); }
    }

    [PageState]
    public int RhythmColumns
    {
        get => _rhythmColumns;
        set { _rhythmColumns = value; OnPropertyChanged(); }
    }

    [PageState]
    public string ActiveSpanValue
    {
        get => _activeSpanValue;
        set { _activeSpanValue = value; OnPropertyChanged(); }
    }

    [PageState]
    public string ActiveSpanSubText
    {
        get => _activeSpanSubText;
        set { _activeSpanSubText = value; OnPropertyChanged(); }
    }

    [PageState(DataCache = true)]
    public HeatmapData Heatmap
    {
        get => _heatmap;
        set { _heatmap = value; OnPropertyChanged(); }
    }
}

    