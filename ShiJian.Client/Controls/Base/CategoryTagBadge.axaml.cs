using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ShiJian.Client.Controls.Base;

/// <summary>
/// 轻量分类标签展示组件（只展示归属，不带下拉框）。
/// 阶段 2 将支持 <see cref="UseTintedIcon"/>：图标直接吃分类主题色，届时可隐藏颜色块。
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
        AvaloniaProperty.Register<CategoryTagBadge, bool>(nameof(UseTintedIcon), false);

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

    /// <summary>预留给阶段 2「图标直接吃分类主题色，不再额外画颜色方块」的开关</summary>
    public bool UseTintedIcon
    {
        get => GetValue(UseTintedIconProperty);
        set => SetValue(UseTintedIconProperty, value);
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

        Color parsed;
        if (!Color.TryParse(ColorHex, out parsed))
        {
            parsed = Color.Parse("#8A8A8A");
        }
        ColorSwatch.Background = new SolidColorBrush(parsed);

        var hasIcon = !string.IsNullOrWhiteSpace(IconFile);
        CategoryIcon.IsVisible = hasIcon;
        if (hasIcon)
        {
            CategoryIcon.URL = IconFile!;
        }

        // 现行形态保留色块+可选图标；阶段 2 开启 UseTintedIcon 后隐藏冗余色块
        ColorSwatch.IsVisible = !UseTintedIcon || !hasIcon;
    }
}
