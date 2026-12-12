using System;
using System.Collections.Generic;
using ShiJian.Client.Shared.Models;

namespace ShiJian.Client.Models;

public sealed class DailyActivityGroupModel : UINotifyPropertyChanged
{
    private bool _isExpanded;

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
    public required int CategoryId { get; init; }
    public required List<DailyActivityAppModel> Children { get; init; }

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

    public required string Name { get; init; }
    public required string CategoryName { get; init; }
    public required DateTime StartTime { get; init; }
    public required DateTime EndTime { get; init; }
    public required long ActiveSeconds { get; init; }
    public required long GapSeconds { get; init; }
    public required string DurationText { get; init; }
    public required string GapText { get; init; }
    public required bool HasGap { get; init; }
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

public sealed class DailyActivitySessionModel
{
    public required string Interval { get; init; }
    public required string Duration { get; init; }
    public required string ApplicationName { get; init; }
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

public sealed class ActivityInsightCardModel : UINotifyPropertyChanged
{
    private bool _isExpanded;

    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required string WindowCaption { get; init; }
    public required string ExclusionCaption { get; init; }
    public bool HasExclusionCaption => !string.IsNullOrWhiteSpace(ExclusionCaption);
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
}
