using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace ShiJian.Client.Librarys;

/// <summary>
/// 实体视觉色彩统一入口。
///
/// 当前阶段：统一由分类色解析高对比度视觉色（供应用卡片折线图、详情页生涯卡等使用），
/// 未分类或缺失时回退到主题强调色。
///
/// 阶段 2 扩展约定（分类色 + App 色双轨色彩体系）：
/// 1. Category：图标与标签主色按分类主题色着色，不再在图标旁重复画颜色方块。
/// 2. App / Site：支持单独的主题色/从图标提取主色，折线图与明细强调优先读取
///    EntityColorResolver.ResolveSeriesColor(categoryColor, entityKey, isDark) 的输出。
/// </summary>
public static class EntityColorResolver
{
    private const string FallbackLightAccent = "#5E81AC";
    private const string FallbackDarkAccent = "#88C0D0";

    /// <summary>
    /// 解析分类主色（自动适配浅色/暗色主题背景对比度）。
    /// </summary>
    public static string ResolveCategoryAccent(string? categoryColor, bool isDark, bool isUncategorized = false)
    {
        if (isUncategorized || string.IsNullOrWhiteSpace(categoryColor))
        {
            return isDark ? FallbackDarkAccent : FallbackLightAccent;
        }

        return ChartColorHelper.Resolve(categoryColor, isSystem: false);
    }

    /// <summary>
    /// 解析实体级图表/折线颜色（如应用页过去 7 天折线图）。
    /// 现阶段按分类色走统一语义接口；阶段 2 引入独立 App 色板后只改此方法即可全局生效。
    /// </summary>
    public static string ResolveSeriesColor(
        string? categoryColor,
        string? entityKey,
        bool isDark,
        bool isUncategorized = false,
        IReadOnlyDictionary<string, string>? appColorOverrides = null)
    {
        if (!string.IsNullOrWhiteSpace(entityKey)
            && appColorOverrides != null
            && appColorOverrides.TryGetValue(entityKey, out var customHex)
            && !string.IsNullOrWhiteSpace(customHex))
        {
            return ChartColorHelper.Resolve(customHex, isSystem: false);
        }

        return ResolveCategoryAccent(categoryColor, isDark, isUncategorized);
    }

    public static bool IsDarkTheme() =>
        Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
}
