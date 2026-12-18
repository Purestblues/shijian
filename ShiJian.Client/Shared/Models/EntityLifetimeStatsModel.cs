namespace ShiJian.Client.Shared.Models;

/// <summary>
/// 单应用或单网站的生涯累计聚合统计
/// </summary>
public class EntityLifetimeStatsModel
{
    public long TotalSeconds { get; set; }

    public long ActiveDays { get; set; }

    public long LongestDaySeconds { get; set; }

    public string? LongestDayDate { get; set; }

    public string? FirstUsedDate { get; set; }

    public string? LastUsedDate { get; set; }
}
