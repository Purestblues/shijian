using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Librarys;

namespace ShiJian.Client.Controls.Charts;

/// <summary>
/// 矩形树图控件：按实际时长比例铺满空间，支持悬停提示、单击联动与双击进入详情。
/// </summary>
public class TreemapChart : Control
{
    public static readonly StyledProperty<IEnumerable<TreemapItem>?> ItemsProperty =
        AvaloniaProperty.Register<TreemapChart, IEnumerable<TreemapItem>?>(nameof(Items));

    public static readonly StyledProperty<string?> SelectedKeyProperty =
        AvaloniaProperty.Register<TreemapChart, string?>(nameof(SelectedKey),
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsLoadingProperty =
        AvaloniaProperty.Register<TreemapChart, bool>(nameof(IsLoading));

    public static readonly StyledProperty<string?> EmptyTextProperty =
        AvaloniaProperty.Register<TreemapChart, string?>(nameof(EmptyText));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<TreemapChart, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> TextBrushProperty =
        AvaloniaProperty.Register<TreemapChart, IBrush?>(nameof(TextBrush));

    public static readonly StyledProperty<IBrush?> MutedTextBrushProperty =
        AvaloniaProperty.Register<TreemapChart, IBrush?>(nameof(MutedTextBrush));

    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<TreemapChart, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<ICommand?> TileClickCommandProperty =
        AvaloniaProperty.Register<TreemapChart, ICommand?>(nameof(TileClickCommand));

    public static readonly StyledProperty<ICommand?> DoubleClickCommandProperty =
        AvaloniaProperty.Register<TreemapChart, ICommand?>(nameof(DoubleClickCommand));

    private const double TileInset = 1.5;
    private const double TileCornerRadius = 6;

    private readonly Dictionary<string, SolidColorBrush> _brushCache = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<TreemapRect> _rects = [];
    private TreemapItem? _hoveredItem;
    private string? _lastTooltipKey;

    static TreemapChart()
    {
        AffectsRender<TreemapChart>(
            ItemsProperty,
            SelectedKeyProperty,
            IsLoadingProperty,
            EmptyTextProperty,
            AccentBrushProperty,
            TextBrushProperty,
            MutedTextBrushProperty,
            TrackBrushProperty);
    }

    public TreemapChart()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        Focusable = true;
        IsTabStop = true;
    }

    public IEnumerable<TreemapItem>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public string? SelectedKey
    {
        get => GetValue(SelectedKeyProperty);
        set => SetValue(SelectedKeyProperty, value);
    }

    public bool IsLoading
    {
        get => GetValue(IsLoadingProperty);
        set => SetValue(IsLoadingProperty, value);
    }

    public string? EmptyText
    {
        get => GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public IBrush? TextBrush
    {
        get => GetValue(TextBrushProperty);
        set => SetValue(TextBrushProperty, value);
    }

    public IBrush? MutedTextBrush
    {
        get => GetValue(MutedTextBrushProperty);
        set => SetValue(MutedTextBrushProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public ICommand? TileClickCommand
    {
        get => GetValue(TileClickCommandProperty);
        set => SetValue(TileClickCommandProperty, value);
    }

    public ICommand? DoubleClickCommand
    {
        get => GetValue(DoubleClickCommandProperty);
        set => SetValue(DoubleClickCommandProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsProperty)
        {
            _brushCache.Clear();
            _hoveredItem = null;
            _lastTooltipKey = null;
            ToolTip.SetTip(this, null);
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0) return;

        var items = MaterializeItems();
        if (items.Count == 0)
        {
            _rects = [];
            if (IsLoading)
                DrawLoadingSkeleton(context, width, height);
            else
                DrawEmpty(context, width, height);
            return;
        }

        _rects = TreemapLayout.ComputeSquarified(items, new Rect(0, 0, width, height));
        var selectedKey = SelectedKey;
        var hasSelection = !string.IsNullOrEmpty(selectedKey);
        var hoverBrush = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
        var dimBrush = new SolidColorBrush(Color.FromArgb(72, 22, 25, 32));
        var innerWhitePen = new Pen(Brushes.White, 2);
        var outerAccentPen = new Pen(AccentBrush ?? new SolidColorBrush(Color.Parse("#4C76E0")), 2);

        for (var i = 0; i < _rects.Count; i++)
        {
            var rect = _rects[i];
            var box = rect.Bounds.Deflate(TileInset);
            if (box.Width <= 1 || box.Height <= 1) continue;

            var tile = rect.Item;
            var fill = GetTileBrush(tile.Color);
            var rrect = new RoundedRect(box, TileCornerRadius);
            context.DrawRectangle(fill, null, rrect);

            var isSelected = hasSelection && string.Equals(tile.Key, selectedKey, StringComparison.Ordinal);
            var isHovered = ReferenceEquals(_hoveredItem, tile);

            if (isHovered && !isSelected)
                context.DrawRectangle(hoverBrush, null, rrect);

            if (hasSelection && !isSelected)
                context.DrawRectangle(dimBrush, null, rrect);

            DrawTileLabels(context, tile, box, fill.Color);

            if (isSelected)
            {
                context.DrawRectangle(null, innerWhitePen, new RoundedRect(box.Deflate(1.5), Math.Max(2, TileCornerRadius - 1.5)));
                context.DrawRectangle(null, outerAccentPen, new RoundedRect(box, TileCornerRadius));
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var hit = HitTestTile(e.GetPosition(this));
        if (!ReferenceEquals(hit, _hoveredItem))
        {
            _hoveredItem = hit;
            UpdateTooltip(hit);
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoveredItem != null)
        {
            _hoveredItem = null;
            _lastTooltipKey = null;
            ToolTip.SetTip(this, null);
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        var hit = HitTestTile(e.GetPosition(this));
        if (hit == null) return;

        if (e.ClickCount >= 2)
        {
            if (DoubleClickCommand?.CanExecute(hit) == true)
                DoubleClickCommand.Execute(hit);
            e.Handled = true;
            return;
        }

        var nextKey = string.Equals(SelectedKey, hit.Key, StringComparison.Ordinal) ? null : hit.Key;
        SelectedKey = nextKey;
        var param = nextKey == null ? null : hit;
        if (TileClickCommand?.CanExecute(param) == true)
            TileClickCommand.Execute(param);
        e.Handled = true;
    }

    private TreemapItem? HitTestTile(Point point)
    {
        for (var i = 0; i < _rects.Count; i++)
        {
            if (_rects[i].Bounds.Contains(point))
                return _rects[i].Item;
        }
        return null;
    }

    private void UpdateTooltip(TreemapItem? item)
    {
        if (item == null)
        {
            _lastTooltipKey = null;
            ToolTip.SetTip(this, null);
            return;
        }

        if (string.Equals(_lastTooltipKey, item.Key, StringComparison.Ordinal)) return;
        _lastTooltipKey = item.Key;

        var meta = string.IsNullOrEmpty(item.CategoryName)
            ? $"{item.DurationText} · {item.ShareText}"
            : $"{item.CategoryName} · {item.DurationText} ({item.ShareText})";

        var hint = ResourceStrings.TreemapHint;
        var tip = string.IsNullOrEmpty(hint) ? $"{item.Name}\n{meta}" : $"{item.Name}\n{meta}\n{hint}";
        ToolTip.SetTip(this, tip);
    }

    private List<TreemapItem> MaterializeItems()
    {
        var list = new List<TreemapItem>();
        if (Items == null) return list;
        foreach (var item in Items)
        {
            if (item != null && item.Value > 0)
                list.Add(item);
        }
        return list;
    }

    private SolidColorBrush GetTileBrush(string? hex)
    {
        var key = string.IsNullOrWhiteSpace(hex) ? "#4C76E0" : hex;
        if (_brushCache.TryGetValue(key, out var cached)) return cached;

        var parsed = Color.TryParse(key, out var p) ? p : Color.Parse("#4C76E0");
        var isDark = ChartColorHelper.RelativeLuminance(ChartColorHelper.BackgroundColor) < 0.5;
        var tempered = ChartColorHelper.TemperForNord(parsed, isDark);
        var brush = new SolidColorBrush(tempered);
        _brushCache[key] = brush;
        return brush;
    }

    private static void DrawTileLabels(DrawingContext context, TreemapItem tile, Rect box, Color fillColor)
    {
        if (box.Width < 52 || box.Height < 28) return;

        var useDarkText = RelativeLuminance(fillColor) > 0.56;
        var primaryColor = useDarkText ? Color.Parse("#242B38") : Colors.White;
        var secondaryColor = useDarkText ? Color.FromArgb(210, 36, 43, 56) : Color.FromArgb(230, 255, 255, 255);

        var padX = 10d;
        var padY = 8d;
        var maxTextWidth = Math.Max(10, box.Width - padX * 2);

        var nameTypeface = new Typeface(AppTypography.CurrentFontFamily, FontStyle.Normal, FontWeight.SemiBold);
        var nameFt = new FormattedText(
            tile.Name,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            nameTypeface,
            12.5,
            new SolidColorBrush(primaryColor))
        {
            MaxTextWidth = maxTextWidth,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis
        };

        context.DrawText(nameFt, new Point(box.X + padX, box.Y + padY));

        if (box.Width >= 68 && box.Height >= 46)
        {
            var meta = string.IsNullOrEmpty(tile.ShareText)
                ? tile.DurationText
                : $"{tile.DurationText} · {tile.ShareText}";
            var metaTypeface = new Typeface(AppTypography.CurrentFontFamily, FontStyle.Normal, FontWeight.Normal);
            var metaFt = new FormattedText(
                meta,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                metaTypeface,
                11,
                new SolidColorBrush(secondaryColor))
            {
                MaxTextWidth = maxTextWidth,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };

            var metaY = box.Bottom - padY - metaFt.Height;
            if (metaY > box.Y + padY + nameFt.Height + 2)
                context.DrawText(metaFt, new Point(box.X + padX, metaY));
        }
    }

    private static double RelativeLuminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255d;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private void DrawLoadingSkeleton(DrawingContext context, double width, double height)
    {
        var skeletonBrush = TrackBrush ?? new SolidColorBrush(Color.FromArgb(40, 128, 128, 128));
        var leftW = width * 0.52;
        var rightW = width - leftW;
        context.DrawRectangle(skeletonBrush, null, new RoundedRect(new Rect(0, 0, leftW, height * 0.58).Deflate(TileInset), TileCornerRadius));
        context.DrawRectangle(skeletonBrush, null, new RoundedRect(new Rect(0, height * 0.58, leftW, height * 0.42).Deflate(TileInset), TileCornerRadius));
        context.DrawRectangle(skeletonBrush, null, new RoundedRect(new Rect(leftW, 0, rightW, height * 0.42).Deflate(TileInset), TileCornerRadius));
        context.DrawRectangle(skeletonBrush, null, new RoundedRect(new Rect(leftW, height * 0.42, rightW, height * 0.58).Deflate(TileInset), TileCornerRadius));
    }

    private void DrawEmpty(DrawingContext context, double width, double height)
    {
        var text = string.IsNullOrEmpty(EmptyText) ? ResourceStrings.NoData : EmptyText;
        if (string.IsNullOrEmpty(text)) return;

        var brush = MutedTextBrush ?? TextBrush ?? Brushes.Gray;
        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(AppTypography.CurrentFontFamily),
            12,
            brush);

        context.DrawText(ft, new Point((width - ft.Width) / 2, (height - ft.Height) / 2));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AppTypography.FontChanged += OnAppFontChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        AppTypography.FontChanged -= OnAppFontChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnAppFontChanged() => InvalidateVisual();
}
