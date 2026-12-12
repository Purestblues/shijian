using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ShiJian.Client.Models;
using ShiJian.Client.Shared.Models.Entity;

namespace ShiJian.Client.Librarys;

public static class ActivityInsightFormatter
{
    public static List<ActivityInsightCardModel> BuildCards(ActivityInsightsDataModel? data, int maxCount = 2)
    {
        if (data == null || data.Insights.Count == 0 || maxCount <= 0)
            return [];

        var cards = new List<ActivityInsightCardModel>(Math.Min(maxCount, data.Insights.Count));
        foreach (var item in data.Insights.Take(maxCount))
        {
            cards.Add(FormatCard(item));
        }

        return cards;
    }

    public static string BuildEmptyMessage(ActivityInsightsDataModel? data)
    {
        if (data == null)
            return Text(ResourceStrings.ActivityInsightsEmpty, "No shifts or recurring patterns met the evidence threshold in this window.");

        if (data.ValidDaysInWindow < 5)
        {
            var template = Text(
                ResourceStrings.ActivityInsightsInsufficientSamples,
                "Only {0} complete observed days in this window; at least 5 are needed for verifiable observations.");
            return string.Format(CultureInfo.CurrentCulture, template, data.ValidDaysInWindow);
        }

        return Text(
            ResourceStrings.ActivityInsightsEmpty,
            "No shifts or recurring patterns met the evidence threshold in this window.");
    }

    private static ActivityInsightCardModel FormatCard(ActivityInsightItemDataModel item)
    {
        var (title, summary, badge, colorHex) = item.Kind switch
        {
            "first_use_shift" => FormatFirstUseShift(item),
            "recurring_slot" => FormatRecurringSlot(item),
            "category_allocation_shift" => FormatCategoryAllocationShift(item),
            _ => (item.Kind, string.Empty, Text(ResourceStrings.ActivityInsightsBadgeChange, "Recent change"), "#78A0F0")
        };

        var windowCaption = FormatWindowCaption(item);
        var exclusionCaption = item.ExcludedReasons.Contains("incomplete_today", StringComparer.Ordinal)
            ? Text(ResourceStrings.ActivityInsightsExcludedToday, "Incomplete today was excluded to avoid truncation bias.")
            : string.Empty;

        var detailText = string.IsNullOrEmpty(exclusionCaption)
            ? windowCaption
            : $"{windowCaption} · {exclusionCaption}";

        var evidenceValues = item.EvidenceDays.Select(d => d.Value).ToList();
        var maxVal = evidenceValues.Count > 0 ? evidenceValues.Max() : 1.0;
        var minVal = item.Kind == "first_use_shift" && evidenceValues.Count > 0
            ? Math.Max(0, evidenceValues.Min() - 20.0)
            : 0.0;
        var span = Math.Max(1.0, maxVal - minVal);

        var evidenceDays = item.EvidenceDays
            .Select(day =>
            {
                var ratio = Math.Clamp((day.Value - minVal) / span, 0.08, 1.0);
                return FormatEvidenceDay(item.Kind, day, ratio, colorHex);
            })
            .ToList();

        var chartBars = item.EvidenceDays
            .Select(day =>
            {
                var ratio = Math.Clamp((day.Value - minVal) / span, 0.12, 1.0);
                var valLabel = item.Kind == "first_use_shift"
                    ? FormatMinutesOfDay(day.Value)
                    : InsightBuilder.FormatDuration(day.Value * 60.0);
                return new ActivityInsightBarModel
                {
                    HeightPx = Math.Round(6.0 + ratio * 38.0, 1),
                    ColorHex = colorHex,
                    Tooltip = $"{ParseDate(day.Date):MM/dd} · {valLabel}"
                };
            })
            .ToList();

        var axisStart = evidenceDays.Count > 0 ? FormatShortDate(item.EvidenceDays[0].Date) : FormatShortDate(item.WindowStart);
        var axisEnd = evidenceDays.Count > 0 ? FormatShortDate(item.EvidenceDays[^1].Date) : FormatShortDate(item.WindowEnd);

        return new ActivityInsightCardModel
        {
            Id = item.Id,
            Kind = item.Kind,
            BadgeLabel = badge,
            AccentColorHex = colorHex,
            Title = title,
            Summary = summary,
            DetailText = detailText,
            WindowCaption = windowCaption,
            ExclusionCaption = exclusionCaption,
            AxisStartLabel = axisStart,
            AxisEndLabel = axisEnd,
            ChartBars = chartBars,
            EvidenceDays = evidenceDays
        };
    }

    private static (string Title, string Summary, string Badge, string ColorHex) FormatFirstUseShift(ActivityInsightItemDataModel item)
    {
        var delta = item.DeltaValue ?? 0;
        var isEarlier = delta < 0;
        var title = isEarlier
            ? Text(ResourceStrings.ActivityInsightsFirstUseEarlierTitle, "First recorded computer use shifted earlier")
            : Text(ResourceStrings.ActivityInsightsFirstUseLaterTitle, "First recorded computer use shifted later");

        var direction = isEarlier
            ? Text(ResourceStrings.ActivityInsightsEarlier, "earlier by")
            : Text(ResourceStrings.ActivityInsightsLater, "later by");

        var summaryTemplate = Text(
            ResourceStrings.ActivityInsightsFirstUseSummary,
            "{0} weekday-matched pairs: averaged {2} vs. prior {1} ({3} {4} min).");
        var summary = string.Format(
            CultureInfo.CurrentCulture,
            summaryTemplate,
            item.MatchedDays,
            FormatMinutesOfDay(item.BaselineValue ?? 0),
            FormatMinutesOfDay(item.CurrentValue),
            direction,
            Math.Round(Math.Abs(delta), 0, MidpointRounding.AwayFromZero));

        return (title, summary, Text(ResourceStrings.ActivityInsightsBadgeChange, "Recent change"), "#78A0F0");
    }

    private static (string Title, string Summary, string Badge, string ColorHex) FormatRecurringSlot(ActivityInsightItemDataModel item)
    {
        var slotLabel = FormatSlot(item.Slot);
        var categoryName = string.IsNullOrWhiteSpace(item.CategoryName)
            ? Text(ResourceStrings.ActivityReviewUnknownCategory, "Uncategorized")
            : item.CategoryName!;

        var titleTemplate = Text(
            ResourceStrings.ActivityInsightsRecurringTitle,
            "{3} appeared in {1} of {0} observed days ({2})");
        var title = string.Format(
            CultureInfo.CurrentCulture,
            titleTemplate,
            item.SampleDays,
            item.MatchedDays,
            slotLabel,
            categoryName);

        var summaryTemplate = Text(
            ResourceStrings.ActivityInsightsRecurringSummary,
            "Across {0} complete days, {1} days had at least 10 min of {2} in this slot (avg {3} min on matched days).");
        var summary = string.Format(
            CultureInfo.CurrentCulture,
            summaryTemplate,
            item.SampleDays,
            item.MatchedDays,
            categoryName,
            Math.Round(item.CurrentValue, 0, MidpointRounding.AwayFromZero));

        var color = DailyActivityBuilder.ResolveCategoryColorHex((int)(item.CategoryId ?? 1), categoryName);
        return (title, summary, Text(ResourceStrings.ActivityInsightsBadgeHabit, "Activity habit"), color);
    }

    private static (string Title, string Summary, string Badge, string ColorHex) FormatCategoryAllocationShift(ActivityInsightItemDataModel item)
    {
        var slotLabel = FormatSlot(item.Slot);
        var categoryName = string.IsNullOrWhiteSpace(item.CategoryName)
            ? Text(ResourceStrings.ActivityReviewUnknownCategory, "Uncategorized")
            : item.CategoryName!;
        var delta = item.DeltaValue ?? 0;
        var absDelta = Math.Round(Math.Abs(delta), 0, MidpointRounding.AwayFromZero);

        var titleTemplate = delta >= 0
            ? Text(ResourceStrings.ActivityInsightsCategoryUpTitle, "{1} ({0}) increased by {2} min/day")
            : Text(ResourceStrings.ActivityInsightsCategoryDownTitle, "{1} ({0}) decreased by {2} min/day");

        var title = string.Format(
            CultureInfo.CurrentCulture,
            titleTemplate,
            slotLabel,
            categoryName,
            absDelta);

        var summaryTemplate = Text(
            ResourceStrings.ActivityInsightsCategoryShiftSummary,
            "Current window averaged {1} min/day vs. prior {0} min/day ({2} vs. {3} valid days).");
        var summary = string.Format(
            CultureInfo.CurrentCulture,
            summaryTemplate,
            Math.Round(item.BaselineValue ?? 0, 0, MidpointRounding.AwayFromZero),
            Math.Round(item.CurrentValue, 0, MidpointRounding.AwayFromZero),
            item.SampleDays,
            item.BaselineSampleDays);

        var color = DailyActivityBuilder.ResolveCategoryColorHex((int)(item.CategoryId ?? 1), categoryName);
        return (title, summary, Text(ResourceStrings.ActivityInsightsBadgeAllocation, "Time allocation"), color);
    }

    private static string FormatWindowCaption(ActivityInsightItemDataModel item)
    {
        var windowStart = FormatShortDate(item.WindowStart);
        var windowEnd = FormatShortDate(item.WindowEnd);
        if (!string.IsNullOrWhiteSpace(item.BaselineStart) && !string.IsNullOrWhiteSpace(item.BaselineEnd))
        {
            var template = Text(
                ResourceStrings.ActivityInsightsWindowWithBaselineCaption,
                "Window: {0} – {1} (baseline {2} – {3}) · {4} sample days");
            return string.Format(
                CultureInfo.CurrentCulture,
                template,
                windowStart,
                windowEnd,
                FormatShortDate(item.BaselineStart!),
                FormatShortDate(item.BaselineEnd!),
                item.SampleDays);
        }

        var simpleTemplate = Text(
            ResourceStrings.ActivityInsightsWindowCaption,
            "Window: {0} – {1} · {2} valid days");
        return string.Format(
            CultureInfo.CurrentCulture,
            simpleTemplate,
            windowStart,
            windowEnd,
            item.SampleDays);
    }

    private static ActivityInsightEvidenceDayModel FormatEvidenceDay(
        string kind,
        ActivityInsightEvidenceDayDataModel day,
        double meterRatio,
        string colorHex)
    {
        var parsedDate = ParseDate(day.Date);
        var dateLabel = parsedDate.ToString("MM/dd ddd", CultureInfo.CurrentCulture);
        var valueLabel = kind == "first_use_shift"
            ? FormatMinutesOfDay(day.Value)
            : InsightBuilder.FormatDuration(day.Value * 60.0);

        var baselineLabel = string.Empty;
        if (kind == "first_use_shift" && day.BaselineValue.HasValue && !string.IsNullOrWhiteSpace(day.BaselineDate))
        {
            var baseDate = ParseDate(day.BaselineDate!);
            baselineLabel = $"{baseDate:MM/dd} {FormatMinutesOfDay(day.BaselineValue.Value)}";
        }

        var sessionTemplate = Text(ResourceStrings.ActivityInsightsSessionCount, "{0} sessions");
        return new ActivityInsightEvidenceDayModel
        {
            Date = parsedDate,
            DateLabel = dateLabel,
            ValueLabel = valueLabel,
            BaselineLabel = baselineLabel,
            SessionCountLabel = string.Format(CultureInfo.CurrentCulture, sessionTemplate, day.SessionCount),
            JumpHint = Text(ResourceStrings.ActivityInsightsJumpHint, "Open day →"),
            MeterRatio = meterRatio,
            AccentColorHex = colorHex
        };
    }

    private static string FormatSlot(string? slot) => slot switch
    {
        "morning" => Text(ResourceStrings.ActivityInsightsSlotMorning, "morning"),
        "afternoon" => Text(ResourceStrings.ActivityInsightsSlotAfternoon, "afternoon"),
        "evening" => Text(ResourceStrings.ActivityInsightsSlotEvening, "evening"),
        "night" => Text(ResourceStrings.ActivityInsightsSlotNight, "night"),
        "all_day" => Text(ResourceStrings.ActivityInsightsSlotAllDay, "all day"),
        _ => slot ?? string.Empty
    };

    public static string FormatMinutesOfDay(double minutesOfDay)
    {
        var clamped = Math.Clamp(minutesOfDay, 0, 1439.9);
        var totalMinutes = (int)Math.Round(clamped, MidpointRounding.AwayFromZero);
        if (totalMinutes >= 1440) totalMinutes = 1439;
        var hours = totalMinutes / 60;
        var mins = totalMinutes % 60;
        return $"{hours:D2}:{mins:D2}";
    }

    private static DateTime ParseDate(string raw)
    {
        if (DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
            return exact.Date;
        return DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed.Date
            : DateTime.Now.Date;
    }

    private static string FormatShortDate(string raw) => ParseDate(raw).ToString("MM/dd", CultureInfo.CurrentCulture);

    private static string Text(string resourceValue, string fallback) =>
        string.IsNullOrEmpty(resourceValue) ? fallback : resourceValue;
}
