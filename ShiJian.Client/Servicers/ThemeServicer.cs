using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using ShiJian.Client.Librarys;
using ShiJian.Client.Shared.Event;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Servicers.Interfaces;
using Colors = ShiJian.Client.Base.Color.Colors;

namespace ShiJian.Client.Servicers;

public class ThemeServicer : IThemeServicer
{

    public static readonly ThemeVariant Azure = new("Azure", ThemeVariant.Light);
    public static readonly ThemeVariant Paper = new("Paper", ThemeVariant.Light);
    public static readonly ThemeVariant Sage = new("Sage", ThemeVariant.Light);
    public static readonly ThemeVariant Rose = new("Rose", ThemeVariant.Light);
    public static readonly ThemeVariant Lavender = new("Lavender", ThemeVariant.Light);
    public static readonly ThemeVariant Obsidian = new("Obsidian", ThemeVariant.Dark);
    public static readonly ThemeVariant Espresso = new("Espresso", ThemeVariant.Dark);
    public static readonly ThemeVariant Forest = new("Forest", ThemeVariant.Dark);

    public static readonly ThemeVariant[] AllConcreteVariants =
    [
        ThemeVariant.Dark,
        ThemeVariant.Light,
        Azure,
        Paper,
        Sage,
        Rose,
        Lavender,
        Obsidian,
        Espresso,
        Forest
    ];

    public static bool IsDarkVariant(ThemeVariant? variant) =>
        variant == ThemeVariant.Dark || variant?.InheritVariant == ThemeVariant.Dark;

    public static bool IsAccentLocked(AppTheme theme) =>
        (int)theme >= 0 && (int)theme < Definitions.Length && Definitions[(int)theme].LockedAccent != null;

    private sealed record ThemeDefinition(
        ThemeVariant Variant,
        string? LockedAccent,
        Color? SolidBackground,
        Color? PillColor,
        Color? PillHoverColor,
        Color? WebBadgeFgColor,
        Color? CardPillTextColor);

    private static readonly ThemeDefinition[] Definitions =
    {
        new(ThemeVariant.Default, null, null, null, null, null, null),
        new(ThemeVariant.Light, null, null, null, null, null, null),
        new(ThemeVariant.Dark, null, null, null, null, null, null),
        new(Azure, "#337BC2", Color.Parse("#EAF2F8"), Color.Parse("#CCE2F6"), Color.Parse("#BCD8F2"), Color.Parse("#1F5B97"), null),
        new(Paper, "#B66A3C", Color.Parse("#F4EFE6"), Color.Parse("#F1DFD0"), Color.Parse("#E7CEBA"), Color.Parse("#8A4B24"), null),
        new(Sage, "#3B8568", Color.Parse("#ECF2EE"), Color.Parse("#D2E9DF"), Color.Parse("#C0E0D2"), Color.Parse("#256049"), null),
        new(Rose, "#C25A78", Color.Parse("#F6EFF2"), Color.Parse("#F3D8E0"), Color.Parse("#EAC7D2"), Color.Parse("#963B56"), null),
        new(Lavender, "#6E63C8", Color.Parse("#F1EFF8"), Color.Parse("#E0DCF7"), Color.Parse("#D1CBF2"), Color.Parse("#4B409E"), null),
        new(Obsidian, "#6E8EF7", Color.Parse("#0D0E12"), Color.Parse("#1D2742"), Color.Parse("#263354"), Color.Parse("#A5BBFC"), Color.Parse("#F2F4F8")),
        new(Espresso, "#D99B52", Color.Parse("#191512"), Color.Parse("#3C2D1E"), Color.Parse("#4B3926"), Color.Parse("#F0C68D"), Color.Parse("#F2EAE2")),
        new(Forest, "#5FB892", Color.Parse("#121A17"), Color.Parse("#1C362C"), Color.Parse("#254539"), Color.Parse("#94DBBC"), Color.Parse("#E8F1EC")),
    };

    private static readonly Color LightSolid = Color.Parse("#EEF1F6");
    private static readonly Color DarkSolid = Color.Parse("#161920");

    private readonly IAppConfig _appConfig;

    public ThemeServicer(IAppConfig appConfig)
    {
        _appConfig = appConfig;
        _appConfig.ConfigChanged += OnConfigChanged;
    }

    public void Init()
    {
        LoadTheme(GetTheme(_appConfig.GetConfig().General.Theme));
    }

    public void LoadTheme(AppTheme theme)
    {
        var definition = Definitions[(int)theme];

        void Apply()
        {
            if (Application.Current == null) return;
            ApplyTheme(definition);
        }

        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Apply();
        }
        else
        {
            Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(Apply);
        }
    }

    public void SetMainWindow(Views.MainWindow mainWindow)
    {
    }

    private void OnConfigChanged(object? sender, ConfigChangedEventArgs e)
    {
        if (e.HasChange("General.FontPreset"))
        {
            AppTypography.ApplyPreset(e.NewConfig.General.FontPreset);
        }
        if (e.HasChange("General.Theme") ||
            e.HasChange("General.ThemeColor") ||
            e.HasChange("General.WindowGradientScheme"))
        {
            LoadTheme(GetTheme(e.NewConfig.General.Theme));
        }
    }

    private void ApplyTheme(ThemeDefinition definition)
    {
        var app = Application.Current!;
        var config = _appConfig.GetConfig();

        // 切换变体，ThemeDictionaries 自动选对应字典
        app.RequestedThemeVariant = definition.Variant;
        var actualVariant = app.ActualThemeVariant;
        var isDark = IsDarkVariant(actualVariant);

        // 主题色：预设风格主题锁定专属强调色，深色默认矢车菊蓝自动映射至柔和冰晶蓝
        var accent = definition.LockedAccent ?? config.General.ThemeColor;
        if (string.IsNullOrWhiteSpace(accent))
        {
            accent = app.Resources.TryGetResource("ThemeColor", actualVariant, out var value)
                ? value?.ToString()
                : (isDark ? "#7BA3F5" : "#4C76E0");
        }
        else if (definition.LockedAccent is null &&
                 (string.Equals(accent, "#527CE6", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(accent, "#4C76E0", StringComparison.OrdinalIgnoreCase)))
        {
            accent = isDark ? "#7BA3F5" : "#4C76E0";
        }

        if (!Color.TryParse(accent, out var accentColor))
        {
            accent = isDark ? "#7BA3F5" : "#4C76E0";
            accentColor = Color.Parse(accent);
        }

        StateData.ThemeColor = accent!;
        ApplyAccentResources(app.Resources, definition, accentColor, isDark);

        // 窗口背景：平铺实色底画布 Surface0（移除渐变化妆光晕）
        var bg = definition.SolidBackground ?? (isDark ? DarkSolid : LightSolid);
        app.Resources["WindowBackground"] = new SolidColorBrush(bg);

        // 应用字体预设（支持零重启实时切换）
        AppTypography.ApplyPreset(config.General.FontPreset);

        // 图表配色取决于背景与主题色，换主题后要重新解析
        ChartColorHelper.NotifyThemeChanged();
    }

    private static void ApplyAccentResources(
        Avalonia.Controls.IResourceDictionary resources,
        ThemeDefinition definition,
        Color accentColor,
        bool isDark)
    {
        var accentBrush = new SolidColorBrush(accentColor);
        var tintAlpha = isDark ? (byte)0x26 : (byte)0x1F;
        var tintBrush = new SolidColorBrush(
            Color.FromArgb(tintAlpha, accentColor.R, accentColor.G, accentColor.B));
        var pillColor = definition.PillColor ?? ResolvePillColor(accentColor, isDark, isAzure: false);
        var pillBrush = new SolidColorBrush(pillColor);
        var listHoverBrush = new SolidColorBrush(
            definition.PillHoverColor ?? ResolveListHoverColor(accentColor, isDark, isAzure: false));
        var badgeAlpha = isDark ? (byte)0x33 : (byte)0x24;
        var badgeBgBrush = new SolidColorBrush(
            Color.FromArgb(badgeAlpha, accentColor.R, accentColor.G, accentColor.B));
        var webFgColor = definition.WebBadgeFgColor ?? ResolveWebBadgeForeground(accentColor, isDark, isAzure: false);

        resources["ThemeColor"] = accentColor;
        resources["ThemeBrush"] = accentBrush;
        resources["ThemeAccentBrush"] = accentBrush;
        resources["ThemeTintBrush"] = tintBrush;
        foreach (var (stop, shadeColor) in ChartColorHelper.BuildRamp(accentColor))
            resources[$"ThemeRamp{stop}Brush"] = new SolidColorBrush(shadeColor);
        resources["SelectRingBrush"] = new SolidColorBrush(
            Color.FromArgb(0x26, accentColor.R, accentColor.G, accentColor.B));

        resources["WebBadgeBgBrush"] = tintBrush;
        resources["WebBadgeFgBrush"] = new SolidColorBrush(webFgColor);
        resources["ThemeBadgeBgBrush"] = badgeBgBrush;
        resources["ThemeBadgeFgBrush"] = accentBrush;
        resources["ChartCardPillBgBrush"] = badgeBgBrush;
        resources["ChartCardPillTextBrush"] = definition.CardPillTextColor.HasValue
            ? new SolidColorBrush(definition.CardPillTextColor.Value)
            : isDark
                ? new SolidColorBrush(Color.Parse("#ECEFF4"))
                : accentBrush;

        resources["SelectionPillBrush"] = pillBrush;
        resources["RowSelectedBrush"] = pillBrush;
        resources["NavSelectedColor"] = pillColor;
        resources["NavSelectedBrush"] = pillBrush;
        resources["NavSelectedGlassBrush"] = pillBrush;
        resources["ListItemSelectedBrush"] = pillBrush;
        resources["ListItemSelectedHoverBrush"] = listHoverBrush;
        resources["OptionCheckedBackgroundBrush"] = pillBrush;
        resources["OptionCheckedBorderBrush"] = accentBrush;
        resources["TabOptionTextCheckedColor"] = accentColor;

        resources["SettingPanelAccentBorderBrush"] = new SolidColorBrush(
            Color.FromArgb(isDark || definition.LockedAccent != null ? (byte)0x73 : (byte)0x59, accentColor.R, accentColor.G, accentColor.B));
        resources["ListItemAccentBrush"] = new SolidColorBrush(
            Color.FromArgb(isDark ? (byte)0xD9 : (byte)0xE6, accentColor.R, accentColor.G, accentColor.B));

        resources["TimelineNowBrush"] = accentBrush;
        resources["TimelineSelectBgBrush"] = new SolidColorBrush(
            Color.FromArgb(isDark ? (byte)0x33 : (byte)0x29, accentColor.R, accentColor.G, accentColor.B));
        resources["TimelineSelectBorderBrush"] = new SolidColorBrush(
            Color.FromArgb(0xCC, accentColor.R, accentColor.G, accentColor.B));
        resources["TimelineSelectionBorderBrush"] = accentBrush;
        resources["TimelineSelectionGlowBrush"] = new SolidColorBrush(
            Color.FromArgb(isDark ? (byte)0x1F : (byte)0x1A, accentColor.R, accentColor.G, accentColor.B));
        resources["TimelineSelectionHandleBrush"] = accentBrush;
    }

    private static Color ResolvePillColor(Color accentColor, bool isDark, bool isAzure)
    {
        if (isAzure) return Color.Parse("#CCE2F6");
        if (!isDark && (accentColor == Color.Parse("#4C76E0") || accentColor == Color.Parse("#527CE6"))) return Color.Parse("#D9E4FA");
        if (isDark && (accentColor == Color.Parse("#7BA3F5") || accentColor == Color.Parse("#78A0F0"))) return Color.Parse("#263552");
        var surface = isDark ? Color.Parse("#1E222B") : Avalonia.Media.Colors.White;
        return BlendColor(surface, accentColor, isDark ? 0.24 : 0.16);
    }

    private static Color ResolveListHoverColor(Color accentColor, bool isDark, bool isAzure)
    {
        if (isAzure) return Color.Parse("#BCD8F2");
        if (!isDark && (accentColor == Color.Parse("#4C76E0") || accentColor == Color.Parse("#527CE6"))) return Color.Parse("#C9D8F7");
        if (isDark && (accentColor == Color.Parse("#7BA3F5") || accentColor == Color.Parse("#78A0F0"))) return Color.Parse("#2F4164");
        var surface = isDark ? Color.Parse("#1E222B") : Avalonia.Media.Colors.White;
        return BlendColor(surface, accentColor, isDark ? 0.30 : 0.22);
    }

    private static Color ResolveWebBadgeForeground(Color accentColor, bool isDark, bool isAzure)
    {
        if (isAzure) return Color.Parse("#1F5B97");
        if (!isDark && (accentColor == Color.Parse("#4C76E0") || accentColor == Color.Parse("#527CE6"))) return Color.Parse("#345AC2");
        if (isDark && (accentColor == Color.Parse("#7BA3F5") || accentColor == Color.Parse("#78A0F0"))) return Color.Parse("#A8C4FB");
        var target = isDark ? Avalonia.Media.Colors.White : Avalonia.Media.Colors.Black;
        return BlendColor(accentColor, target, 0.22);
    }

    private static Color BlendColor(Color from, Color to, double weight)
    {
        byte Mix(byte a, byte b) => (byte)Math.Clamp((int)Math.Round(a + (b - a) * weight), 0, 255);
        return Color.FromRgb(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
    }

    private static AppTheme GetTheme(int index) =>
        index >= 0 && index < Definitions.Length ? (AppTheme)index : AppTheme.System;
}
