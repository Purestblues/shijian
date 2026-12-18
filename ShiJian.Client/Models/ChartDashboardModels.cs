using ShiJian.Client.Shared.Models.Entity;

namespace ShiJian.Client.Models;

/// <summary>
/// 统计页分类分布与环比明细行
/// </summary>
public sealed class ChartCategoryBreakdownItem
{
    public int CategoryId { get; init; }
    public string CategoryKind { get; init; } = "app";
    public bool IsClickable => CategoryId > 0;
    public string Name { get; init; } = string.Empty;
    public string? Icon { get; init; }
    public string Color { get; init; } = string.Empty;
    public string CompareColor { get; init; } = string.Empty;
    public int CurrentSeconds { get; init; }
    public int PreviousSeconds { get; init; }
    public double Ratio { get; init; }
    public double CompareRatio { get; init; }
    public string DurationText { get; init; } = string.Empty;
    public string ShareText { get; init; } = string.Empty;
    public string DeltaText { get; init; } = string.Empty;
    public int DeltaDirection { get; init; }
    public bool IsUp => DeltaDirection > 0;
    public bool IsDown => DeltaDirection < 0;
    public bool IsFlat => DeltaDirection == 0;
    public string TooltipText { get; init; } = string.Empty;
}

/// <summary>
/// 统计页高频排行明细行
/// </summary>
public sealed class ChartRankingRowItem
{
    public required EntityModel Entity { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Icon { get; init; } = string.Empty;
    public string FallbackText { get; init; } = string.Empty;
    public string? CategoryName { get; init; }
    public string? CategoryColor { get; init; }
    public string? CategoryBgColor { get; init; }
    public int CategoryId { get; init; }
    public bool HasCategory => CategoryId > 0 && !string.IsNullOrWhiteSpace(CategoryName);
    public string BarColor { get; init; } = string.Empty;
    public int Seconds { get; init; }
    public double BarRatio { get; init; }
    public string DurationText { get; init; } = string.Empty;
    public string ShareText { get; init; } = string.Empty;
    public string DeltaText { get; init; } = string.Empty;
    public int DeltaDirection { get; init; }
    public bool HasDelta => !string.IsNullOrEmpty(DeltaText);
    public bool IsUp => DeltaDirection > 0;
    public bool IsDown => DeltaDirection < 0;
    public bool IsFlat => DeltaDirection == 0;
}

/// <summary>
/// 统计页显著变化榜单行（增长 / 下降）
/// </summary>
public sealed class ChartMoverItem
{
    public required EntityModel Entity { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Icon { get; init; } = string.Empty;
    public string FallbackText { get; init; } = string.Empty;
    public int DeltaSeconds { get; init; }
    public string CurrentText { get; init; } = string.Empty;
    public string DeltaText { get; init; } = string.Empty;
    public bool IsUp => DeltaSeconds > 0;
}

/// <summary>
/// 统计页活跃节律分段卡片
/// </summary>
public sealed class ChartRhythmBandItem
{
    public string Label { get; init; } = string.Empty;
    public string ValueText { get; init; } = string.Empty;
    public string SubText { get; init; } = string.Empty;
    public bool HasSubText => !string.IsNullOrEmpty(SubText);
    public double Ratio { get; init; }
}
