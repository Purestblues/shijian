using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ShiJian.Client.Shared.Librarys;

namespace ShiJian.Client.Controls.Charts;

/// <summary>
/// 轻量级过去 7 天（或多桶）平滑折线图控件，自绘几何路径与垂直面积渐变，
/// 悬停时显示对应日期与时长提示，颜色通过 <see cref="StrokeHex"/> 由语义色解析口注入。
/// </summary>
public class SparklineChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty =
        AvaloniaProperty.Register<SparklineChart, IReadOnlyList<double>?>(nameof(Values));

    public static readonly StyledProperty<IReadOnlyList<string>?> LabelsProperty =
        AvaloniaProperty.Register<SparklineChart, IReadOnlyList<string>?>(nameof(Labels));

    public static readonly StyledProperty<string?> StrokeHexProperty =
        AvaloniaProperty.Register<SparklineChart, string?>(nameof(StrokeHex), "#5E81AC");

    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<SparklineChart, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<IBrush?> DotCenterBrushProperty =
        AvaloniaProperty.Register<SparklineChart, IBrush?>(nameof(DotCenterBrush));

    private int _hoverIndex = -1;

    // 几何与画刷缓存：悬停移动等轻重绘路径零对象分配
    private bool _geometryDirty = true;
    private bool _brushesDirty = true;
    private double _cachedWidth = -1;
    private double _cachedHeight = -1;
    private bool _cachedAllZero = true;
    private Point[]? _cachedPoints;
    private double[]? _cachedValuesSnapshot;
    private StreamGeometry? _cachedLineGeo;
    private StreamGeometry? _cachedAreaGeo;

    private static readonly DashStyle GridDashStyle = new([2, 3], 0);
    private static readonly Color DefaultGridColor = Color.FromArgb(40, 128, 140, 160);
    private static readonly Color DefaultStrokeColor = Color.Parse("#5E81AC");

    private Pen? _dashedPen;
    private Pen? _basePen;
    private Pen? _activeLinePen;
    private Pen? _zeroLinePen;
    private Pen? _ringPen;
    private SolidColorBrush? _mutedDotBrush;
    private SolidColorBrush? _activeDotBrush;
    private LinearGradientBrush? _areaBrush;

    static SparklineChart()
    {
        AffectsRender<SparklineChart>(
            ValuesProperty,
            LabelsProperty,
            StrokeHexProperty,
            TrackBrushProperty,
            DotCenterBrushProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValuesProperty)
        {
            _geometryDirty = true;
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                ToolTip.SetTip(this, null);
            }
            else if (ToolTip.GetTip(this) != null)
            {
                ToolTip.SetTip(this, null);
            }
        }
        else if (change.Property == StrokeHexProperty
                 || change.Property == TrackBrushProperty
                 || change.Property == DotCenterBrushProperty)
        {
            _brushesDirty = true;
        }
    }

    public IReadOnlyList<double>? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IReadOnlyList<string>? Labels
    {
        get => GetValue(LabelsProperty);
        set => SetValue(LabelsProperty, value);
    }

    public string? StrokeHex
    {
        get => GetValue(StrokeHexProperty);
        set => SetValue(StrokeHexProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public IBrush? DotCenterBrush
    {
        get => GetValue(DotCenterBrushProperty);
        set => SetValue(DotCenterBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 12 || height <= 12) return;

        const double padX = 6;
        const double padTop = 7;
        const double padBottom = 6;
        var plotW = width - padX * 2;
        var plotH = height - padTop - padBottom;
        if (plotW <= 4 || plotH <= 4) return;

        EnsureBrushes();

        context.DrawLine(_dashedPen!, new Point(padX, padTop), new Point(width - padX, padTop));
        context.DrawLine(_dashedPen!, new Point(padX, padTop + plotH * 0.5), new Point(width - padX, padTop + plotH * 0.5));
        context.DrawLine(_basePen!, new Point(padX, padTop + plotH), new Point(width - padX, padTop + plotH));

        var values = Values;
        if (values == null || values.Count == 0) return;

        EnsureGeometry(values, width, height, padX, padTop, plotW, plotH);

        var pts = _cachedPoints;
        var vals = _cachedValuesSnapshot;
        if (pts == null || vals == null || pts.Length == 0) return;

        var count = pts.Length;
        if (count >= 2 && _cachedLineGeo != null)
        {
            if (!_cachedAllZero && _cachedAreaGeo != null && _areaBrush != null)
                context.DrawGeometry(_areaBrush, null, _cachedAreaGeo);

            var linePen = _cachedAllZero ? _zeroLinePen! : _activeLinePen!;
            context.DrawGeometry(null, linePen, _cachedLineGeo);
        }

        var mutedDotBrush = _mutedDotBrush!;
        var activeDotBrush = _activeDotBrush!;
        var ringPen = _ringPen!;

        for (var i = 0; i < count; i++)
        {
            var isHovered = i == _hoverIndex;
            var isLast = i == count - 1;
            var r = isHovered ? 4.4 : (isLast ? 3.2 : 2.3);
            var brush = vals[i] > 0 ? activeDotBrush : mutedDotBrush;
            context.DrawEllipse(brush, ringPen, pts[i], r, r);
        }
    }

    private void EnsureBrushes()
    {
        if (!_brushesDirty && _dashedPen != null) return;

        var gridColor = (TrackBrush as ISolidColorBrush)?.Color ?? DefaultGridColor;
        var strokeColor = Color.TryParse(StrokeHex, out var c) ? c : DefaultStrokeColor;
        var dotFillCenter = DotCenterBrush ?? Brushes.White;

        _dashedPen = new Pen(new SolidColorBrush(gridColor, 0.55), 1, GridDashStyle);
        _basePen = new Pen(new SolidColorBrush(gridColor, 0.8), 1);
        _activeLinePen = new Pen(new SolidColorBrush(strokeColor), 2.1, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        _zeroLinePen = new Pen(new SolidColorBrush(gridColor), 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        _ringPen = new Pen(dotFillCenter, 1.4);
        _mutedDotBrush = new SolidColorBrush(gridColor);
        _activeDotBrush = new SolidColorBrush(strokeColor);
        _areaBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(62, strokeColor.R, strokeColor.G, strokeColor.B), 0),
                new GradientStop(Color.FromArgb(4, strokeColor.R, strokeColor.G, strokeColor.B), 1)
            }
        };

        _brushesDirty = false;
    }

    private void EnsureGeometry(
        IReadOnlyList<double> values,
        double width,
        double height,
        double padX,
        double padTop,
        double plotW,
        double plotH)
    {
        if (!_geometryDirty
            && Math.Abs(_cachedWidth - width) < 0.01
            && Math.Abs(_cachedHeight - height) < 0.01
            && _cachedPoints != null
            && _cachedPoints.Length == values.Count)
        {
            return;
        }

        var count = values.Count;
        double maxVal = 0;
        var allZero = true;
        var snapshot = new double[count];
        for (var i = 0; i < count; i++)
        {
            var raw = values[i];
            snapshot[i] = raw;
            var v = Math.Max(0, raw);
            if (v > 0) allZero = false;
            if (v > maxVal) maxVal = v;
        }
        if (maxVal < 60) maxVal = 60; // 至少 1 分钟量程，避免极小波动放大

        var pts = new Point[count];
        for (var i = 0; i < count; i++)
        {
            var x = count == 1 ? padX + plotW * 0.5 : padX + (double)i / (count - 1) * plotW;
            var ratio = Math.Clamp(Math.Max(0, snapshot[i]) / maxVal, 0, 1);
            var y = padTop + plotH - ratio * plotH;
            pts[i] = new Point(x, y);
        }

        _cachedPoints = pts;
        _cachedValuesSnapshot = snapshot;
        _cachedAllZero = allZero;
        _cachedWidth = width;
        _cachedHeight = height;

        if (count >= 2)
        {
            _cachedLineGeo = BuildSmoothPath(pts, closedAreaBottom: null);
            _cachedAreaGeo = allZero ? null : BuildSmoothPath(pts, padTop + plotH);
        }
        else
        {
            _cachedLineGeo = null;
            _cachedAreaGeo = null;
        }

        _geometryDirty = false;
    }

    internal static StreamGeometry BuildSmoothPath(IReadOnlyList<Point> pts, double? closedAreaBottom)
    {
        var geo = new StreamGeometry();
        using var ctx = geo.Open();
        ctx.BeginFigure(pts[0], closedAreaBottom.HasValue);

        for (var i = 1; i < pts.Count; i++)
        {
            var p0 = pts[i - 1];
            var p1 = pts[i];
            var mx = (p0.X + p1.X) * 0.5;
            ctx.CubicBezierTo(new Point(mx, p0.Y), new Point(mx, p1.Y), p1);
        }

        if (closedAreaBottom is { } bottomY)
        {
            ctx.LineTo(new Point(pts[pts.Count - 1].X, bottomY));
            ctx.LineTo(new Point(pts[0].X, bottomY));
            ctx.EndFigure(true);
        }
        else
        {
            ctx.EndFigure(false);
        }

        return geo;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var values = Values;
        if (values == null || values.Count == 0 || Bounds.Width <= 12) return;

        const double padX = 6;
        var plotW = Bounds.Width - padX * 2;
        if (plotW <= 4) return;

        var pos = e.GetPosition(this);
        var rel = Math.Clamp((pos.X - padX) / plotW, 0, 1);
        var idx = values.Count == 1 ? 0 : (int)Math.Round(rel * (values.Count - 1));
        if (idx != _hoverIndex)
        {
            _hoverIndex = idx;
            InvalidateVisual();

            var label = Labels != null && idx < Labels.Count ? Labels[idx] : $"D-{values.Count - 1 - idx}";
            var secs = (int)Math.Round(Math.Max(0, values[idx]));
            ToolTip.SetTip(this, $"{label} · {(secs > 0 ? Time.ToString(secs) : "0s")}");
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            ToolTip.SetTip(this, null);
            InvalidateVisual();
        }
    }
}
