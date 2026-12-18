using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using ShiJian.Client.Models;

namespace ShiJian.Client.Librarys;

/// <summary>
/// 统计页 / 详细页共用的热力图构建器，覆盖日（应用×24h）、周（星期×24h）、月（日历格）与年（月×日）四种粒度。
/// </summary>
public static class HeatmapBuilder
{
    public const int DefaultTopRows = 6;

    public static HeatmapData Build(
        int dataType,
        IReadOnlyList<(DateTime Start, DateTime End, string Name)> namedSpans,
        IReadOnlyList<(DateTime Start, DateTime End)> spans,
        IReadOnlyList<double> dayBuckets,
        DateTime rangeStart,
        DateTime rangeEnd,
        int topRows = DefaultTopRows)
    {
        return dataType switch
        {
            0 => BuildNameHour(namedSpans, rangeStart, rangeEnd, topRows),
            2 => BuildMonthCalendar(dayBuckets, rangeStart),
            3 => BuildMonthDay(spans, rangeStart, rangeEnd),
            _ => BuildWeekHour(spans, rangeStart, rangeEnd)
        };
    }

    /// <summary>月视图：日历热力（行＝周、列＝星期、格子＝当天总时长）</summary>
    public static HeatmapData BuildMonthCalendar(IReadOnlyList<double> dayTotals, DateTime rangeStart)
    {
        if (dayTotals.Count == 0) return HeatmapData.Empty;

        var max = dayTotals.Max();
        if (max <= 0) return HeatmapData.Empty;

        var firstColumn = ((int)rangeStart.DayOfWeek + 6) % 7;
        var weeks = (int)Math.Ceiling((firstColumn + dayTotals.Count) / 7d);

        var rows = new List<HeatRow>(weeks);
        var peakLabel = string.Empty;
        var peakValue = 0d;

        for (var week = 0; week < weeks; week++)
        {
            var cells = new List<HeatCell>(7);
            for (var column = 0; column < 7; column++)
            {
                var index = week * 7 + column - firstColumn;
                if (index < 0 || index >= dayTotals.Count)
                {
                    cells.Add(new HeatCell { IsPlaceholder = true });
                    continue;
                }

                var day = rangeStart.AddDays(index);
                var value = dayTotals[index];
                cells.Add(new HeatCell
                {
                    Value = value,
                    Tip = $"{day:M/d} {WeekdayName(column)} · {InsightBuilder.FormatDuration(value)}"
                });

                if (value <= peakValue) continue;
                peakValue = value;
                peakLabel = $"{day:M/d} {WeekdayName(column)}";
            }

            rows.Add(new HeatRow
            {
                Label = string.Format(ResourceStrings.InsightWeekOfMonth, week + 1),
                Cells = cells
            });
        }

        return new HeatmapData
        {
            Rows = rows,
            ColumnLabels = Enumerable.Range(0, 7).Select(WeekdayName).ToArray(),
            Caption = ResourceStrings.InsightHeatmapByCalendar,
            PeakText = $"{peakLabel} · {InsightBuilder.FormatDuration(peakValue)}",
            MaxValue = max,
            IsCalendar = true
        };
    }

    /// <summary>日视图：当天用得最多的几个应用 / 站点 × 24 小时</summary>
    public static HeatmapData BuildNameHour(
        IReadOnlyList<(DateTime Start, DateTime End, string Name)> spans,
        DateTime rangeStart,
        DateTime rangeEnd,
        int topRows = DefaultTopRows)
    {
        var grid = InsightBuilder.NameHourGrid(spans, rangeStart, rangeEnd);
        if (grid.Count == 0) return HeatmapData.Empty;

        var rows = grid
            .Where(x => x.Value.Sum() > 0)
            .OrderByDescending(x => x.Value.Sum())
            .Take(Math.Max(1, topRows))
            .ToList();

        if (rows.Count == 0) return HeatmapData.Empty;

        var max = rows.Max(x => x.Value.Max());
        if (max <= 0) return HeatmapData.Empty;

        var result = new List<HeatRow>(rows.Count);
        var peakName = string.Empty;
        var peakHour = 0;
        var peakValue = 0d;

        foreach (var (name, values) in rows)
        {
            var label = ShortenName(name);
            var cells = new List<HeatCell>(24);
            for (var hour = 0; hour < 24; hour++)
            {
                var value = values[hour];
                cells.Add(new HeatCell
                {
                    Value = value,
                    Tip = $"{name} {hour:00}:00 · {InsightBuilder.FormatDuration(value)}"
                });

                if (value <= peakValue) continue;
                peakValue = value;
                peakHour = hour;
                peakName = name;
            }

            result.Add(new HeatRow { Label = label, Cells = cells });
        }

        return new HeatmapData
        {
            Rows = result,
            ColumnLabels = Enumerable.Range(0, 24).Select(i => i.ToString()).ToArray(),
            Caption = ResourceStrings.InsightHeatmapByApp,
            PeakText = $"{peakName} {peakHour:00}:00 · {InsightBuilder.FormatDuration(peakValue)}",
            MaxValue = max
        };
    }

    /// <summary>周视图：星期 × 小时作息地图</summary>
    public static HeatmapData BuildWeekHour(
        IReadOnlyList<(DateTime Start, DateTime End)> spans,
        DateTime rangeStart,
        DateTime rangeEnd)
    {
        var grid = InsightBuilder.WeekHourGrid(spans, rangeStart, rangeEnd);
        var max = InsightBuilder.Max(grid);
        if (max <= 0) return HeatmapData.Empty;

        var rows = new List<HeatRow>(7);
        var peakLabel = string.Empty;
        var peakValue = 0d;

        for (var row = 0; row < 7; row++)
        {
            var weekday = WeekdayName(row);
            var cells = new List<HeatCell>(24);
            for (var hour = 0; hour < 24; hour++)
            {
                var value = grid[row, hour];
                cells.Add(new HeatCell
                {
                    Value = value,
                    Tip = $"{weekday} {hour:00}:00 · {InsightBuilder.FormatDuration(value)}"
                });

                if (value <= peakValue) continue;
                peakValue = value;
                peakLabel = $"{weekday} {hour:00}:00";
            }

            rows.Add(new HeatRow { Label = weekday, Cells = cells });
        }

        return new HeatmapData
        {
            Rows = rows,
            ColumnLabels = Enumerable.Range(0, 24).Select(i => i.ToString()).ToArray(),
            Caption = ResourceStrings.InsightHeatmapByWeekday,
            PeakText = $"{peakLabel} · {InsightBuilder.FormatDuration(peakValue)}",
            MaxValue = max
        };
    }

    /// <summary>年视图：月份 × 日期</summary>
    public static HeatmapData BuildMonthDay(
        IReadOnlyList<(DateTime Start, DateTime End)> spans,
        DateTime rangeStart,
        DateTime rangeEnd)
    {
        var grid = InsightBuilder.MonthDayGrid(spans, rangeStart, rangeEnd);
        var max = InsightBuilder.Max(grid);
        if (max <= 0) return HeatmapData.Empty;

        var rows = new List<HeatRow>(12);
        var peakLabel = string.Empty;
        var peakValue = 0d;

        for (var month = 0; month < 12; month++)
        {
            var name = MonthName(month);
            var cells = new List<HeatCell>(31);
            for (var day = 0; day < 31; day++)
            {
                var value = grid[month, day];
                cells.Add(new HeatCell
                {
                    Value = value,
                    Tip = $"{name}{day + 1}日 · {InsightBuilder.FormatDuration(value)}"
                });

                if (value <= peakValue) continue;
                peakValue = value;
                peakLabel = $"{name}{day + 1}日";
            }

            rows.Add(new HeatRow { Label = name, Cells = cells });
        }

        return new HeatmapData
        {
            Rows = rows,
            ColumnLabels = Enumerable.Range(1, 31).Select(i => i.ToString()).ToArray(),
            Caption = ResourceStrings.InsightHeatmapByMonth,
            PeakText = $"{peakLabel} · {InsightBuilder.FormatDuration(peakValue)}",
            MaxValue = max
        };
    }

    private static string ShortenName(string name, int max = 7)
    {
        if (string.IsNullOrEmpty(name) || name.Length <= max) return name;
        return string.Concat(name.AsSpan(0, max), "…");
    }

    public static string WeekdayName(int index) => index switch
    {
        0 => ResourceStrings.Monday,
        1 => ResourceStrings.Tuesday,
        2 => ResourceStrings.Wednesday,
        3 => ResourceStrings.Thursday,
        4 => ResourceStrings.Friday,
        5 => ResourceStrings.Saturday,
        6 => ResourceStrings.Sunday,
        _ => string.Empty
    };

    public static string MonthName(int index) =>
        Application.Current?.Resources[$"{index + 1}Month"] as string ?? $"{index + 1}";
}
