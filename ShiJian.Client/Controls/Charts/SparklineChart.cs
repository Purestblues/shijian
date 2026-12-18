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

    static SparklineChart()
    {
        AffectsRender<SparklineChart>(
            ValuesProperty,
            LabelsProperty,
            StrokeHexProperty,
            TrackBrushProperty,
            DotCenterBrushProperty);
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

        var gridColor = (TrackBrush as ISolidColorBrush)?.Color ?? Color.FromArgb(40, 128, 140, 160);
        var dashedPen = new Pen(new SolidColorBrush(gridColor, 0.55), 1, new DashStyle([2, 3], 0));
        var basePen = new Pen(new SolidColorBrush(gridColor, 0.8), 1);

        context.DrawLine(dashedPen, new Point(padX, padTop), new Point(width - padX, padTop));
        context.DrawLine(dashedPen, new Point(padX, padTop + plotH * 0.5), new Point(width - padX, padTop + plotH * 0.5));
        context.DrawLine(basePen, new Point(padX, padTop + plotH), new Point(width - padX, padTop + plotH));

        var values = Values;
        if (values == null || values.Count == 0) return;

        var count = values.Count;
        double maxVal = 0;
        var allZero = true;
        for (var i = 0; i < count; i++)
        {
            var v = Math.Max(0, values[i]);
            if (v > 0) allZero = false;
            if (v > maxVal) maxVal = v;
        }
        if (maxVal < 60) maxVal = 60; // 至少 1 分钟量程，避免极小波动放大

        var strokeColor = Color.TryParse(StrokeHex, out var c) ? c : Color.Parse("#5E81AC");
        var effectiveColor = allZero ? gridColor : strokeColor;
        var dotFillCenter = DotCenterBrush ?? Brushes.White;

        var pts = new Point[count];
        for (var i = 0; i < count; i++)
        {
            var x = count == 1 ? padX + plotW * 0.5 : padX + (double)i / (count - 1) * plotW;
            var ratio = Math.Clamp(Math.Max(0, values[i]) / maxVal, 0, 1);
            var y = padTop + plotH - ratio * plotH;
            pts[i] = new Point(x, y);
        }

        if (count >= 2)
        {
            var lineGeo = BuildSmoothPath(pts, closedAreaBottom: null);
            var areaGeo = BuildSmoothPath(pts, padTop + plotH);

            if (!allZero)
            {
                var areaBrush = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(62, strokeColor.R, strokeColor.G, strokeColor.B), 0),
                        new GradientStop(Color.FromArgb(4, strokeColor.R, strokeColor.G, strokeColor.B), 1)
                    }
                };
                context.DrawGeometry(areaBrush, null, areaGeo);
            }

            var linePen = new Pen(new SolidColorBrush(effectiveColor), allZero ? 1.5 : 2.1, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            context.DrawGeometry(null, linePen, lineGeo);
        }

        var mutedDotBrush = new SolidColorBrush(gridColor);
        var activeDotBrush = new SolidColorBrush(strokeColor);
        var ringPen = new Pen(dotFillCenter, 1.4);

        for (var i = 0; i < count; i++)
        {
            var v = values[i];
            var isHovered = i == _hoverIndex;
            var isLast = i == count - 1;
            var r = isHovered ? 4.4 : (isLast ? 3.2 : 2.3);
            var brush = v > 0 ? activeDotBrush : mutedDotBrush;
            context.DrawEllipse(brush, ringPen, pts[i], r, r);
        }
    }

    private static StreamGeometry BuildSmoothPath(Point[] pts, double? closedAreaBottom)
    {
        var geo = new StreamGeometry();
        using var ctx = geo.Open();
        ctx.BeginFigure(pts[0], closedAreaBottom.HasValue);

        for (var i = 1; i < pts.Length; i++)
        {
            var p0 = pts[i - 1];
            var p1 = pts[i];
            var mx = (p0.X + p1.X) * 0.5;
            ctx.CubicBezierTo(new Point(mx, p0.Y), new Point(mx, p1.Y), p1);
        }

        if (closedAreaBottom is { } bottomY)
        {
            ctx.LineTo(new Point(pts[^1].X, bottomY));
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
