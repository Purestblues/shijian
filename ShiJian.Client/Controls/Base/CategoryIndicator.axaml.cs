using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Image;

namespace ShiJian.Client.Controls.Base;

/// <summary>
/// 全站统一的分类视觉指示器：
/// 1. 内置 SVG 图标：直接以校准后的分类主题色渲染图标，不重复显示圆点/方块；
/// 2. 自定义位图图标：保留原图色彩，仅在旁侧保留极小色点指示分类色；
/// 3. 无图标：显示标准分类圆点。
/// </summary>
public partial class CategoryIndicator : UserControl
{
    public static readonly StyledProperty<string?> IconFileProperty =
        AvaloniaProperty.Register<CategoryIndicator, string?>(nameof(IconFile));

    public static readonly StyledProperty<string?> ColorHexProperty =
        AvaloniaProperty.Register<CategoryIndicator, string?>(nameof(ColorHex), "#8A8A8A");

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<CategoryIndicator, double>(nameof(IconSize), 14);

    public static readonly StyledProperty<double> DotSizeProperty =
        AvaloniaProperty.Register<CategoryIndicator, double>(nameof(DotSize), 7);

    public CategoryIndicator()
    {
        InitializeComponent();
        SyncVisuals();
    }

    public string? IconFile
    {
        get => GetValue(IconFileProperty);
        set => SetValue(IconFileProperty, value);
    }

    public string? ColorHex
    {
        get => GetValue(ColorHexProperty);
        set => SetValue(ColorHexProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public double DotSize
    {
        get => GetValue(DotSizeProperty);
        set => SetValue(DotSizeProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ChartColorHelper.ThemeChanged += OnThemeChanged;
        SyncVisuals();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ChartColorHelper.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            SyncVisuals();
        else
            Dispatcher.UIThread.Post(SyncVisuals);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IconFileProperty
            || change.Property == ColorHexProperty
            || change.Property == IconSizeProperty
            || change.Property == DotSizeProperty)
        {
            SyncVisuals();
        }
    }

    private void SyncVisuals()
    {
        if (ColorDot == null || CategoryIcon == null) return;

        var brush = ResolveCategoryBrush(ColorHex);
        var hasIcon = !string.IsNullOrWhiteSpace(IconFile);
        var isSvg = hasIcon && CategoryIconCatalog.IsSvgIcon(IconFile);
        var iconSize = Math.Max(8, IconSize);
        var dotSize = Math.Max(4, DotSize);

        if (isSvg)
        {
            ColorDot.IsVisible = false;
            CategoryIcon.IsVisible = true;
            CategoryIcon.Width = iconSize;
            CategoryIcon.Height = iconSize;
            CategoryIcon.DecodeWidth = (int)Math.Ceiling(iconSize);
            CategoryIcon.URL = IconFile!;
            CategoryIcon.Foreground = brush;
            return;
        }

        if (hasIcon)
        {
            var miniDot = Math.Max(5, dotSize - 2);
            ColorDot.IsVisible = true;
            ColorDot.Width = miniDot;
            ColorDot.Height = miniDot;
            ColorDot.CornerRadius = new CornerRadius(miniDot / 2);
            ColorDot.Background = brush;

            CategoryIcon.IsVisible = true;
            CategoryIcon.Width = iconSize;
            CategoryIcon.Height = iconSize;
            CategoryIcon.DecodeWidth = (int)Math.Ceiling(iconSize);
            CategoryIcon.URL = IconFile!;
            CategoryIcon.ClearValue(ForegroundProperty);
            return;
        }

        CategoryIcon.IsVisible = false;
        ColorDot.IsVisible = true;
        ColorDot.Width = dotSize;
        ColorDot.Height = dotSize;
        ColorDot.CornerRadius = new CornerRadius(dotSize / 2);
        ColorDot.Background = brush;
    }

    internal static IBrush ResolveCategoryBrush(string? rawHex)
    {
        if (!string.IsNullOrWhiteSpace(rawHex) && Color.TryParse(rawHex, out _))
        {
            var resolved = ChartColorHelper.Resolve(rawHex, isSystem: false);
            if (Color.TryParse(resolved, out var parsed))
                return new SolidColorBrush(parsed);
        }

        return new SolidColorBrush(Color.Parse("#8A8A8A"));
    }

    /// <summary>
    /// 创建带着色分类图标的菜单项 Header（避免与 Radio 选中圆点列冲突）。
    /// </summary>
    public static Control CreateMenuHeader(string name, string? iconFile, string? colorHex, double iconSize = 14, double dotSize = 7)
    {
        var panel = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };

        var indicatorHost = new Border
        {
            MinWidth = Math.Max(16, iconSize),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Child = new CategoryIndicator
            {
                IconFile = iconFile,
                ColorHex = string.IsNullOrWhiteSpace(colorHex) ? "#8A8A8A" : colorHex,
                IconSize = iconSize,
                DotSize = dotSize,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            }
        };

        panel.Children.Add(indicatorHost);
        panel.Children.Add(new TextBlock
        {
            Text = name,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        });
        return panel;
    }
}
