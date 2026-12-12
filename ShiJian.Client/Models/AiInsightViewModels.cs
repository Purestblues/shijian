using System.Collections.Generic;

namespace ShiJian.Client.Models;

public sealed class AiHighlightMetricItem
{
    public string Label { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string Delta { get; init; } = string.Empty;
    public bool HasDelta => !string.IsNullOrWhiteSpace(Delta);
    public bool IsPositive { get; init; }
    public bool IsWarning { get; init; }
    public bool IsNeutral => !IsPositive && !IsWarning;
}

public sealed class AiChartBarItem
{
    public string Label { get; init; } = string.Empty;
    public double Value { get; init; }
    public string DisplayValue { get; init; } = string.Empty;
    public double BarHeight { get; init; }
    public bool IsHighlight { get; init; }
}

public sealed class AiInsightCardItem
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Finding { get; init; } = string.Empty;
    public string EvidenceType { get; init; } = "rhythm";
    public string EvidenceBadge { get; init; } = string.Empty;
    public string Severity { get; init; } = "info";
    public bool IsAttention => Severity == "attention";
    public bool IsPositive => Severity == "positive";
    public bool HasChart => ChartBars.Count > 0;
    public string ChartUnit { get; init; } = string.Empty;
    public List<AiChartBarItem> ChartBars { get; init; } = [];
}

public sealed class ParsedAiInsightDocument
{
    public string Headline { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string RhythmTag { get; init; } = string.Empty;
    public List<AiHighlightMetricItem> Highlights { get; init; } = [];
    public List<AiInsightCardItem> Insights { get; init; } = [];
    public List<string> Recommendations { get; init; } = [];
}

public sealed class AiHourlyBarItem
{
    public string HourLabel { get; init; } = string.Empty;
    public bool ShowLabel { get; init; }
    public long ActiveSeconds { get; init; }
    public string TooltipText { get; init; } = string.Empty;
    public double BarHeight { get; init; }
    public bool IsPeak { get; init; }
}

public sealed class AiSlotSummaryItem
{
    public string SlotLabel { get; init; } = string.Empty;
    public string DurationText { get; init; } = string.Empty;
    public string TopCategory { get; init; } = string.Empty;
    public string SwitchText { get; init; } = string.Empty;
    public bool HasData { get; init; }
}

public sealed class AiCategoryCompareItem
{
    public string Name { get; init; } = string.Empty;
    public string DurationText { get; init; } = string.Empty;
    public double SharePercent { get; init; }
    public string ShareText { get; init; } = string.Empty;
    public double BarRatio { get; init; }
    public string DeltaText { get; init; } = string.Empty;
    public bool HasBaseline { get; init; }
    public bool IsIncrease { get; init; }
    public bool IsDecrease { get; init; }
    public bool IsNeutral => !IsIncrease && !IsDecrease;
}

public sealed class AiTopEntityItem
{
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string DurationText { get; init; } = string.Empty;
    public string MetaText { get; init; } = string.Empty;
    public double BarRatio { get; init; }
}
