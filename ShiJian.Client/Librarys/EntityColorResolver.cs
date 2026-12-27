using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using ShiJian.Client.Librarys.Image;
using ShiJian.Client.Servicers.Interfaces;

namespace ShiJian.Client.Librarys;

public enum EntityColorSource
{
    ManualOverride,
    IconExtracted,
    StableFallback
}

public readonly record struct ResolvedEntityColor(string Hex, string RawHex, EntityColorSource Source);

/// <summary>
/// 实体视觉色彩统一入口（分类色 + App 色双轨色彩体系）。
///
/// 1. 分类色（Category Accent）：<see cref="ResolveCategoryAccent"/> 按分类主色 + 主题背景自动校准对比度。
/// 2. App/站点色（Entity Color）：<see cref="ResolveEntityColor"/> 与 <see cref="ResolveEntityColorDetailed"/>
///    按「手动自定义覆盖 → 图标主色提取 → 确定性 FNV-1a 色板兜底」三级优先级解析，
///    再经 WCAG ≥ 3:1 对比度校准输出到折线图、时钟环、树图、榜单进度条与详情高亮。
/// </summary>
public static class EntityColorResolver
{
    private const string FallbackLightAccent = "#5E81AC";
    private const string FallbackDarkAccent = "#88C0D0";

    private static readonly Color LightBackgroundFallback = Color.Parse("#EEF1F6");
    private static readonly Color DarkBackgroundFallback = Color.Parse("#161920");

    /// <summary>Nord / Everforest 协调色板（用于无图标或单色黑白图标时的确定性兜底）</summary>
    private static readonly string[] EntityFallbackPalette =
    [
        "#4C76E0",
        "#5B87B5",
        "#4E948C",
        "#5E996B",
        "#7D914E",
        "#C49449",
        "#D07D58",
        "#C46862",
        "#B86B8B",
        "#9D7298",
        "#826DC2",
        "#4F7FA8",
        "#3D8C84",
        "#4E8F5B",
        "#729963",
        "#B89B4D",
        "#CC8A4E",
        "#B8725A",
        "#C2666E",
        "#596A85"
    ];

    private static IEntityColorStore? _overrideStore;
    private static readonly object StoreLock = new();

    /// <summary>当用户修改/重置某实体的自定义颜色时触发（参数：entityKey, rawHexOrNull）</summary>
    public static event Action<string, string?>? EntityColorChanged;

    public static void ConfigureOverrideStore(IEntityColorStore? store)
    {
        lock (StoreLock)
        {
            if (_overrideStore != null)
                _overrideStore.ColorChanged -= OnStoreColorChanged;

            _overrideStore = store;
            if (_overrideStore != null)
                _overrideStore.ColorChanged += OnStoreColorChanged;
        }
    }

    private static void OnStoreColorChanged(string key, string? hex) =>
        EntityColorChanged?.Invoke(key, hex);

    /// <summary>
    /// 解析分类主色（自动适配浅色/暗色主题背景对比度）。
    /// </summary>
    public static string ResolveCategoryAccent(string? categoryColor, bool isDark, bool isUncategorized = false)
    {
        if (isUncategorized || string.IsNullOrWhiteSpace(categoryColor))
        {
            return isDark ? FallbackDarkAccent : FallbackLightAccent;
        }

        return ResolveCalibrated(categoryColor, isDark);
    }

    /// <summary>
    /// 解析实体的双轨代表色（带来源信息，供详情页高亮与颜色状态标签使用）。
    /// </summary>
    public static ResolvedEntityColor ResolveEntityColorDetailed(
        string? entityKey,
        string? entityName,
        string? iconFile,
        bool isDark,
        IReadOnlyDictionary<string, string>? explicitOverrides = null)
    {
        var rawOverride = ResolveOverrideRaw(entityKey, explicitOverrides);
        if (!string.IsNullOrWhiteSpace(rawOverride))
        {
            var calibrated = ResolveCalibrated(rawOverride, isDark);
            return new ResolvedEntityColor(calibrated, NormalizeRawHex(rawOverride), EntityColorSource.ManualOverride);
        }

        if (Imager.TryGetDominantColor(iconFile, out var extracted) && !string.IsNullOrWhiteSpace(extracted))
        {
            var calibrated = ResolveCalibrated(extracted, isDark);
            return new ResolvedEntityColor(calibrated, NormalizeRawHex(extracted), EntityColorSource.IconExtracted);
        }

        var seed = !string.IsNullOrWhiteSpace(entityKey) ? entityKey! : (entityName ?? string.Empty);
        var fallbackRaw = GetDeterministicFallbackHex(seed);
        var calibratedFallback = ResolveCalibrated(fallbackRaw, isDark);
        return new ResolvedEntityColor(calibratedFallback, fallbackRaw, EntityColorSource.StableFallback);
    }

    /// <summary>
    /// 解析实体的代表色 Hex（用于折线图、时钟环、树图、榜单进度条）。
    /// </summary>
    public static string ResolveEntityColor(
        string? entityKey,
        string? entityName,
        string? iconFile,
        bool isDark,
        IReadOnlyDictionary<string, string>? explicitOverrides = null) =>
        ResolveEntityColorDetailed(entityKey, entityName, iconFile, isDark, explicitOverrides).Hex;

    /// <summary>
    /// 兼容调用入口：在未指定图标信息时优先读取手动覆盖，否则按实体代表色或分类色回退。
    /// </summary>
    public static string ResolveSeriesColor(
        string? categoryColor,
        string? entityKey,
        bool isDark,
        bool isUncategorized = false,
        IReadOnlyDictionary<string, string>? appColorOverrides = null)
    {
        var rawOverride = ResolveOverrideRaw(entityKey, appColorOverrides);
        if (!string.IsNullOrWhiteSpace(rawOverride))
        {
            return ResolveCalibrated(rawOverride, isDark);
        }

        return ResolveCategoryAccent(categoryColor, isDark, isUncategorized);
    }

    internal static string GetDeterministicFallbackHex(string? seed)
    {
        if (string.IsNullOrWhiteSpace(seed))
            return EntityFallbackPalette[0];

        unchecked
        {
            var hash = 2166136261u;
            foreach (var ch in seed.Trim())
            {
                hash ^= char.ToUpperInvariant(ch);
                hash *= 16777619u;
            }
            var idx = (int)(hash % (uint)EntityFallbackPalette.Length);
            return EntityFallbackPalette[idx];
        }
    }

    private static string? ResolveOverrideRaw(string? entityKey, IReadOnlyDictionary<string, string>? explicitOverrides)
    {
        if (string.IsNullOrWhiteSpace(entityKey)) return null;
        var key = entityKey.Trim();

        if (explicitOverrides != null
            && explicitOverrides.TryGetValue(key, out var customHex)
            && !string.IsNullOrWhiteSpace(customHex)
            && Color.TryParse(customHex, out _))
        {
            return customHex;
        }

        IEntityColorStore? store;
        lock (StoreLock) store = _overrideStore;
        var stored = store?.GetOverride(key);
        return !string.IsNullOrWhiteSpace(stored) && Color.TryParse(stored, out _) ? stored : null;
    }

    private static string ResolveCalibrated(string rawHex, bool isDark)
    {
        var bg = Application.Current != null
            ? ChartColorHelper.BackgroundColor
            : (isDark ? DarkBackgroundFallback : LightBackgroundFallback);
        return ChartColorHelper.ResolveNordFor(rawHex, isSystem: false, bg);
    }

    private static string NormalizeRawHex(string raw)
    {
        if (Color.TryParse(raw, out var c))
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        return raw;
    }

    public static bool IsDarkTheme() =>
        ShiJian.Client.Servicers.ThemeServicer.IsDarkVariant(Application.Current?.ActualThemeVariant);
}
