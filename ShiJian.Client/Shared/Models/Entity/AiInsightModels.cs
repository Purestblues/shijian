using System.Collections.Generic;

namespace ShiJian.Client.Shared.Models.Entity;

public class AiInsightReportDataModel
{
    public long Id { get; set; }
    public string ReportKey { get; set; } = string.Empty;
    public string ReportKind { get; set; } = "daily";
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public string TimeZone { get; set; } = string.Empty;
    public string SourceFingerprint { get; set; } = string.Empty;
    public long SourceActiveSeconds { get; set; }
    public string EngineId { get; set; } = string.Empty;
    public string EngineName { get; set; } = string.Empty;
    public string EngineKind { get; set; } = string.Empty;
    public int SchemaVersion { get; set; } = 1;
    public string ContentJson { get; set; } = string.Empty;
    public string GeneratedAtUtc { get; set; } = string.Empty;
    public string UpdatedAtUtc { get; set; } = string.Empty;
}

public class SaveAiInsightReportRequest
{
    public string ReportKey { get; set; } = string.Empty;
    public string ReportKind { get; set; } = "daily";
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public string TimeZone { get; set; } = string.Empty;
    public string SourceFingerprint { get; set; } = string.Empty;
    public long SourceActiveSeconds { get; set; }
    public string EngineId { get; set; } = string.Empty;
    public string EngineName { get; set; } = string.Empty;
    public string EngineKind { get; set; } = string.Empty;
    public int SchemaVersion { get; set; } = 1;
    public string ContentJson { get; set; } = string.Empty;
}

public class AiBehaviorFeaturePackModel
{
    public string ReportKind { get; set; } = "daily";
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public string TimeZone { get; set; } = string.Empty;
    public string SourceFingerprint { get; set; } = string.Empty;
    public long TotalActiveSeconds { get; set; }
    public int ActiveDays { get; set; }
    public long AvgDailySeconds { get; set; }
    public string? FirstActiveLocalTime { get; set; }
    public string? LastActiveLocalTime { get; set; }
    public int FocusScore { get; set; }
    public int DeepFocusBlockCount { get; set; }
    public long DeepFocusSeconds { get; set; }
    public AiFocusBlockModel? LongestFocusBlock { get; set; }
    public int ContextSwitchCount { get; set; }
    public double SwitchesPerActiveHour { get; set; }
    public int ShortBurstCount { get; set; }
    public List<AiTimeSlotFeatureModel> SlotDistribution { get; set; } = [];
    public List<long> HourlySeconds { get; set; } = [];
    public List<AiDailyPointFeatureModel> DailySeries { get; set; } = [];
    public List<AiCategoryComparisonModel> CategoryComparisons { get; set; } = [];
    public List<AiEntityFeatureModel> TopApps { get; set; } = [];
    public List<AiEntityFeatureModel> TopDomains { get; set; } = [];
    public AiBaselineComparisonModel BaselineComparison { get; set; } = new();
    public List<AiTitleCueModel> TitleCues { get; set; } = [];
}

public class AiFocusBlockModel
{
    public string Start { get; set; } = string.Empty;
    public string End { get; set; } = string.Empty;
    public long DurationSeconds { get; set; }
    public string Category { get; set; } = string.Empty;
    public string TopApp { get; set; } = string.Empty;
}

public class AiTimeSlotFeatureModel
{
    public string Slot { get; set; } = string.Empty;
    public long ActiveSeconds { get; set; }
    public string TopCategory { get; set; } = string.Empty;
    public int SwitchCount { get; set; }
}

public class AiDailyPointFeatureModel
{
    public string Date { get; set; } = string.Empty;
    public long TotalSeconds { get; set; }
    public long DeepFocusSeconds { get; set; }
    public int SwitchCount { get; set; }
    public int? FirstActiveMinute { get; set; }
    public int? LastActiveMinute { get; set; }
    public string TopCategory { get; set; } = string.Empty;
}

public class AiCategoryComparisonModel
{
    public string Name { get; set; } = string.Empty;
    public long ActiveSeconds { get; set; }
    public double SharePercent { get; set; }
    public long BaselineAvgSeconds { get; set; }
    public double DeltaPercent { get; set; }
}

public class AiEntityFeatureModel
{
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public long Seconds { get; set; }
    public int Sessions { get; set; }
}

public class AiBaselineComparisonModel
{
    public int BaselineDays { get; set; }
    public long BaselineAvgDailySeconds { get; set; }
    public double TotalDeltaPercent { get; set; }
    public int FirstActiveShiftMinutes { get; set; }
    public int LastActiveShiftMinutes { get; set; }
    public int FocusScoreDelta { get; set; }
}

public class AiTitleCueModel
{
    public string SourceType { get; set; } = string.Empty;
    public string AppOrDomain { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public long Seconds { get; set; }
}
