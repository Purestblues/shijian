using System;
using System.Globalization;
using ShiJian.Client.Shared.Librarys;
using ShiJian.Client.Shared.Models;

namespace ShiJian.Client.Librarys;

public readonly record struct LifetimeDisplayValues(
    string TotalText,
    string ActiveDaysText,
    string DailyAvgText,
    string LongestDayText,
    string LongestDayDateText,
    string FirstDateText,
    string LastActiveText);

/// <summary>
/// 应用详情页与网站详情页共用的生涯统计格式化工具，含旧服务端接口返回 null 时的兜底逻辑。
/// </summary>
public static class LifetimeStatsFormatter
{
    public static LifetimeDisplayValues Format(EntityLifetimeStatsModel? stats, long fallbackTotalSeconds)
    {
        if (stats == null)
        {
            return new LifetimeDisplayValues(
                TotalText: fallbackTotalSeconds > 0 ? Time.ToString((int)Math.Min(fallbackTotalSeconds, int.MaxValue)) : "—",
                ActiveDaysText: "—",
                DailyAvgText: "—",
                LongestDayText: "—",
                LongestDayDateText: "—",
                FirstDateText: "—",
                LastActiveText: "—");
        }

        var totalSeconds = Math.Max(stats.TotalSeconds, fallbackTotalSeconds);
        var totalText = totalSeconds > 0 ? Time.ToString((int)Math.Min(totalSeconds, int.MaxValue)) : "0s";

        var activeDaysText = stats.ActiveDays > 0 ? stats.ActiveDays.ToString(CultureInfo.InvariantCulture) : "0";
        var avgSeconds = stats.ActiveDays > 0 ? (int)Math.Round((double)totalSeconds / stats.ActiveDays) : 0;
        var dailyAvgFmt = string.IsNullOrEmpty(ResourceStrings.LifetimeDailyAvgFormat) ? "Avg {0}" : ResourceStrings.LifetimeDailyAvgFormat;
        var noDataText = string.IsNullOrEmpty(ResourceStrings.NoData) ? "—" : ResourceStrings.NoData;
        var dailyAvgText = stats.ActiveDays > 0
            ? string.Format(dailyAvgFmt, Time.ToString(avgSeconds))
            : noDataText;

        var longestText = stats.LongestDaySeconds > 0
            ? Time.ToString((int)Math.Min(stats.LongestDaySeconds, int.MaxValue))
            : "—";
        var onDateFmt = string.IsNullOrEmpty(ResourceStrings.LifetimeOnDateFormat) ? "{0}" : ResourceStrings.LifetimeOnDateFormat;
        var longestDateText = !string.IsNullOrWhiteSpace(stats.LongestDayDate)
            ? string.Format(onDateFmt, FormatDateSlash(stats.LongestDayDate))
            : "—";

        var firstText = !string.IsNullOrWhiteSpace(stats.FirstUsedDate)
            ? FormatDateSlash(stats.FirstUsedDate)
            : "—";
        var lastActiveFmt = string.IsNullOrEmpty(ResourceStrings.LifetimeLastActiveFormat) ? "{0}" : ResourceStrings.LifetimeLastActiveFormat;
        var lastText = !string.IsNullOrWhiteSpace(stats.LastUsedDate)
            ? string.Format(lastActiveFmt, FormatDateSlash(stats.LastUsedDate))
            : "—";

        return new LifetimeDisplayValues(
            totalText,
            activeDaysText,
            dailyAvgText,
            longestText,
            longestDateText,
            firstText,
            lastText);
    }

    private static string FormatDateSlash(string? isoDate)
    {
        if (string.IsNullOrWhiteSpace(isoDate)) return "—";
        return DateTime.TryParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            ? dt.ToString("yyyy'/'MM'/'dd", CultureInfo.InvariantCulture)
            : isoDate.Replace('-', '/');
    }
}
