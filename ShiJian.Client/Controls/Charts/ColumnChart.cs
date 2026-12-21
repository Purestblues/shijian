using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Librarys;
using ShiJian.Client.Shared.Librarys;

namespace ShiJian.Client.Controls.Charts;

public enum ColumnChartDisplayMode
{
    Column,
    Line
}

public class ColumnChart : TemplatedControl
{
    public static readonly DirectProperty<ColumnChart, IEnumerable<ChartsDataModel>> DataProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, IEnumerable<ChartsDataModel>>(
            nameof(Data), o => o.Data, (o, v) => o.Data = v);

    public static readonly DirectProperty<ColumnChart, double> DataMaximumProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, double>(
            nameof(DataMaximum), o => o.DataMaximum, (o, v) => o.DataMaximum = v);

    public static readonly DirectProperty<ColumnChart, int> NameIndexStartProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, int>(
            nameof(NameIndexStart), o => o.NameIndexStart, (o, v) => o.NameIndexStart = v);

    public static readonly DirectProperty<ColumnChart, bool> IsStackProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, bool>(
            nameof(IsStack), o => o.IsStack, (o, v) => o.IsStack = v);

    public static readonly DirectProperty<ColumnChart, bool> IsShowTotalProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, bool>(
            nameof(IsShowTotal), o => o.IsShowTotal, (o, v) => o.IsShowTotal = v);

    public static readonly DirectProperty<ColumnChart, bool> IsShowLegendTotalProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, bool>(
            nameof(IsShowLegendTotal), o => o.IsShowLegendTotal, (o, v) => o.IsShowLegendTotal = v);

    public static readonly DirectProperty<ColumnChart, bool> IsCanColumnSelectProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, bool>(
            nameof(IsCanColumnSelect), o => o.IsCanColumnSelect, (o, v) => o.IsCanColumnSelect = v);

    public static readonly DirectProperty<ColumnChart, int> ColumnSelectedIndexProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, int>(
            nameof(ColumnSelectedIndex), o => o.ColumnSelectedIndex, (o, v) => o.ColumnSelectedIndex = v);

    public static readonly DirectProperty<ColumnChart, bool> IsShowCategoryProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, bool>(
            nameof(IsShowCategory), o => o.IsShowCategory, (o, v) => o.IsShowCategory = v);

    public static readonly DirectProperty<ColumnChart, ChartDataValueType> DataValueTypeProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, ChartDataValueType>(
            nameof(DataValueType), o => o.DataValueType, (o, v) => o.DataValueType = v);

    public static readonly DirectProperty<ColumnChart, string> TotalProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, string>(
            nameof(Total), o => o.Total, (o, v) => o.Total = v);

    public static readonly DirectProperty<ColumnChart, string> UnitProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, string>(
            nameof(Unit), o => o.Unit, (o, v) => o.Unit = v);

    public static readonly DirectProperty<ColumnChart, string> MaximumProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, string>(
            nameof(Maximum), o => o.Maximum, (o, v) => o.Maximum = v);

    public static readonly DirectProperty<ColumnChart, string> MedianProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, string>(
            nameof(Median), o => o.Median, (o, v) => o.Median = v);

    public static readonly DirectProperty<ColumnChart, List<ChartColumnInfoModel>> ColumnInfoListProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, List<ChartColumnInfoModel>>(
            nameof(ColumnInfoList), o => o.ColumnInfoList, (o, v) => o.ColumnInfoList = v);

    public static readonly DirectProperty<ColumnChart, List<ChartColumnInfoModel>> ColumnValuesInfoListProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, List<ChartColumnInfoModel>>(
            nameof(ColumnValuesInfoList), o => o.ColumnValuesInfoList, (o, v) => o.ColumnValuesInfoList = v);

    public static readonly DirectProperty<ColumnChart, bool> IsShowValuesPopupProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, bool>(
            nameof(IsShowValuesPopup), o => o.IsShowValuesPopup, (o, v) => o.IsShowValuesPopup = v);

    public static readonly DirectProperty<ColumnChart, Control> ValuesPopupPlacementTargetProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, Control>(
            nameof(ValuesPopupPlacementTarget), o => o.ValuesPopupPlacementTarget, (o, v) => o.ValuesPopupPlacementTarget = v);

    public static readonly DirectProperty<ColumnChart, double> ValuesPopupHorizontalOffsetProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, double>(
            nameof(ValuesPopupHorizontalOffset), o => o.ValuesPopupHorizontalOffset, (o, v) => o.ValuesPopupHorizontalOffset = v);

    public static readonly DirectProperty<ColumnChart, IEnumerable<double>?> CompareValuesProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, IEnumerable<double>?>(
            nameof(CompareValues), o => o.CompareValues, (o, v) => o.CompareValues = v);

    public static readonly DirectProperty<ColumnChart, bool> IsCompareVisibleProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, bool>(
            nameof(IsCompareVisible), o => o.IsCompareVisible, (o, v) => o.IsCompareVisible = v);

    public static readonly DirectProperty<ColumnChart, ColumnChartDisplayMode> DisplayModeProperty =
        AvaloniaProperty.RegisterDirect<ColumnChart, ColumnChartDisplayMode>(
            nameof(DisplayMode), o => o.DisplayMode, (o, v) => o.DisplayMode = v);

    private IEnumerable<ChartsDataModel> _data = [];
    private double _dataMaximum;
    private int _nameIndexStart;
    private bool _isStack;
    private bool _isShowTotal = true;
    private bool _isShowLegendTotal;
    private bool _isCanColumnSelect;
    private int _columnSelectedIndex = -1;
    private bool _isShowCategory = true;
    private ChartDataValueType _dataValueType;
    private string _total = string.Empty;
    private string _unit = string.Empty;
    private string _maximum = string.Empty;
    private string _median = string.Empty;
    private List<ChartColumnInfoModel> _columnInfoList;
    private List<ChartColumnInfoModel> _columnValuesInfoList;
    private bool _isShowValuesPopup;
    private Control _valuesPopupPlacementTarget;
    private double _valuesPopupHorizontalOffset;
    private IEnumerable<double>? _compareValues;
    private bool _isCompareVisible;
    private ColumnChartDisplayMode _displayMode = ColumnChartDisplayMode.Column;

    private ColumnChartCanvas? _chartCanvas;
    private EmptyData? _emptyDataView;
    private Border? _chartBorder;

    public IEnumerable<ChartsDataModel> Data { get => _data; set => SetAndRaise(DataProperty, ref _data, value); }
    public double DataMaximum { get => _dataMaximum; set => SetAndRaise(DataMaximumProperty, ref _dataMaximum, value); }
    public int NameIndexStart { get => _nameIndexStart; set => SetAndRaise(NameIndexStartProperty, ref _nameIndexStart, value); }
    public bool IsStack { get => _isStack; set => SetAndRaise(IsStackProperty, ref _isStack, value); }
    public bool IsShowTotal { get => _isShowTotal; set => SetAndRaise(IsShowTotalProperty, ref _isShowTotal, value); }
    public bool IsShowLegendTotal { get => _isShowLegendTotal; set => SetAndRaise(IsShowLegendTotalProperty, ref _isShowLegendTotal, value); }
    public bool IsCanColumnSelect { get => _isCanColumnSelect; set => SetAndRaise(IsCanColumnSelectProperty, ref _isCanColumnSelect, value); }
    public int ColumnSelectedIndex { get => _columnSelectedIndex; set => SetAndRaise(ColumnSelectedIndexProperty, ref _columnSelectedIndex, value); }
    public bool IsShowCategory { get => _isShowCategory; set => SetAndRaise(IsShowCategoryProperty, ref _isShowCategory, value); }
    public ChartDataValueType DataValueType { get => _dataValueType; set => SetAndRaise(DataValueTypeProperty, ref _dataValueType, value); }
    public string Total { get => _total; set => SetAndRaise(TotalProperty, ref _total, value); }
    public string Unit { get => _unit; set => SetAndRaise(UnitProperty, ref _unit, value); }
    public string Maximum { get => _maximum; set => SetAndRaise(MaximumProperty, ref _maximum, value); }
    public string Median { get => _median; set => SetAndRaise(MedianProperty, ref _median, value); }
    public List<ChartColumnInfoModel> ColumnInfoList { get => _columnInfoList; set => SetAndRaise(ColumnInfoListProperty, ref _columnInfoList, value); }
    public List<ChartColumnInfoModel> ColumnValuesInfoList { get => _columnValuesInfoList; set => SetAndRaise(ColumnValuesInfoListProperty, ref _columnValuesInfoList, value); }
    public bool IsShowValuesPopup { get => _isShowValuesPopup; set => SetAndRaise(IsShowValuesPopupProperty, ref _isShowValuesPopup, value); }
    public Control ValuesPopupPlacementTarget { get => _valuesPopupPlacementTarget; set => SetAndRaise(ValuesPopupPlacementTargetProperty, ref _valuesPopupPlacementTarget, value); }
    public double ValuesPopupHorizontalOffset { get => _valuesPopupHorizontalOffset; set => SetAndRaise(ValuesPopupHorizontalOffsetProperty, ref _valuesPopupHorizontalOffset, value); }
    public IEnumerable<double>? CompareValues { get => _compareValues; set => SetAndRaise(CompareValuesProperty, ref _compareValues, value); }
    public bool IsCompareVisible { get => _isCompareVisible; set => SetAndRaise(IsCompareVisibleProperty, ref _isCompareVisible, value); }
    public ColumnChartDisplayMode DisplayMode { get => _displayMode; set => SetAndRaise(DisplayModeProperty, ref _displayMode, value); }

    protected override Type StyleKeyOverride => typeof(ColumnChart);

    public ColumnChart()
    {
        // 图表要能被 Tab 到，否则键盘用户完全够不着
        Focusable = true;
        IsTabStop = true;

        // 焦点进出时重画焦点环
        GotFocus += (_, _) => _chartCanvas?.InvalidateVisual();
        LostFocus += (_, _) => _chartCanvas?.InvalidateVisual();
    }

    /// <summary>列数，由画布在渲染时回填（列数是按标签算出来的，拿不到 Data 的长度）</summary>
    internal int ColumnCount { get; private set; }

    internal void SetColumnCount(int count) => ColumnCount = count;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Handled || !IsCanColumnSelect || ColumnCount <= 0) return;

        var current = ColumnSelectedIndex;
        switch (e.Key)
        {
            case Key.Left:
                current = current <= 0 ? ColumnCount - 1 : current - 1;
                break;
            case Key.Right:
                current = current < 0 || current >= ColumnCount - 1 ? 0 : current + 1;
                break;
            case Key.Home:
                current = 0;
                break;
            case Key.End:
                current = ColumnCount - 1;
                break;
            case Key.Escape:
                if (current < 0) return;
                current = -1;
                break;
            default:
                return;
        }

        ColumnSelectedIndex = current;
        e.Handled = true;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _chartCanvas = e.NameScope.Find<ColumnChartCanvas>("TypeColumnCanvas");
        if (_chartCanvas != null)
            _chartCanvas.SetOwner(this);
        _emptyDataView = e.NameScope.Find<EmptyData>("EmptyDataView");
        _chartBorder = e.NameScope.Find<Border>("ChartBorder");
        UpdateVisibility();
        UpdateComputedValues();
        _chartCanvas?.InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DataProperty || change.Property == DataMaximumProperty ||
            change.Property == IsStackProperty || change.Property == NameIndexStartProperty ||
            change.Property == CompareValuesProperty || change.Property == IsCompareVisibleProperty ||
            change.Property == DisplayModeProperty)
        {
            if (change.Property == DataProperty || change.Property == DisplayModeProperty)
            {
                _chartCanvas?.ClearHover();
                IsShowValuesPopup = false;
            }
            UpdateVisibility();
            UpdateComputedValues();
            _chartCanvas?.InvalidateVisual();
        }

        if (change.Property == ColumnSelectedIndexProperty)
            _chartCanvas?.InvalidateVisual();
    }

    internal double[]? GetActiveCompareArray(int colCount)
    {
        if (!IsCompareVisible || CompareValues == null || colCount <= 0) return null;
        var arr = CompareValues as double[] ?? CompareValues.ToArray();
        return arr.Length == 0 ? null : arr;
    }

    internal void UpdateComputedValues()
    {
        var list = Data?.ToList();
        if (list == null || list.Count == 0 || list[0]?.Values == null || list[0].Values.Length == 0)
        {
            Maximum = Median = Total = string.Empty;
            ColumnInfoList = null;
            return;
        }

        var colValueCount = list[0].Values.Length;
        var tempValueArr = new double[colValueCount];
        double maxValue = 0;

        foreach (var item in list)
        {
            for (var i = 0; i < colValueCount; i++) tempValueArr[i] += item.Values[i];
            var max = item.Values.Max();
            if (max > maxValue) maxValue = max;
        }

        var compareArr = GetActiveCompareArray(colValueCount);
        var compareMax = compareArr != null ? compareArr.Take(colValueCount).DefaultIfEmpty(0).Max() : 0;

        if (DataMaximum > 0) maxValue = DataMaximum;
        else if (IsStack) maxValue = Math.Max(tempValueArr.Max(), compareMax);
        else maxValue = Math.Max(maxValue, compareMax);
        if (maxValue == 0) maxValue = 10;

        Maximum = CoverValue(maxValue);
        Median = CoverValue(maxValue / 2);
        Total = CoverValue(list.Sum(item => item.Values.Sum()));
        ColumnInfoList = BuildLegend(list, -1);
    }

    internal List<ChartColumnInfoModel> BuildLegend(List<ChartsDataModel> list, int colIndex)
    {
        var result = new List<ChartColumnInfoModel>();
        double total = 0;

        foreach (var item in list)
        {
            var value = colIndex < 0 ? item.Values.Sum() : item.Values[colIndex];
            if (value > 0)
            {
                result.Add(new ChartColumnInfoModel
                {
                    Color = item.Color,
                    Name = item.Name,
                    Icon = item.Icon,
                    Text = CoverValue(value) + Unit,
                    Value = value
                });
                total += value;
            }
        }

        result = result.OrderByDescending(x => x.Value).ToList();

        if (IsShowLegendTotal && total > 0)
        {
            var totalName = Application.Current?.FindResource("Total") as string ?? "Total";
            result.Add(new ChartColumnInfoModel
            {
                Name = totalName,
                Text = CoverValue(total) + Unit
            });
        }

        return result;
    }

    private void UpdateVisibility()
    {
        var list = Data?.ToList();
        var hasData = list != null && list.Count > 0 && list[0]?.Values != null && list[0].Values.Length > 0;
        if (_emptyDataView != null) _emptyDataView.IsVisible = !hasData;
        if (_chartBorder != null) _chartBorder.IsVisible = hasData;
    }

    internal string CoverValue(double value) =>
        DataValueType == ChartDataValueType.Seconds ? Time.ToString((int)value) : value.ToString();
}

public class ColumnChartCanvas : Control
{
    private ColumnChart? _owner;
    private int _hoverColumnIndex = -1;
    private double _columnWidth;
    private double _plotLeft;
    private double _plotWidth;
    private double _lineStartX;
    private double _lineSpanX;
    private double[]? _pointXCoords;
    private int _columnCount;
    private readonly Dictionary<int, List<ChartColumnInfoModel>> _columnPopupData = new();
    private bool _isLegendDefault = true;

    private const double UnselectedColumnOpacity = 0.32;
    private const double HoverBarLiftOpacity = 0.16;

    private const double BandRadius = 8;
    private const double BandInset = 2;
    private const double BandLineWidth = 1;

    private const double FallbackHoverFillOpacity = 0.08;
    private const double FallbackSelectedFillOpacity = 0.18;
    private const double FallbackHoverHaloOpacity = 0.3;
    private const double FallbackHoverStrokeOpacity = 0.55;
    private const double FallbackSelectedHaloOpacity = 0.35;
    private const double FallbackSelectedStrokeOpacity = 0.6;

    internal void SetOwner(ColumnChart owner) => _owner = owner;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        InvalidateVisual();
        return result;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (_owner?.Data == null) return;

        var list = _owner.Data.ToList();
        if (list.Count == 0) return;

        var firstData = list[0];
        if (firstData?.Values == null || firstData.Values.Length == 0) return;

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0) return;

        context.FillRectangle(new SolidColorBrush(Colors.Transparent), new Rect(0, 0, width, height));

        var colValueCount = firstData.Values.Length;
        var tempValueArr = new double[colValueCount];
        double maxValue = 0;

        foreach (var item in list)
        {
            for (var i = 0; i < colValueCount; i++) tempValueArr[i] += item.Values[i];
            var max = item.Values.Max();
            if (max > maxValue) maxValue = max;
        }

        var compareArr = _owner.GetActiveCompareArray(colValueCount);
        var compareMax = compareArr != null ? compareArr.Take(colValueCount).DefaultIfEmpty(0).Max() : 0;

        var dataMaximum = _owner.DataMaximum;
        if (dataMaximum > 0) maxValue = dataMaximum;
        else if (_owner.IsStack) maxValue = Math.Max(tempValueArr.Max(), compareMax);
        else maxValue = Math.Max(maxValue, compareMax);
        if (maxValue == 0) maxValue = 10;

        var columns = firstData.Values.Length;
        _columnCount = columns;
        _owner.SetColumnCount(columns);

        if (_owner.DisplayMode == ColumnChartDisplayMode.Line)
        {
            RenderLineChart(context, list, firstData, tempValueArr, maxValue, width, height);
            return;
        }

        const double colNameHeight = 25;
        const double colNameBottomMargin = 3;
        const double focusInset = 2.0;
        const double axisPadLeft = 8.0;
        const double axisPadRight = 4.0;
        var chartHeight = height - colNameHeight - colNameBottomMargin;
        if (chartHeight <= 0) chartHeight = 1;

        var columnNames = firstData.ColumnNames;
        var subTextBrush = TryGetBrush("SubTextBrush") ?? new SolidColorBrush(Color.Parse("#6E7A8A"));
        var refLineBrush = TryGetBrush("ChartRefLineBrush") ?? TryGetBrush("DividerStrongBrush") ?? subTextBrush;
        var themeColorStr = ResolveThemeColorString();
        var themeColor = Color.Parse(themeColorStr);
        var themeBrush = TryGetBrush("ThemeBrush") ?? new SolidColorBrush(themeColor);

        // 先计算右侧参考线标签宽度，为列柱留出独立右侧刻度通道，避免最右列（如 23 时）与轴字重叠
        var avg = tempValueArr.Average();
        var avgText = _owner.CoverValue(avg);
        var avgY = maxValue > 0
            ? chartHeight - (avg / maxValue * chartHeight) + colNameBottomMargin
            : chartHeight + colNameBottomMargin;
        var midY = chartHeight / 2 + colNameBottomMargin;
        var refItems = new (string Text, double LineY, IBrush Color, int Priority)[]
        {
            (_owner.Maximum, colNameBottomMargin, refLineBrush, 0),
            (_owner.Median, midY, refLineBrush, 2),
            (avgText, avgY, themeBrush, 1)
        };
        double maxAxisLabelWidth = 0;
        foreach (var item in refItems)
        {
            if (string.IsNullOrEmpty(item.Text)) continue;
            var w = CreateFormattedText(item.Text, 12, item.Color).Width;
            if (w > maxAxisLabelWidth) maxAxisLabelWidth = w;
        }

        _plotLeft = focusInset;
        var rightGutter = maxAxisLabelWidth > 0 ? maxAxisLabelWidth + axisPadLeft + axisPadRight : focusInset;
        var plotWidth = Math.Max(1, width - _plotLeft - rightGutter);
        _columnWidth = plotWidth / columns;

        var margin = 5;
        if (columns <= 7) margin = 25;
        else if (columns <= 12) margin = 15;
        else if (columns >= 20) margin = 2;
        if (margin * 2 >= _columnWidth - 2)
            margin = Math.Max(1, (int)Math.Floor((_columnWidth - 2) / 2));

        var colValueRectWidth = _columnWidth - margin * 2;
        if (colValueRectWidth <= 0) colValueRectWidth = 1;

        var selectedIndex = _owner.IsCanColumnSelect ? _owner.ColumnSelectedIndex : -1;
        var hasSelection = selectedIndex >= 0 && selectedIndex < columns;
        var hoverIndex = _hoverColumnIndex >= 0 && _hoverColumnIndex < columns ? _hoverColumnIndex : -1;

        var hoverFill = TryGetBrush("HoverBackgroundBrush")
                        ?? new SolidColorBrush(themeColor) { Opacity = FallbackHoverFillOpacity };
        var selectedFill = TryGetBrush("ThemeTintBrush", hoverIndex == selectedIndex ? 1.2 : 1)
                           ?? new SolidColorBrush(themeColor) { Opacity = FallbackSelectedFillOpacity };
        var hoverHalo = TryGetBrush("SelectRingBrush", 0.5)
                        ?? new SolidColorBrush(themeColor) { Opacity = FallbackHoverHaloOpacity };
        var hoverStroke = TryGetBrush("CardBorderHoverBrush")
                          ?? new SolidColorBrush(themeColor) { Opacity = FallbackHoverStrokeOpacity };
        var selectedHalo = TryGetBrush("SelectRingBrush")
                           ?? new SolidColorBrush(themeColor) { Opacity = FallbackSelectedHaloOpacity };
        var selectedStroke = TryGetBrush("ThemeBrush", 0.75)
                             ?? new SolidColorBrush(themeColor) { Opacity = FallbackSelectedStrokeOpacity };

        _columnPopupData.Clear();

        if (hoverIndex >= 0 && hoverIndex != selectedIndex)
            FillColumnBand(context, hoverIndex, height, hoverFill);
        if (hasSelection)
            FillColumnBand(context, selectedIndex, height, selectedFill);

        // 绘制列名
        for (var i = 0; i < columns; i++)
        {
            var colName = columnNames != null && columnNames.Length > 0
                ? columnNames[i]
                : (i + _owner.NameIndexStart).ToString();

            var isSelected = hasSelection && i == selectedIndex;
            var isHovered = i == hoverIndex;
            var nameBrush = isSelected || isHovered ? themeBrush : subTextBrush;
            var formattedText = CreateFormattedText(colName, 12, nameBrush,
                isSelected ? FontWeight.SemiBold : FontWeight.Normal);
            var textX = _plotLeft + i * _columnWidth + (_columnWidth - formattedText.Width) / 2;
            var textY = height - colNameBottomMargin - formattedText.Height;
            context.DrawText(formattedText, new Point(textX, textY));
        }

        // 绘制上期对比幽灵背柱
        if (compareArr != null)
        {
            var baseCompareBrush = TryGetBrush("ChartCompareBrush")
                                   ?? new SolidColorBrush(Color.Parse("#9D7298")) { Opacity = 0.22 };
            var baseColor = (baseCompareBrush as ISolidColorBrush)?.Color ?? Color.Parse("#9D7298");
            var baseOpacity = baseCompareBrush.Opacity;

            for (var i = 0; i < columns && i < compareArr.Length; i++)
            {
                var compValue = compareArr[i];
                if (compValue <= 0) continue;

                var compHeight = Math.Min(chartHeight, compValue / maxValue * chartHeight);
                var compWidth = Math.Min(_columnWidth - 2, colValueRectWidth + 4);
                var compX = _plotLeft + i * _columnWidth + (_columnWidth - compWidth) / 2;
                var compY = height - colNameHeight - compHeight;
                var radius = Math.Min(3.0, compHeight / 2);

                var brush = new SolidColorBrush(baseColor)
                {
                    Opacity = hasSelection && i != selectedIndex
                        ? baseOpacity * UnselectedColumnOpacity
                        : baseOpacity
                };
                context.DrawRectangle(brush, null, new Rect(compX, compY, compWidth, compHeight), radius, radius);
            }
        }

        // 绘制柱子
        var hoverBarRects = new List<Rect>();
        var barRadius = !_owner.IsStack ? 4.0 : 2.5;

        for (var i = 0; i < columns; i++)
        {
            var valuesPopupList = new List<ChartColumnInfoModel>();
            double currentBottom = colNameHeight;

            foreach (var item in list)
            {
                var colColorStr = item.Color ?? themeColorStr;
                var value = item.Values[i];
                if (value > 0)
                {
                    var rectHeight = value / maxValue * chartHeight;
                    var drawHeight = _owner.IsStack && rectHeight > 3 ? rectHeight - 1.5 : rectHeight;
                    var rectX = _plotLeft + i * _columnWidth + margin;
                    var rectY = height - currentBottom - drawHeight;
                    var segRadius = _owner.IsStack ? Math.Min(barRadius, drawHeight / 2) : barRadius;

                    var color = Color.Parse(colColorStr);
                    var brush = new SolidColorBrush(color)
                    {
                        Opacity = hasSelection && i != selectedIndex ? UnselectedColumnOpacity : 1
                    };
                    var barRect = new Rect(rectX, rectY, colValueRectWidth, drawHeight);
                    context.DrawRectangle(brush, null, barRect, segRadius, segRadius);

                    if (i == hoverIndex)
                        hoverBarRects.Add(barRect);

                    valuesPopupList.Add(new ChartColumnInfoModel
                    {
                        Color = item.Color,
                        Name = item.Name,
                        Icon = item.Icon,
                        Text = _owner.CoverValue(value) + _owner.Unit,
                        Value = value
                    });

                    if (_owner.IsStack)
                        currentBottom += rectHeight;
                }
            }

            _columnPopupData[i] = valuesPopupList;
        }

        if (hoverBarRects.Count > 0)
        {
            var liftBrush = new SolidColorBrush(Colors.White) { Opacity = HoverBarLiftOpacity };
            foreach (var barRect in hoverBarRects)
                context.DrawRectangle(liftBrush, null, barRect, barRadius, barRadius);
        }

        // 绘制参考线与右端数值标签（独立右侧通道，虚线止于通道左缘）
        DrawReferenceLines(
            context,
            chartHeight,
            colNameBottomMargin,
            width,
            _plotLeft,
            _plotLeft + plotWidth,
            axisPadRight,
            refItems);

        if (hasSelection)
            StrokeColumnBand(context, selectedIndex, height, selectedHalo, 0, selectedStroke);
        if (hoverIndex >= 0 && hoverIndex != selectedIndex)
            StrokeColumnBand(context, hoverIndex, height, hoverHalo, 0, hoverStroke);

        // 键盘焦点环绘制在画布边界以内，避免底部/右侧被裁切
        if (_owner != null)
            FocusVisual.Draw(context, new Size(width, height), _owner);
    }

    private void FillColumnBand(DrawingContext context, int colIndex, double height, IBrush fill)
    {
        var rect = GetColumnBandRect(colIndex, height);
        if (rect == null) return;
        var radius = GetBandRadius(rect.Value);
        context.DrawRectangle(fill, null, rect.Value, radius, radius);
    }

    private void StrokeColumnBand(DrawingContext context, int colIndex, double height, IBrush halo,
        double haloWidth, IBrush line)
    {
        var rect = GetColumnBandRect(colIndex, height);
        if (rect == null) return;
        var radius = GetBandRadius(rect.Value);
        if (haloWidth > 0)
            context.DrawRectangle(null, new Pen(halo, haloWidth), rect.Value, radius, radius);
        context.DrawRectangle(null, new Pen(line, BandLineWidth), rect.Value, radius, radius);
    }

    internal SolidColorBrush? TryGetBrush(string resourceKey, double opacityScale = 1)
    {
        try
        {
            if (this.TryFindResource(resourceKey, ActualThemeVariant, out var res) && res is ISolidColorBrush brush)
                return new SolidColorBrush(brush.Color) { Opacity = Math.Min(1, brush.Opacity * opacityScale) };

            if (Application.Current is { } app
                && app.TryGetResource(resourceKey, app.ActualThemeVariant, out var appRes)
                && appRes is ISolidColorBrush appBrush)
            {
                return new SolidColorBrush(appBrush.Color) { Opacity = Math.Min(1, appBrush.Opacity * opacityScale) };
            }
        }
        catch
        {
        }

        return null;
    }

    private string ResolveThemeColorString()
    {
        try
        {
            if (this.TryFindResource("ThemeColor", ActualThemeVariant, out var res) && res != null)
            {
                var str = res.ToString();
                if (!string.IsNullOrEmpty(str)) return str;
            }

            if (Application.Current is { } app
                && app.TryGetResource("ThemeColor", app.ActualThemeVariant, out var appRes)
                && appRes != null)
            {
                var str = appRes.ToString();
                if (!string.IsNullOrEmpty(str)) return str;
            }
        }
        catch
        {
        }

        return StateData.ThemeColor;
    }

    private Rect? GetColumnBandRect(int colIndex, double height)
    {
        if (colIndex < 0 || colIndex >= _columnCount) return null;
        var w = _columnWidth - BandInset * 2;
        var h = height - BandInset * 2;
        if (w <= 0 || h <= 0) return null;
        return new Rect(_plotLeft + colIndex * _columnWidth + BandInset, BandInset, w, h);
    }

    private static double GetBandRadius(Rect rect) =>
        Math.Min(BandRadius, Math.Min(rect.Width, rect.Height) / 2);

    internal readonly record struct ReferenceLabelSlot(double LineY, double Height, int Priority);

    /// <summary>
    /// 为同一右侧纵轴的多条参考线分配互不重叠的文本 Top 坐标，
    /// 保持虚线仍在真实数值线处，仅避让文本标签本身。
    /// </summary>
    internal static double[] ResolveReferenceLabelPositions(
        IReadOnlyList<ReferenceLabelSlot> slots,
        double minY,
        double maxY,
        double minGap = 2.0)
    {
        if (slots.Count == 0) return [];

        var resolved = new double[slots.Count];
        if (maxY < minY) maxY = minY;

        var ordered = new List<(int Index, double LineY, double Height, int Priority, double Top)>(slots.Count);
        for (var i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            var maxTop = Math.Max(minY, maxY - slot.Height);
            var desiredTop = Math.Clamp(slot.LineY - slot.Height / 2, minY, maxTop);
            ordered.Add((i, slot.LineY, slot.Height, slot.Priority, desiredTop));
        }

        ordered.Sort((a, b) =>
        {
            var cmp = a.Top.CompareTo(b.Top);
            if (cmp != 0) return cmp;
            cmp = a.LineY.CompareTo(b.LineY);
            return cmp != 0 ? cmp : a.Priority.CompareTo(b.Priority);
        });

        // 自上而下推开碰撞项
        for (var i = 1; i < ordered.Count; i++)
        {
            var prev = ordered[i - 1];
            var cur = ordered[i];
            var minAllowed = prev.Top + prev.Height + minGap;
            if (cur.Top < minAllowed)
                ordered[i] = cur with { Top = minAllowed };
        }

        // 若底部溢出，从底向上回拉
        var lastIdx = ordered.Count - 1;
        var last = ordered[lastIdx];
        if (last.Top + last.Height > maxY)
        {
            ordered[lastIdx] = last with { Top = Math.Max(minY, maxY - last.Height) };
            for (var i = lastIdx - 1; i >= 0; i--)
            {
                var next = ordered[i + 1];
                var cur = ordered[i];
                var maxAllowed = next.Top - minGap - cur.Height;
                if (cur.Top > maxAllowed)
                    ordered[i] = cur with { Top = Math.Max(minY, maxAllowed) };
            }
        }

        foreach (var item in ordered)
            resolved[item.Index] = Math.Max(minY, item.Top);

        return resolved;
    }

    private void DrawReferenceLines(
        DrawingContext context,
        double chartHeight,
        double colNameBottomMargin,
        double canvasWidth,
        double plotLeft,
        double plotRight,
        double axisPadRight,
        IReadOnlyList<(string Text, double LineY, IBrush Color, int Priority)> items)
    {
        var active = new List<(FormattedText FormattedText, double LineY, IBrush Color, int Priority)>(items.Count);
        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.Text)) continue;
            active.Add((CreateFormattedText(item.Text, 12, item.Color), item.LineY, item.Color, item.Priority));
        }

        if (active.Count == 0) return;

        var slots = active.Select(a => new ReferenceLabelSlot(a.LineY, a.FormattedText.Height, a.Priority)).ToList();
        var maxY = Math.Max(chartHeight + colNameBottomMargin, chartHeight + 5);
        var labelTops = ResolveReferenceLabelPositions(slots, 0, maxY);

        var lineStartX = plotLeft + 3;
        var lineEndX = Math.Max(lineStartX, plotRight - 2);

        for (var i = 0; i < active.Count; i++)
        {
            var item = active[i];
            var labelTop = labelTops[i];
            var textX = Math.Max(lineEndX + 4, canvasWidth - axisPadRight - item.FormattedText.Width);
            context.DrawText(item.FormattedText, new Point(textX, labelTop));

            if (lineEndX > lineStartX)
            {
                var dashPen = new Pen(item.Color, 1.0, new DashStyle(new[] { 2.0, 5.0 }, 0));
                context.DrawLine(dashPen, new Point(lineStartX, item.LineY), new Point(lineEndX, item.LineY));
            }
        }
    }

    private static FormattedText CreateFormattedText(string text, double size, IBrush foreground,
        FontWeight? fontWeight = null)
    {
        return new FormattedText(
            text,
            SystemLanguage.CurrentCultureInfo ?? CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(AppTypography.CurrentFontFamily, FontStyle.Normal, fontWeight ?? FontWeight.Normal),
            size,
            foreground);
    }

    internal static double[] ComputeLinePointXPositions(
        int count,
        double plotLeft,
        double plotWidth,
        double edgePadLeft,
        double edgePadRight)
    {
        if (count <= 0) return [];

        var maxPad = Math.Max(0, plotWidth * 0.45);
        var left = plotLeft + Math.Clamp(edgePadLeft, 0, maxPad);
        var right = plotLeft + plotWidth - Math.Clamp(edgePadRight, 0, maxPad);
        if (right < left)
        {
            var mid = plotLeft + plotWidth * 0.5;
            left = mid;
            right = mid;
        }

        if (count == 1)
            return [(left + right) * 0.5];

        var result = new double[count];
        var span = right - left;
        for (var i = 0; i < count; i++)
            result[i] = left + (double)i / (count - 1) * span;
        return result;
    }

    internal static int ResolveLineHoverIndex(
        double pointerX,
        double plotLeft,
        double plotWidth,
        double lineStartX,
        double lineSpanX,
        int count)
    {
        if (count <= 0 || plotWidth <= 0 || pointerX < plotLeft || pointerX > plotLeft + plotWidth)
            return -1;
        if (count == 1 || lineSpanX <= 0)
            return 0;

        var rel = Math.Clamp((pointerX - lineStartX) / lineSpanX, 0, 1);
        return (int)Math.Round(rel * (count - 1));
    }

    private void RenderLineChart(
        DrawingContext context,
        List<ChartsDataModel> list,
        ChartsDataModel firstData,
        double[] tempValueArr,
        double maxValue,
        double width,
        double height)
    {
        var columns = firstData.Values.Length;
        var columnNames = firstData.ColumnNames;

        const double plotTop = 10.0;
        const double colNameHeight = 28.0;
        const double axisPadLeft = 12.0;
        const double axisPadRight = 4.0;
        var plotBottom = Math.Max(plotTop + 4, height - colNameHeight);
        var plotHeight = Math.Max(1, plotBottom - plotTop);

        var subTextBrush = TryGetBrush("SubTextBrush") ?? new SolidColorBrush(Color.Parse("#6E7A8A"));
        var gridBaseColor = (TryGetBrush("CardBorderBrush") as ISolidColorBrush)?.Color
                            ?? (TryGetBrush("ChartRefLineBrush") as ISolidColorBrush)?.Color
                            ?? Color.FromArgb(40, 128, 140, 160);
        var mutedDotColor = (TryGetBrush("ChartRefLineBrush") as ISolidColorBrush)?.Color ?? gridBaseColor;
        var cardBgBrush = (IBrush?)TryGetBrush("CardBgBrush") ?? Brushes.White;
        var themeColorStr = ResolveThemeColorString();
        var themeColor = Color.Parse(themeColorStr);
        var primaryColor = Color.TryParse(firstData.Color ?? themeColorStr, out var parsedPrimary)
            ? parsedPrimary
            : themeColor;
        var primaryTextBrush = new SolidColorBrush(primaryColor);

        var avg = tempValueArr.Average();
        var midY = plotTop + plotHeight * 0.5;
        var avgY = maxValue > 0
            ? plotBottom - Math.Clamp(avg / maxValue, 0, 1) * plotHeight
            : plotBottom;

        var refList = new List<(string Text, double LineY, IBrush LineBrush, IBrush TextBrush, DashStyle Dash, int Priority)>(3)
        {
            (_owner!.Maximum, plotTop, new SolidColorBrush(gridBaseColor, 0.85), subTextBrush, new DashStyle([2.0, 3.5], 0), 0),
            (_owner.Median, midY, new SolidColorBrush(gridBaseColor, 0.85), subTextBrush, new DashStyle([2.0, 3.5], 0), 2)
        };
        if (avg > 0)
        {
            refList.Add((
                _owner.CoverValue(avg),
                avgY,
                new SolidColorBrush(primaryColor, 0.58),
                primaryTextBrush,
                new DashStyle([3.0, 4.0], 0),
                1));
        }

        var activeRefs = new List<(FormattedText Text, double LineY, IBrush LineBrush, DashStyle Dash, int Priority)>(refList.Count);
        double maxAxisLabelWidth = 0;
        foreach (var r in refList)
        {
            if (string.IsNullOrEmpty(r.Text)) continue;
            var ft = CreateFormattedText(r.Text, 11.5, r.TextBrush);
            if (ft.Width > maxAxisLabelWidth) maxAxisLabelWidth = ft.Width;
            activeRefs.Add((ft, r.LineY, r.LineBrush, r.Dash, r.Priority));
        }

        _plotLeft = 2.0;
        var rightGutter = maxAxisLabelWidth > 0 ? maxAxisLabelWidth + axisPadLeft + axisPadRight : 4.0;
        _plotWidth = Math.Max(1, width - _plotLeft - rightGutter);
        _columnWidth = _plotWidth / columns;

        var colLabels = new string[columns];
        var labelWidths = new double[columns];
        double maxColLabelW = 0;
        for (var i = 0; i < columns; i++)
        {
            colLabels[i] = columnNames != null && i < columnNames.Length
                ? columnNames[i]
                : (i + _owner.NameIndexStart).ToString();
            var w = CreateFormattedText(colLabels[i], 11.5, subTextBrush).Width;
            labelWidths[i] = w;
            if (w > maxColLabelW) maxColLabelW = w;
        }

        var edgePadLeft = Math.Max(10.0, labelWidths[0] / 2 + 2);
        var edgePadRight = Math.Max(10.0, labelWidths[columns - 1] / 2 + 2);
        var xCoords = ComputeLinePointXPositions(columns, _plotLeft, _plotWidth, edgePadLeft, edgePadRight);
        _pointXCoords = xCoords;
        _lineStartX = xCoords[0];
        _lineSpanX = columns > 1 ? xCoords[columns - 1] - xCoords[0] : 0;

        var plotRight = _plotLeft + _plotWidth;
        if (activeRefs.Count > 0)
        {
            var slots = activeRefs.Select(a => new ReferenceLabelSlot(a.LineY, a.Text.Height, a.Priority)).ToList();
            var labelTops = ResolveReferenceLabelPositions(slots, 0, plotBottom + 4);
            for (var i = 0; i < activeRefs.Count; i++)
            {
                var item = activeRefs[i];
                var textX = Math.Max(plotRight + 8, width - axisPadRight - item.Text.Width);
                context.DrawText(item.Text, new Point(textX, labelTops[i]));
                if (plotRight > _plotLeft)
                {
                    var dashPen = new Pen(item.LineBrush, 1.0, item.Dash);
                    context.DrawLine(dashPen, new Point(_plotLeft, item.LineY), new Point(plotRight, item.LineY));
                }
            }
        }

        // 底边基线
        var basePen = new Pen(new SolidColorBrush(gridBaseColor, 1.0), 1.0);
        context.DrawLine(basePen, new Point(_plotLeft, plotBottom), new Point(plotRight, plotBottom));

        var hoverIndex = _hoverColumnIndex >= 0 && _hoverColumnIndex < columns ? _hoverColumnIndex : -1;
        var selectedIndex = _owner.IsCanColumnSelect ? _owner.ColumnSelectedIndex : -1;
        var hasSelection = selectedIndex >= 0 && selectedIndex < columns;

        // 预先计算各序列点坐标并绘制平滑面积与折线
        var seriesData = new List<(Point[] Points, double[] Values, Color Color, bool AllZero)>(list.Count);
        foreach (var item in list)
        {
            var seriesColor = Color.TryParse(item.Color ?? themeColorStr, out var parsed) ? parsed : primaryColor;
            var pts = new Point[columns];
            var vals = new double[columns];
            var allZero = true;

            for (var i = 0; i < columns; i++)
            {
                var raw = i < item.Values.Length ? item.Values[i] : 0;
                var v = Math.Max(0, raw);
                vals[i] = v;
                if (v > 0) allZero = false;
                var ratio = maxValue > 0 ? Math.Clamp(v / maxValue, 0, 1) : 0;
                var y = plotBottom - ratio * plotHeight;
                pts[i] = new Point(xCoords[i], y);
            }

            seriesData.Add((pts, vals, seriesColor, allZero));

            if (columns >= 2)
            {
                if (!allZero)
                {
                    var areaGeo = SparklineChart.BuildSmoothPath(pts, plotBottom);
                    var areaBrush = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(62, seriesColor.R, seriesColor.G, seriesColor.B), 0),
                            new GradientStop(Color.FromArgb(4, seriesColor.R, seriesColor.G, seriesColor.B), 1)
                        }
                    };
                    context.DrawGeometry(areaBrush, null, areaGeo);
                }

                var lineGeo = SparklineChart.BuildSmoothPath(pts, closedAreaBottom: null);
                var linePen = allZero
                    ? new Pen(new SolidColorBrush(gridBaseColor), 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round)
                    : new Pen(new SolidColorBrush(seriesColor), 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                context.DrawGeometry(null, linePen, lineGeo);
            }
        }

        // 选中垂直参考虚线
        if (hasSelection)
        {
            var selectedGuidePen = new Pen(new SolidColorBrush(primaryColor, 0.55), 1.4, new DashStyle([3.0, 3.0], 0));
            var sx = xCoords[selectedIndex];
            context.DrawLine(selectedGuidePen, new Point(sx, plotTop), new Point(sx, plotBottom));
        }

        // 悬停垂直参考虚线
        if (hoverIndex >= 0 && hoverIndex != selectedIndex)
        {
            var guidePen = new Pen(new SolidColorBrush(primaryColor, 0.35), 1.0, new DashStyle([2.0, 3.0], 0));
            var hx = xCoords[hoverIndex];
            context.DrawLine(guidePen, new Point(hx, plotTop), new Point(hx, plotBottom));
        }

        // 绘制带描边的圆点节点、选中高亮与悬停光晕
        var ringPen = new Pen(cardBgBrush, 1.5);
        var hoverRingPen = new Pen(cardBgBrush, 2.0);
        var mutedDotBrush = new SolidColorBrush(mutedDotColor);
        var nonZeroR = columns <= 12 ? 3.5 : 3.0;
        var zeroR = columns <= 12 ? 2.5 : 2.1;

        foreach (var series in seriesData)
        {
            var activeDotBrush = new SolidColorBrush(series.Color);
            var haloBrush = new SolidColorBrush(series.Color, 0.20);
            var selectedHaloBrush = new SolidColorBrush(series.Color, 0.28);
            for (var i = 0; i < columns; i++)
            {
                var dotBrush = series.Values[i] > 0 ? activeDotBrush : mutedDotBrush;
                if (i == selectedIndex)
                {
                    context.DrawEllipse(selectedHaloBrush, null, series.Points[i], 9.0, 9.0);
                    context.DrawEllipse(activeDotBrush, hoverRingPen, series.Points[i], 5.2, 5.2);
                }
                else if (i == hoverIndex)
                {
                    context.DrawEllipse(haloBrush, null, series.Points[i], 8.0, 8.0);
                    context.DrawEllipse(dotBrush, hoverRingPen, series.Points[i], 4.8, 4.8);
                }
                else
                {
                    var r = series.Values[i] > 0 ? nonZeroR : zeroR;
                    context.DrawEllipse(dotBrush, ringPen, series.Points[i], r, r);
                }
            }
        }

        // 填充每个桶的悬停弹窗数据（包含 0 值桶，确保移动鼠标时反馈连续）
        _columnPopupData.Clear();
        for (var i = 0; i < columns; i++)
        {
            var popupLabel = columnNames != null && i < columnNames.Length
                ? columnNames[i]
                : (columns == 24 && _owner.NameIndexStart == 0 ? $"{i:D2}:00" : colLabels[i]);

            var popupList = new List<ChartColumnInfoModel>(list.Count);
            if (list.Count == 1)
            {
                var val = i < list[0].Values.Length ? Math.Max(0, list[0].Values[i]) : 0;
                popupList.Add(new ChartColumnInfoModel
                {
                    Color = list[0].Color ?? themeColorStr,
                    Name = popupLabel,
                    Icon = string.Empty,
                    Text = _owner.CoverValue(val) + _owner.Unit,
                    Value = val
                });
            }
            else
            {
                foreach (var item in list)
                {
                    var val = i < item.Values.Length ? Math.Max(0, item.Values[i]) : 0;
                    popupList.Add(new ChartColumnInfoModel
                    {
                        Color = item.Color,
                        Name = item.Name,
                        Icon = item.Icon,
                        Text = _owner.CoverValue(val) + _owner.Unit,
                        Value = val
                    });
                }
            }

            _columnPopupData[i] = popupList;
        }

        // 绘制底部横轴标签（窄窗口自动抽稀并高亮当前选中/悬停项）
        var step = columns > 1 ? _lineSpanX / (columns - 1) : _plotWidth;
        var stride = step > 0 ? Math.Max(1, (int)Math.Ceiling((maxColLabelW + 6.0) / step)) : 1;

        for (var i = 0; i < columns; i++)
        {
            var isSelected = hasSelection && i == selectedIndex;
            var isHovered = i == hoverIndex;
            var isHighlighted = isSelected || isHovered;
            var shouldShow = isHighlighted || i == 0 || i == columns - 1 || i % stride == 0;
            if (!shouldShow) continue;

            if (!isHighlighted && stride > 1)
            {
                if (hasSelection)
                {
                    var minSelectedGap = (labelWidths[i] + labelWidths[selectedIndex]) * 0.5 + 4.0;
                    if (Math.Abs(xCoords[i] - xCoords[selectedIndex]) < minSelectedGap)
                        continue;
                }
                if (hoverIndex >= 0 && hoverIndex != selectedIndex)
                {
                    var minGap = (labelWidths[i] + labelWidths[hoverIndex]) * 0.5 + 4.0;
                    if (Math.Abs(xCoords[i] - xCoords[hoverIndex]) < minGap)
                        continue;
                }
            }

            var ft = CreateFormattedText(
                colLabels[i],
                11.5,
                isHighlighted ? primaryTextBrush : subTextBrush,
                isHighlighted ? FontWeight.SemiBold : FontWeight.Normal);
            var textX = Math.Clamp(xCoords[i] - ft.Width / 2, 0, Math.Max(0, width - ft.Width));
            var textY = plotBottom + 6;
            context.DrawText(ft, new Point(textX, textY));
        }

        FocusVisual.Draw(context, new Size(width, height), _owner);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AppTypography.FontChanged += OnAppFontChanged;
        ChartColorHelper.ThemeChanged += OnThemeChanged;
        if (Application.Current is { } app)
            app.ActualThemeVariantChanged += OnAppThemeVariantChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        AppTypography.FontChanged -= OnAppFontChanged;
        ChartColorHelper.ThemeChanged -= OnThemeChanged;
        if (Application.Current is { } app)
            app.ActualThemeVariantChanged -= OnAppThemeVariantChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnAppFontChanged() => InvalidateVisual();

    private void OnAppThemeVariantChanged(object? sender, EventArgs e) => OnThemeChanged();

    private void OnThemeChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            InvalidateVisual();
        else
            Dispatcher.UIThread.Post(InvalidateVisual);
    }

    private int GetColumnIndexAt(Point pos)
    {
        if (_owner?.DisplayMode == ColumnChartDisplayMode.Line)
            return ResolveLineHoverIndex(pos.X, _plotLeft, _plotWidth, _lineStartX, _lineSpanX, _columnCount);

        if (_columnCount <= 0 || _columnWidth <= 0) return -1;
        var relX = pos.X - _plotLeft;
        if (relX < 0 || relX >= _columnCount * _columnWidth) return -1;
        return (int)(relX / _columnWidth);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_owner == null) return;

        var pos = e.GetPosition(this);
        var colIndex = GetColumnIndexAt(pos);

        if (colIndex < 0 || colIndex >= _columnCount)
        {
            if (_hoverColumnIndex >= 0)
            {
                ClearHover();
                if (_owner.ColumnSelectedIndex < 0 && !_isLegendDefault)
                    RestoreDefaultLegend();
                _owner.IsShowValuesPopup = false;
            }
            return;
        }

        var hasData = _columnPopupData.TryGetValue(colIndex, out var valuesPopupList) && valuesPopupList.Count > 0;

        if (colIndex != _hoverColumnIndex)
        {
            ClearHover();
            _hoverColumnIndex = colIndex;
            InvalidateVisual();

            if (hasData)
            {
                var popupList = new List<ChartColumnInfoModel>(valuesPopupList);
                if (popupList.Count > 1)
                {
                    var total = popupList.Sum(x => x.Value);
                    if (total > 0)
                    {
                        var totalName = Application.Current?.FindResource("Total") as string ?? "Total";
                        popupList.Add(new ChartColumnInfoModel
                        {
                            Name = totalName,
                            Text = _owner.CoverValue(total) + _owner.Unit
                        });
                    }
                }
                _owner.ColumnValuesInfoList = popupList;

                var colCenterX = _owner.DisplayMode == ColumnChartDisplayMode.Line
                                 && _pointXCoords != null
                                 && colIndex < _pointXCoords.Length
                    ? _pointXCoords[colIndex]
                    : _plotLeft + colIndex * _columnWidth + _columnWidth / 2;
                var canvasCenterX = Bounds.Width / 2;
                _owner.ValuesPopupHorizontalOffset = colCenterX - canvasCenterX;
                _owner.ValuesPopupPlacementTarget = this;

                if (!_owner.IsShowValuesPopup)
                    _owner.IsShowValuesPopup = true;

                if (_owner.ColumnSelectedIndex < 0)
                    UpdateLegendForColumn(colIndex);
            }
            else
            {
                _owner.IsShowValuesPopup = false;
                // 只在图例不是默认状态时才恢复，避免重复更新
                if (_owner.ColumnSelectedIndex < 0 && !_isLegendDefault)
                    RestoreDefaultLegend();
            }
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ClearHover();
        if (_owner != null)
        {
            _owner.IsShowValuesPopup = false;
            if (_owner.ColumnSelectedIndex < 0 && !_isLegendDefault)
                RestoreDefaultLegend();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_owner == null) return;

        var pos = e.GetPosition(this);
        var colIndex = GetColumnIndexAt(pos);

        if (colIndex >= 0 && colIndex < _columnCount && _owner.IsCanColumnSelect)
        {
            if (_owner.ColumnSelectedIndex == colIndex)
            {
                _owner.ColumnSelectedIndex = -1;
                RestoreDefaultLegend();
            }
            else
            {
                _owner.ColumnSelectedIndex = colIndex;
                UpdateLegendForColumn(colIndex);
            }
        }
        else if ((colIndex < 0 || colIndex >= _columnCount) && _owner.IsCanColumnSelect)
        {
            _owner.ColumnSelectedIndex = -1;
            RestoreDefaultLegend();
        }
    }

    private void UpdateLegendForColumn(int colIndex)
    {
        if (_owner == null) return;
        var list = _owner.Data?.ToList();
        if (list == null || list.Count == 0) return;
        _owner.ColumnInfoList = _owner.BuildLegend(list, colIndex);
        _isLegendDefault = false;
    }

    private void RestoreDefaultLegend()
    {
        _owner?.UpdateComputedValues();
        _isLegendDefault = true;
    }

    internal void ClearHover()
    {
        if (_hoverColumnIndex >= 0)
        {
            _hoverColumnIndex = -1;
            InvalidateVisual();
        }
    }
}
