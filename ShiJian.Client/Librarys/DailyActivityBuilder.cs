using System;
using System.Collections.Generic;
using System.Linq;
using ShiJian.Client.Models;
using ShiJian.Client.Shared.Models;

namespace ShiJian.Client.Librarys;

public static class DailyActivityBuilder
{
    private const int ActivityGapLimitSeconds = 15 * 60;
    private const int SameApplicationGapLimitSeconds = 60;
    private const int ActivityInterruptionLimitSeconds = 10 * 60;
    private const int ActivityInterruptionSpanLimitSeconds = 12 * 60;

    public static List<DailyActivityGroupModel> Build(IReadOnlyList<AppSessionModel> sessions)
    {
        var ordered = sessions
            .Where(session => session.Duration > 0 && session.EndTime > session.StartTime)
            .OrderBy(session => session.StartTime)
            .ThenBy(session => session.ID)
            .ToList();

        var groups = new List<DailyActivityGroupModel>();
        var groupStart = 0;

        while (groupStart < ordered.Count)
        {
            var groupEnd = FindActivityEnd(ordered, groupStart);

            var groupSessions = ordered.GetRange(groupStart, groupEnd - groupStart);
            var children = BuildApplications(groupSessions);
            var start = groupSessions[0].StartTime;
            var end = groupSessions[^1].EndTime;
            var activeSeconds = children.Sum(item => item.ActiveSeconds);
            var gapSeconds = Math.Max(0, (long)(end - start).TotalSeconds - activeSeconds);

            groups.Add(new DailyActivityGroupModel
            {
                Name = groupSessions[0].AppModel?.Category?.Name ?? UnknownCategoryLabel(),
                StartTime = ToLocal(start),
                EndTime = ToLocal(end),
                ActiveSeconds = activeSeconds,
                GapSeconds = gapSeconds,
                DurationText = InsightBuilder.FormatDuration(activeSeconds),
                GapText = string.Format(ResourceStrings.ActivityReviewGap,
                    InsightBuilder.FormatDuration(gapSeconds)),
                HasGap = gapSeconds > 0,
                AppCount = children.Select(child => child.Name).Distinct(StringComparer.Ordinal).Count(),
                SessionCount = groupSessions.Count,
                ActivityCountText = string.Format(ResourceStrings.ActivityReviewAppCount,
                    children.Select(child => child.Name).Distinct(StringComparer.Ordinal).Count())
                                    + " · "
                                    + string.Format(ResourceStrings.ActivityReviewSessionCount, groupSessions.Count),
                CategoryId = groupSessions[0].AppModel?.CategoryID ?? 0,
                Children = children
            });

            groupStart = groupEnd;
        }

        return groups;
    }

    private static List<DailyActivityAppModel> BuildApplications(IReadOnlyList<AppSessionModel> sessions)
    {
        var children = new List<DailyActivityAppModel>();
        var start = 0;

        while (start < sessions.Count)
        {
            var app = sessions[start].AppModel;
            var name = app?.GetDisplayName() ?? ResourceStrings.ActivityReviewUnknownApplication;
            var end = start + 1;
            while (end < sessions.Count
                   && sessions[end].AppModelID == sessions[end - 1].AppModelID
                   && (sessions[end].StartTime - sessions[end - 1].EndTime).TotalSeconds
                   <= SameApplicationGapLimitSeconds)
                end++;

            var appSessions = sessions.Skip(start).Take(end - start).ToList();
            var appStart = appSessions[0].StartTime;
            var appEnd = appSessions[^1].EndTime;
            var activeSeconds = appSessions.Sum(item => (long)item.Duration);
            var gapSeconds = Math.Max(0, (long)(appEnd - appStart).TotalSeconds - activeSeconds);

            children.Add(new DailyActivityAppModel
            {
                Name = name,
                CategoryName = app?.Category?.Name ?? ResourceStrings.ActivityReviewUnknownCategory,
                StartTime = ToLocal(appStart),
                EndTime = ToLocal(appEnd),
                ActiveSeconds = activeSeconds,
                GapSeconds = gapSeconds,
                DurationText = InsightBuilder.FormatDuration(activeSeconds),
                GapText = string.Format(ResourceStrings.ActivityReviewGap,
                    InsightBuilder.FormatDuration(gapSeconds)),
                HasGap = gapSeconds > 0,
                Sessions = appSessions.Select(item => new DailyActivitySessionModel
                {
                    Interval = FormatInterval(item.StartTime, item.EndTime),
                    Duration = InsightBuilder.FormatDuration(item.Duration),
                    ApplicationName = item.AppModel?.GetDisplayName()
                                      ?? ResourceStrings.ActivityReviewUnknownApplication
                }).ToList()
            });

            start = end;
        }

        return children;
    }

    private static bool CanJoinActivity(AppSessionModel previous, AppSessionModel current)
    {
        var previousCategory = previous.AppModel?.CategoryID ?? 0;
        var currentCategory = current.AppModel?.CategoryID ?? 0;
        var gapSeconds = (current.StartTime - previous.EndTime).TotalSeconds;

        return previousCategory > 0
               && previousCategory == currentCategory
               && gapSeconds is >= 0 and <= ActivityGapLimitSeconds;
    }

    private static int FindActivityEnd(IReadOnlyList<AppSessionModel> sessions, int start)
    {
        var categoryId = sessions[start].AppModel?.CategoryID ?? 0;
        if (categoryId == 0) return start + 1;

        var end = start + 1;
        while (end < sessions.Count)
        {
            if (CategoryId(sessions[end]) == categoryId)
            {
                var gapSeconds = (sessions[end].StartTime - sessions[end - 1].EndTime).TotalSeconds;
                if (gapSeconds is >= 0 and <= ActivityGapLimitSeconds)
                {
                    end++;
                    continue;
                }

                break;
            }

            var interruptionStart = end;
            var interruptionSeconds = 0;
            var returnsAt = end;
            while (returnsAt < sessions.Count && CategoryId(sessions[returnsAt]) != categoryId)
            {
                interruptionSeconds += sessions[returnsAt].Duration;
                returnsAt++;
            }

            if (returnsAt < sessions.Count
                && interruptionSeconds <= ActivityInterruptionLimitSeconds
                && (sessions[returnsAt].EndTime - sessions[interruptionStart].StartTime).TotalSeconds
                <= ActivityInterruptionSpanLimitSeconds
                && (sessions[returnsAt].StartTime - sessions[returnsAt - 1].EndTime).TotalSeconds
                is >= 0 and <= ActivityGapLimitSeconds)
            {
                end = returnsAt + 1;
                continue;
            }

            break;
        }

        return end;
    }

    private static int CategoryId(AppSessionModel session) => session.AppModel?.CategoryID ?? 0;

    private static DateTime ToLocal(DateTime time) => time.Kind switch
    {
        DateTimeKind.Utc => time.ToLocalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(time, DateTimeKind.Local),
        _ => time
    };

    private static string FormatInterval(DateTime start, DateTime end)
    {
        var localStart = start.ToLocalTime();
        var localEnd = end.ToLocalTime();
        return $"{localStart:HH:mm} – {localEnd:HH:mm}";
    }

    private static string UnknownCategoryLabel() => ResourceStrings.ActivityReviewUnknownCategory;
}
