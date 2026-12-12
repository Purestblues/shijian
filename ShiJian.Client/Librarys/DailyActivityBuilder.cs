using System;
using System.Collections.Generic;
using System.Linq;
using ShiJian.Client.Models;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Entity;

namespace ShiJian.Client.Librarys;

public static class DailyActivityBuilder
{
    public const int OverrideMaskName = 1;
    public const int OverrideMaskCategory = 2;
    public const int OverrideMaskNote = 4;
    public const int OverrideMaskStructure = 8;

    private const int ActivityGapLimitSeconds = 15 * 60;
    private const int SameApplicationGapLimitSeconds = 60;
    private const int ActivityInterruptionLimitSeconds = 10 * 60;
    private const int ActivityInterruptionSpanLimitSeconds = 12 * 60;

    public static string ComputeStableSourceKey(AppSessionModel session)
    {
        var appName = session.AppModel?.Name?.Trim();
        var identity = string.IsNullOrEmpty(appName)
            ? $"id:{session.AppModelID}"
            : appName.ToLowerInvariant();
        var startUtc = ToUtc(session.StartTime);
        var endUtc = ToUtc(session.EndTime);
        var startSec = new DateTimeOffset(startUtc).ToUnixTimeSeconds();
        var endSec = new DateTimeOffset(endUtc).ToUnixTimeSeconds();
        return $"app_session:{identity}|{startSec}|{endSec}";
    }

    public static List<DailyActivityGroupModel> Build(IReadOnlyList<AppSessionModel> sessions) =>
        BuildWithEdits(sessions, null).Groups;

    public static DailyActivityBuildResult BuildWithEdits(
        IReadOnlyList<AppSessionModel> sessions,
        IReadOnlyList<ActivityEditGroupDataModel>? edits,
        IReadOnlyList<WindowTitleSegmentDataModel>? titleSegments = null)
    {
        var ordered = sessions
            .Where(session => session.Duration > 0 && session.EndTime > session.StartTime)
            .OrderBy(session => session.StartTime)
            .ThenBy(session => session.ID)
            .ToList();

        if (edits == null || edits.Count == 0)
        {
            var autoGroups = BuildAutomaticGroups(ordered, titleSegments);
            FinalizeIndices(autoGroups);
            return new DailyActivityBuildResult
            {
                Groups = autoGroups,
                StaleSourceCount = 0
            };
        }

        var sessionByKey = new Dictionary<string, AppSessionModel>(StringComparer.Ordinal);
        foreach (var session in ordered)
        {
            var key = ComputeStableSourceKey(session);
            sessionByKey.TryAdd(key, session);
        }

        var usedKeys = new HashSet<string>(StringComparer.Ordinal);
        var staleCount = 0;
        var groups = new List<DailyActivityGroupModel>();

        foreach (var editGroup in edits.OrderBy(g => g.SortOrder))
        {
            var matchedSessions = new List<AppSessionModel>();
            foreach (var rawKey in editGroup.SourceKeys)
            {
                var key = rawKey.Trim();
                if (string.IsNullOrEmpty(key)) continue;

                if (sessionByKey.TryGetValue(key, out var session))
                {
                    if (usedKeys.Add(key))
                        matchedSessions.Add(session);
                }
                else
                {
                    staleCount++;
                }
            }

            if (matchedSessions.Count == 0) continue;

            matchedSessions.Sort((a, b) =>
            {
                var cmp = a.StartTime.CompareTo(b.StartTime);
                return cmp != 0 ? cmp : a.ID.CompareTo(b.ID);
            });

            groups.Add(CreateGroupFromSessions(matchedSessions, editGroup, titleSegments));
        }

        var remaining = ordered
            .Where(session => !usedKeys.Contains(ComputeStableSourceKey(session)))
            .ToList();

        if (remaining.Count > 0)
            groups.AddRange(BuildAutomaticGroups(remaining, titleSegments));

        groups.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
        FinalizeIndices(groups);

        return new DailyActivityBuildResult
        {
            Groups = groups,
            StaleSourceCount = staleCount
        };
    }

    public static List<ActivityEditGroupDataModel> BuildEditsWithUpdate(
        IReadOnlyList<DailyActivityGroupModel> groups,
        int groupIndex,
        string? newName,
        int? categoryId,
        string? categoryName,
        string? note)
    {
        var edits = ToEditGroups(groups);
        if (groupIndex < 0 || groupIndex >= edits.Count) return edits;

        var target = edits[groupIndex];
        var structureMask = target.OverrideMask & OverrideMaskStructure;
        var mask = structureMask;

        var trimmedName = newName?.Trim();
        if (!string.IsNullOrEmpty(trimmedName))
        {
            target.DisplayName = trimmedName;
            mask |= OverrideMaskName;
        }
        else
        {
            target.DisplayName = null;
        }

        if (categoryId is > 0)
        {
            target.CategoryId = categoryId.Value;
            target.CategoryName = string.IsNullOrWhiteSpace(categoryName) ? target.CategoryName : categoryName.Trim();
            mask |= OverrideMaskCategory;
        }
        else
        {
            target.CategoryId = null;
            target.CategoryName = null;
        }

        var trimmedNote = note?.Trim();
        if (!string.IsNullOrEmpty(trimmedNote))
        {
            target.Note = trimmedNote;
            mask |= OverrideMaskNote;
        }
        else
        {
            target.Note = null;
        }

        target.OverrideMask = mask;
        return ReindexSortOrder(edits);
    }

    public static List<ActivityEditGroupDataModel> BuildEditsWithSplit(
        IReadOnlyList<DailyActivityGroupModel> groups,
        int groupIndex,
        int splitBeforeChildIndex)
    {
        var edits = ToEditGroups(groups);
        if (groupIndex < 0 || groupIndex >= groups.Count) return edits;

        var group = groups[groupIndex];
        if (splitBeforeChildIndex <= 0 || splitBeforeChildIndex >= group.Children.Count) return edits;

        var firstKeys = group.Children
            .Take(splitBeforeChildIndex)
            .SelectMany(child => child.SourceKeys)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var secondKeys = group.Children
            .Skip(splitBeforeChildIndex)
            .SelectMany(child => child.SourceKeys)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (firstKeys.Count == 0 || secondKeys.Count == 0) return edits;

        var firstEdit = edits[groupIndex];
        firstEdit.SourceKeys = firstKeys;
        firstEdit.OverrideMask |= OverrideMaskStructure;

        var secondEdit = new ActivityEditGroupDataModel
        {
            SortOrder = groupIndex + 1,
            DisplayName = null,
            CategoryId = null,
            CategoryName = null,
            Note = null,
            OverrideMask = OverrideMaskStructure,
            SourceKeys = secondKeys
        };

        edits.Insert(groupIndex + 1, secondEdit);
        return ReindexSortOrder(edits);
    }

    public static List<ActivityEditGroupDataModel> BuildEditsWithMergeNext(
        IReadOnlyList<DailyActivityGroupModel> groups,
        int firstGroupIndex)
    {
        var edits = ToEditGroups(groups);
        if (firstGroupIndex < 0 || firstGroupIndex >= edits.Count - 1) return edits;

        var first = edits[firstGroupIndex];
        var second = edits[firstGroupIndex + 1];

        var mergedKeys = first.SourceKeys
            .Concat(second.SourceKeys)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var mergedNote = MergeNotes(first.Note, second.Note);
        first.SourceKeys = mergedKeys;
        first.Note = mergedNote;
        first.OverrideMask |= OverrideMaskStructure;
        if (!string.IsNullOrWhiteSpace(mergedNote))
            first.OverrideMask |= OverrideMaskNote;

        edits.RemoveAt(firstGroupIndex + 1);
        return ReindexSortOrder(edits);
    }

    public static List<ActivityEditGroupDataModel> BuildEditsWithResetGroup(
        IReadOnlyList<DailyActivityGroupModel> groups,
        int groupIndex)
    {
        var edits = ToEditGroups(groups);
        if (groupIndex < 0 || groupIndex >= edits.Count) return edits;

        var target = edits[groupIndex];
        target.DisplayName = null;
        target.CategoryId = null;
        target.CategoryName = null;
        target.Note = null;
        target.OverrideMask &= OverrideMaskStructure;
        return ReindexSortOrder(edits);
    }

    private static List<ActivityEditGroupDataModel> ToEditGroups(IReadOnlyList<DailyActivityGroupModel> groups)
    {
        var edits = new List<ActivityEditGroupDataModel>(groups.Count);
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var keys = group.SourceKeys.Count > 0
                ? group.SourceKeys.ToList()
                : group.Children.SelectMany(c => c.SourceKeys).Distinct(StringComparer.Ordinal).ToList();

            edits.Add(new ActivityEditGroupDataModel
            {
                SortOrder = i,
                DisplayName = (group.OverrideMask & OverrideMaskName) != 0 ? group.Name : null,
                CategoryId = (group.OverrideMask & OverrideMaskCategory) != 0 && group.CategoryId > 0
                    ? group.CategoryId
                    : null,
                CategoryName = (group.OverrideMask & OverrideMaskCategory) != 0 && !string.IsNullOrWhiteSpace(group.CategoryName)
                    ? group.CategoryName
                    : null,
                Note = (group.OverrideMask & OverrideMaskNote) != 0 && !string.IsNullOrWhiteSpace(group.Note)
                    ? group.Note
                    : null,
                OverrideMask = group.OverrideMask,
                SourceKeys = keys
            });
        }
        return edits;
    }

    private static List<ActivityEditGroupDataModel> ReindexSortOrder(List<ActivityEditGroupDataModel> edits)
    {
        for (var i = 0; i < edits.Count; i++)
            edits[i].SortOrder = i;
        return edits;
    }

    private static string? MergeNotes(string? first, string? second)
    {
        var a = first?.Trim();
        var b = second?.Trim();
        if (string.IsNullOrEmpty(a)) return string.IsNullOrEmpty(b) ? null : b;
        if (string.IsNullOrEmpty(b) || string.Equals(a, b, StringComparison.Ordinal)) return a;
        return $"{a}\n{b}";
    }

    private static List<DailyActivityGroupModel> BuildAutomaticGroups(
        IReadOnlyList<AppSessionModel> ordered,
        IReadOnlyList<WindowTitleSegmentDataModel>? titleSegments)
    {
        var groups = new List<DailyActivityGroupModel>();
        var groupStart = 0;

        while (groupStart < ordered.Count)
        {
            var groupEnd = FindActivityEnd(ordered, groupStart);
            var groupSessions = ordered.Skip(groupStart).Take(groupEnd - groupStart).ToList();
            groups.Add(CreateGroupFromSessions(groupSessions, null, titleSegments));
            groupStart = groupEnd;
        }

        return groups;
    }

    private static DailyActivityGroupModel CreateGroupFromSessions(
        IReadOnlyList<AppSessionModel> groupSessions,
        ActivityEditGroupDataModel? editGroup,
        IReadOnlyList<WindowTitleSegmentDataModel>? titleSegments)
    {
        var children = BuildApplications(groupSessions, titleSegments);
        var start = groupSessions[0].StartTime;
        var end = groupSessions[^1].EndTime;
        var activeSeconds = children.Sum(item => item.ActiveSeconds);
        var gapSeconds = Math.Max(0, (long)(end - start).TotalSeconds - activeSeconds);

        var defaultCategory = groupSessions[0].AppModel?.Category;
        var defaultCategoryId = groupSessions[0].AppModel?.CategoryID ?? 0;
        var defaultCategoryName = defaultCategory?.Name ?? UnknownCategoryLabel();

        var overrideMask = editGroup?.OverrideMask ?? 0;
        var hasCustomCategory = (overrideMask & OverrideMaskCategory) != 0 && editGroup?.CategoryId is > 0;
        var categoryId = hasCustomCategory ? (int)editGroup!.CategoryId!.Value : defaultCategoryId;
        var categoryName = hasCustomCategory && !string.IsNullOrWhiteSpace(editGroup!.CategoryName)
            ? editGroup.CategoryName!
            : defaultCategoryName;

        var hasCustomName = (overrideMask & OverrideMaskName) != 0 && !string.IsNullOrWhiteSpace(editGroup?.DisplayName);
        var name = hasCustomName
            ? editGroup!.DisplayName!
            : hasCustomCategory && !string.IsNullOrWhiteSpace(editGroup?.CategoryName)
                ? editGroup!.CategoryName!
                : defaultCategoryName;

        var note = (overrideMask & OverrideMaskNote) != 0 && !string.IsNullOrWhiteSpace(editGroup?.Note)
            ? editGroup!.Note!
            : string.Empty;

        var appCount = children.Select(child => child.Name).Distinct(StringComparer.Ordinal).Count();
        var countText = string.Format(Text(ResourceStrings.ActivityReviewAppCount, "{0} apps"), appCount)
                        + " · "
                        + string.Format(Text(ResourceStrings.ActivityReviewSessionCount, "{0} sessions"), groupSessions.Count);

        return new DailyActivityGroupModel
        {
            Name = name,
            StartTime = ToLocal(start),
            EndTime = ToLocal(end),
            ActiveSeconds = activeSeconds,
            GapSeconds = gapSeconds,
            DurationText = InsightBuilder.FormatDuration(activeSeconds),
            GapText = string.Format(Text(ResourceStrings.ActivityReviewGap, "{0} gap"),
                InsightBuilder.FormatDuration(gapSeconds)),
            HasGap = gapSeconds > 0,
            AppCount = appCount,
            SessionCount = groupSessions.Count,
            ActivityCountText = countText,
            CategoryId = categoryId,
            CategoryName = categoryName,
            Note = note,
            OverrideMask = overrideMask,
            SourceKeys = groupSessions.Select(ComputeStableSourceKey).ToList(),
            Children = children
        };
    }

    private static void FinalizeIndices(List<DailyActivityGroupModel> groups)
    {
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            group.GroupIndex = i;
            group.CanMergeWithNext = i < groups.Count - 1;
            for (var c = 0; c < group.Children.Count; c++)
            {
                group.Children[c].GroupIndex = i;
                group.Children[c].ChildIndex = c;
            }
        }
    }

    private static List<DailyActivityAppModel> BuildApplications(
        IReadOnlyList<AppSessionModel> sessions,
        IReadOnlyList<WindowTitleSegmentDataModel>? titleSegments)
    {
        var children = new List<DailyActivityAppModel>();
        var start = 0;

        while (start < sessions.Count)
        {
            var app = sessions[start].AppModel;
            var name = app?.GetDisplayName() ?? Text(ResourceStrings.ActivityReviewUnknownApplication, "Unknown app");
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
                CategoryName = app?.Category?.Name ?? UnknownCategoryLabel(),
                StartTime = ToLocal(appStart),
                EndTime = ToLocal(appEnd),
                ActiveSeconds = activeSeconds,
                GapSeconds = gapSeconds,
                DurationText = InsightBuilder.FormatDuration(activeSeconds),
                GapText = string.Format(Text(ResourceStrings.ActivityReviewGap, "{0} gap"),
                    InsightBuilder.FormatDuration(gapSeconds)),
                HasGap = gapSeconds > 0,
                SourceKeys = appSessions.Select(ComputeStableSourceKey).ToList(),
                Sessions = appSessions.Select(item => new DailyActivitySessionModel
                {
                    Interval = FormatInterval(item.StartTime, item.EndTime),
                    Duration = InsightBuilder.FormatDuration(item.Duration),
                    ApplicationName = item.AppModel?.GetDisplayName()
                                      ?? Text(ResourceStrings.ActivityReviewUnknownApplication, "Unknown app"),
                    TitleHint = ResolveSessionTitleHint(item, titleSegments)
                }).ToList()
            });

            start = end;
        }

        return children;
    }

    private static string ResolveSessionTitleHint(
        AppSessionModel session,
        IReadOnlyList<WindowTitleSegmentDataModel>? titleSegments)
    {
        if (titleSegments == null || titleSegments.Count == 0)
            return string.Empty;

        var startUtc = ToUtc(session.StartTime);
        var endUtc = ToUtc(session.EndTime);
        var matches = new List<string>(2);

        foreach (var seg in titleSegments)
        {
            if (seg.AppModelId != session.AppModelID || string.IsNullOrWhiteSpace(seg.Title))
                continue;
            var segStart = ToUtc(seg.StartTime);
            var segEnd = ToUtc(seg.EndTime);
            if (segEnd < startUtc || segStart > endUtc)
                continue;

            var trimmed = seg.Title.Trim();
            if (!matches.Contains(trimmed, StringComparer.Ordinal))
            {
                matches.Add(trimmed);
                if (matches.Count >= 2) break;
            }
        }

        return matches.Count == 0 ? string.Empty : string.Join(" · ", matches);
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

    private static DateTime ToUtc(DateTime time) => time.Kind switch
    {
        DateTimeKind.Utc => time,
        DateTimeKind.Local => time.ToUniversalTime(),
        _ => DateTime.SpecifyKind(time, DateTimeKind.Utc)
    };

    private static DateTime ToLocal(DateTime time) => time.Kind switch
    {
        DateTimeKind.Utc => time.ToLocalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(time, DateTimeKind.Local),
        _ => time
    };

    private static string FormatInterval(DateTime start, DateTime end)
    {
        var localStart = ToLocal(start);
        var localEnd = ToLocal(end);
        return $"{localStart:HH:mm} – {localEnd:HH:mm}";
    }

    private static string UnknownCategoryLabel() =>
        Text(ResourceStrings.ActivityReviewUnknownCategory, "Uncategorized");

    private static string Text(string value, string fallback) =>
        string.IsNullOrEmpty(value) ? fallback : value;
}
