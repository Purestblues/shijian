using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Image;

namespace ShiJian.Client.Controls.Base;

/// <summary>
/// 轻量分类标签展示组件（只展示归属，不带下拉框）。
/// 内置 SVG 图标直接吃校准后的分类主题色并隐藏冗余色块；
/// 自定义图片保留原色并旁挂极小色点；无图标回退圆点。
/// </summary>
public partial class CategoryTagBadge : UserControl
{
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<CategoryTagBadge, string>(nameof(Label), string.Empty);

    public static readonly StyledProperty<string> ColorHexProperty =
        AvaloniaProperty.Register<CategoryTagBadge, string>(nameof(ColorHex), "#8A8A8A");

    public static readonly StyledProperty<string?> IconFileProperty =
        AvaloniaProperty.Register<CategoryTagBadge, string?>(nameof(IconFile));

    public static readonly StyledProperty<bool> UseTintedIconProperty =
        AvaloniaProperty.Register<CategoryTagBadge, bool>(nameof(UseTintedIcon), true);

    public CategoryTagBadge()
    {
        InitializeComponent();
        SyncVisuals();
    }

    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string ColorHex
    {
        get => GetValue(ColorHexProperty);
        set => SetValue(ColorHexProperty, value);
    }

    public string? IconFile
    {
        get => GetValue(IconFileProperty);
        set => SetValue(IconFileProperty, value);
    }

    /// <summary>内置 SVG 图标是否直接吃分类主题色并隐藏冗余色块</summary>
    public bool UseTintedIcon
    {
        get => GetValue(UseTintedIconProperty);
        set => SetValue(UseTintedIconProperty, value);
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
        if (change.Property == LabelProperty
            || change.Property == ColorHexProperty
            || change.Property == IconFileProperty
            || change.Property == UseTintedIconProperty)
        {
            SyncVisuals();
        }
    }

    private void SyncVisuals()
    {
        if (CategoryLabel == null || ColorSwatch == null || CategoryIcon == null) return;

        CategoryLabel.Text = Label ?? string.Empty;

        var brush = CategoryIndicator.ResolveCategoryBrush(ColorHex);
        var hasIcon = !string.IsNullOrWhiteSpace(IconFile);
        var isSvg = hasIcon && CategoryIconCatalog.IsSvgIcon(IconFile);

        if (UseTintedIcon && isSvg)
        {
            ColorSwatch.IsVisible = false;
            CategoryIcon.IsVisible = true;
            CategoryIcon.URL = IconFile!;
            CategoryIcon.Foreground = brush;
            return;
        }

        if (hasIcon)
        {
            ColorSwatch.IsVisible = true;
            ColorSwatch.Width = 6;
            ColorSwatch.Height = 6;
            ColorSwatch.CornerRadius = new CornerRadius(3);
            ColorSwatch.Background = brush;

            CategoryIcon.IsVisible = true;
            CategoryIcon.URL = IconFile!;
            CategoryIcon.ClearValue(ForegroundProperty);
            return;
        }

        CategoryIcon.IsVisible = false;
        ColorSwatch.IsVisible = true;
        ColorSwatch.Width = 7;
        ColorSwatch.Height = 7;
        ColorSwatch.CornerRadius = new CornerRadius(3.5);
        ColorSwatch.Background = brush;
    }
}
