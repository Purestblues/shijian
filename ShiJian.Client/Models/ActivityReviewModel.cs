using System;
using System.Collections.Generic;
using ShiJian.Client.Shared.Models;

namespace ShiJian.Client.Models;

public sealed class ActivityCategorySliceModel
{
    public required string Name { get; init; }
    public required string DurationText { get; init; }
    public required long Seconds { get; init; }
    public required string ColorHex { get; init; }
}

public sealed class ActivityHeroSummaryModel
{
    public required string Eyebrow { get; init; }
    public required string Headline { get; init; }
    public required string Narrative { get; init; }
    public required bool HasData { get; init; }
    public required List<ActivityCategorySliceModel> CategorySlices { get; init; }
}

public sealed class ActivitySplitBoundaryOption
{
    public required int ChildIndex { get; init; }
    public required string Label { get; init; }
}

public sealed class DailyActivityGroupModel : UINotifyPropertyChanged
{
    private bool _isExpanded;

    public int GroupIndex { get; set; }
    public required string Name { get; init; }
    public required DateTime StartTime { get; init; }
    public required DateTime EndTime { get; init; }
    public required long ActiveSeconds { get; init; }
    public required long GapSeconds { get; init; }
    public required string DurationText { get; init; }
    public required string GapText { get; init; }
    public required bool HasGap { get; init; }
    public required int AppCount { get; init; }
    public required int SessionCount { get; init; }
    public required string ActivityCountText { get; init; }
    public required string TopToolsText { get; init; }
    public required string AccentColorHex { get; set; }
    public string GapBeforeText { get; set; } = string.Empty;
    public bool HasGapBefore => !string.IsNullOrWhiteSpace(GapBeforeText);
    public bool IsFirstGroup { get; set; }
    public bool IsLastGroup { get; set; }
    public bool IsNotFirstGroup => !IsFirstGroup;
    public bool IsNotLastGroup => !IsLastGroup;
    public required int CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public string Note { get; init; } = string.Empty;
    public bool HasNote => !string.IsNullOrWhiteSpace(Note);
    public int OverrideMask { get; init; }
    public bool IsEdited => OverrideMask != 0;
    public bool CanMergeWithNext { get; set; }
    public List<string> SourceKeys { get; init; } = [];
    public required List<DailyActivityAppModel> Children { get; init; }
    public List<DailyWebSegmentModel> WebSegments { get; set; } = [];
    public bool HasWebSegments => WebSegments.Count > 0;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsGapVisible));
            OnPropertyChanged(nameof(ExpandGlyph));
        }
    }

    public bool IsGapVisible => _isExpanded && HasGap;
    public string ExpandGlyph => _isExpanded ? "⌄" : "›";
}

public sealed class DailyActivityAppModel : UINotifyPropertyChanged
{
    private bool _isExpanded;

    public int GroupIndex { get; set; }
    public int ChildIndex { get; set; }
    public bool CanSplitBefore => ChildIndex > 0;
    public List<string> SourceKeys { get; init; } = [];
    public required string Name { get; init; }
    public required string CategoryName { get; init; }
    public required DateTime StartTime { get; init; }
    public required DateTime EndTime { get; init; }
    public required long ActiveSeconds { get; init; }
    public required long GapSeconds { get; init; }
    public required string DurationText { get; init; }
    public required string GapText { get; init; }
    public required bool HasGap { get; init; }
    public string SessionCountText { get; init; } = string.Empty;
    public required List<DailyActivitySessionModel> Sessions { get; init; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsGapVisible));
            OnPropertyChanged(nameof(ExpandGlyph));
        }
    }

    public bool IsGapVisible => _isExpanded && HasGap;
    public string ExpandGlyph => _isExpanded ? "⌄" : "›";
}

public sealed class DailyActivityBuildResult
{
    public required List<DailyActivityGroupModel> Groups { get; init; }
    public required int StaleSourceCount { get; init; }
    public List<DailyWebSegmentModel> UnmatchedWebSegments { get; init; } = [];
}

public sealed class DailyActivitySessionModel
{
    public required string Interval { get; init; }
    public required string Duration { get; init; }
    public required string ApplicationName { get; init; }
    public string TitleHint { get; init; } = string.Empty;
    public bool HasTitleHint => !string.IsNullOrWhiteSpace(TitleHint);
}

public sealed class DailyWebHourModel : UINotifyPropertyChanged
{
    private bool _isExpanded;

    public required string Hour { get; init; }
    public required string SiteName { get; init; }
    public required string Duration { get; init; }
    public required List<DailyWebSiteHourModel> Sites { get; init; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExpandGlyph));
        }
    }
    public string ExpandGlyph => _isExpanded ? "⌄" : "›";
}

public sealed class DailyWebSiteHourModel
{
    public required string Name { get; init; }
    public required string Duration { get; init; }
    public required long ActiveSeconds { get; init; }
}

public sealed class DailyWebSegmentModel
{
    public required string Interval { get; init; }
    public required string SiteName { get; init; }
    public required string Title { get; init; }
    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);
    public required string Duration { get; init; }
    public required long ActiveSeconds { get; init; }
}

public sealed class ActivityInsightBarModel
{
    public required double HeightPx { get; init; }
    public required string ColorHex { get; init; }
    public required string Tooltip { get; init; }
}

public sealed class ActivityInsightCardModel : UINotifyPropertyChanged
{
    private bool _isExpanded;

    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string BadgeLabel { get; init; }
    public required string AccentColorHex { get; set; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required string DetailText { get; init; }
    public required string WindowCaption { get; init; }
    public required string ExclusionCaption { get; init; }
    public bool HasExclusionCaption => !string.IsNullOrWhiteSpace(ExclusionCaption);
    public required string AxisStartLabel { get; init; }
    public required string AxisEndLabel { get; init; }
    public required List<ActivityInsightBarModel> ChartBars { get; init; }
    public bool HasChartBars => ChartBars.Count > 0;
    public required List<ActivityInsightEvidenceDayModel> EvidenceDays { get; init; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExpandGlyph));
        }
    }

    public string ExpandGlyph => _isExpanded ? "⌄" : "›";
}

public sealed class ActivityInsightEvidenceDayModel
{
    public required DateTime Date { get; init; }
    public required string DateLabel { get; init; }
    public required string ValueLabel { get; init; }
    public required string BaselineLabel { get; init; }
    public bool HasBaselineLabel => !string.IsNullOrWhiteSpace(BaselineLabel);
    public required string SessionCountLabel { get; init; }
    public required string JumpHint { get; init; }
    public required double MeterRatio { get; init; }
    public required string AccentColorHex { get; set; }
}
