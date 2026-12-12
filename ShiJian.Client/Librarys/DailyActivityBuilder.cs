using System;
using System.Collections.Generic;
using System.Globalization;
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

    private static readonly string[] NordCategoryPalette =
    [
        "#78A0F0", // Frost Blue
        "#4D968E", // Aurora Teal
        "#B48EAD", // Aurora Violet
        "#D08770", // Aurora Orange
        "#5E81AC", // Frost Slate
        "#EBCB8B", // Aurora Sun
        "#A3BE8C", // Aurora Green
        "#88C0D0"  // Frost Cyan
    ];

    public static string ResolveCategoryColorHex(int categoryId, string? categoryName)
    {
        if (categoryId <= 0)
            return "#8C97AB";
        var idx = Math.Abs(categoryId - 1) % NordCategoryPalette.Length;
        if (!string.IsNullOrWhiteSpace(categoryName))
        {
            var trimmed = categoryName.Trim();
            if (trimmed.Contains("设计", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("Design", StringComparison.OrdinalIgnoreCase))
                return "#4D968E";
            if (trimmed.Contains("娱乐", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("影音", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("Video", StringComparison.OrdinalIgnoreCase))
                return "#B48EAD";
            if (trimmed.Contains("阅读", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("学习", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("Read", StringComparison.OrdinalIgnoreCase))
                return "#D08770";
            if (trimmed.Contains("文档", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("写作", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("Doc", StringComparison.OrdinalIgnoreCase))
                return "#5E81AC";
            if (trimmed.Contains("开发", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("代码", StringComparison.OrdinalIgnoreCase) || trimmed.Contains("Dev", StringComparison.OrdinalIgnoreCase))
                return "#78A0F0";
        }
        return NordCategoryPalette[idx];
    }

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
        IReadOnlyList<WindowTitleSegmentDataModel>? titleSegments = null,
        IReadOnlyDictionary<int, string>? categoryColorLookup = null,
        IReadOnlyList<WebActivitySegmentDataModel>? webSegments = null)
    {
        var ordered = sessions
            .Where(session => session.Duration > 0 && session.EndTime > session.StartTime)
            .OrderBy(session => session.StartTime)
            .ThenBy(session => session.ID)
            .ToList();

        var effectiveColorLookup = MergeCategoryColorLookups(ordered, categoryColorLookup);

        if (edits == null || edits.Count == 0)
        {
            var autoGroups = BuildAutomaticGroups(ordered, titleSegments);
            FinalizeIndices(autoGroups, effectiveColorLookup);
            var unmatchedAutoWeb = AttachWebSegmentsToGroups(autoGroups, webSegments);
            return new DailyActivityBuildResult
            {
                Groups = autoGroups,
                StaleSourceCount = 0,
                UnmatchedWebSegments = unmatchedAutoWeb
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
        FinalizeIndices(groups, effectiveColorLookup);
        var unmatchedWeb = AttachWebSegmentsToGroups(groups, webSegments);

        return new DailyActivityBuildResult
        {
            Groups = groups,
            StaleSourceCount = staleCount,
            UnmatchedWebSegments = unmatchedWeb
        };
    }

    public static ActivityHeroSummaryModel BuildHeroSummary(
        IReadOnlyList<DailyActivityGroupModel> groups,
        DateTime selectedDate,
        DateTime todayDate,
        DateTime nowLocal)
    {
        var isToday = selectedDate.Date == todayDate.Date;
        var periodWord = isToday
            ? Text(ResourceStrings.ActivityReviewToday, "Today")
            : Text(ResourceStrings.ActivityReviewThisDay, "This day");

        if (groups.Count == 0)
        {
            return new ActivityHeroSummaryModel
            {
                Eyebrow = isToday
                    ? string.Format(CultureInfo.CurrentCulture, Text(ResourceStrings.ActivityReviewHeroEyebrowToday, "{0} total 0m · up to {1}"), periodWord, nowLocal.ToString("HH:mm", CultureInfo.InvariantCulture))
                    : string.Format(CultureInfo.CurrentCulture, Text(ResourceStrings.ActivityReviewHeroEyebrowPast, "{0} total 0m · full day"), periodWord),
                Headline = Text(ResourceStrings.ActivityReviewHeroEmptyHeadline, "No recorded computer activity on this day"),
                Narrative = Text(ResourceStrings.ActivityReviewNoSessions, "No application sessions are available for this date."),
                HasData = false,
                CategorySlices = []
            };
        }

        var totalSeconds = groups.Sum(g => g.ActiveSeconds);
        var durationText = InsightBuilder.FormatDuration(totalSeconds);
        var cutoffText = isToday
            ? string.Format(CultureInfo.CurrentCulture, Text(ResourceStrings.ActivityReviewRecordedThrough, "up to {0}"), nowLocal.ToString("HH:mm", CultureInfo.InvariantCulture))
            : Text(ResourceStrings.ActivityReviewFullDayRecord, "full day record");

        var eyebrow = $"{periodWord} · {durationText} · {cutoffText}";

        var slices = groups
            .GroupBy(g => string.IsNullOrWhiteSpace(g.CategoryName) ? g.Name : g.CategoryName, StringComparer.Ordinal)
            .Select(g =>
            {
                var first = g.First();
                var secs = g.Sum(x => x.ActiveSeconds);
                return new ActivityCategorySliceModel
                {
                    Name = g.Key,
                    Seconds = secs,
                    DurationText = InsightBuilder.FormatDuration(secs),
                    ColorHex = first.AccentColorHex
                };
            })
            .OrderByDescending(s => s.Seconds)
            .ToList();

        string headline;
        if (slices.Count >= 2 && slices[0].Seconds * 2 <= totalSeconds)
        {
            headline = string.Format(
                CultureInfo.CurrentCulture,
                Text(ResourceStrings.ActivityReviewHeroMixedHeadline, "{0} focused on {1} and {2}"),
                periodWord,
                slices[0].Name,
                slices[1].Name);
        }
        else
        {
            headline = string.Format(
                CultureInfo.CurrentCulture,
                Text(ResourceStrings.ActivityReviewHeroMainHeadline, "{0} mainly spent on {1}"),
                periodWord,
                slices[0].Name);
        }

        var morningLabel = Text(ResourceStrings.ActivityInsightsSlotMorning, "Morning");
        var afternoonLabel = Text(ResourceStrings.ActivityInsightsSlotAfternoon, "Afternoon");
        var eveningLabel = Text(ResourceStrings.ActivityInsightsSlotEvening, "Evening");
        var thenJoiner = Text(ResourceStrings.ActivityReviewThenJoiner, ", then ");

        var periods = new (string Label, int StartHour, int EndHour)[]
        {
            (morningLabel, 0, 12),
            (afternoonLabel, 12, 18),
            (eveningLabel, 18, 24)
        };

        var clauses = new List<string>();
        foreach (var (label, startH, endH) in periods)
        {
            var periodGroups = groups
                .Where(g => g.StartTime.Hour >= startH && g.StartTime.Hour < endH)
                .Select(g => g.Name)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (periodGroups.Count == 0) continue;
            clauses.Add($"{label}: {string.Join(thenJoiner, periodGroups)}");
        }

        var narrative = clauses.Count > 0 ? string.Join(" · ", clauses) : string.Empty;

        return new ActivityHeroSummaryModel
        {
            Eyebrow = eyebrow,
            Headline = headline,
            Narrative = narrative,
            HasData = true,
            CategorySlices = slices
        };
    }

    public static List<DailyWebSegmentModel> BuildDailyWebSegments(
        IReadOnlyList<WebActivitySegmentDataModel>? webSegments)
    {
        if (webSegments == null || webSegments.Count == 0)
            return [];

        return webSegments
            .Where(seg => seg.Duration > 0)
            .OrderBy(seg => seg.StartTime)
            .ThenBy(seg => seg.Id)
            .Select(ToDailyWebSegmentModel)
            .ToList();
    }

    private static DailyWebSegmentModel ToDailyWebSegmentModel(WebActivitySegmentDataModel seg)
    {
        var localStart = ToLocal(seg.StartTime);
        var localEnd = ToLocal(seg.EndTime);
        var siteName = !string.IsNullOrWhiteSpace(seg.SiteName) ? seg.SiteName : seg.Domain;
        return new DailyWebSegmentModel
        {
            Interval = $"{localStart:HH:mm} – {localEnd:HH:mm}",
            SiteName = siteName,
            Title = seg.Title?.Trim() ?? string.Empty,
            Duration = InsightBuilder.FormatDuration(seg.Duration),
            ActiveSeconds = seg.Duration
        };
    }

    private static List<DailyWebSegmentModel> AttachWebSegmentsToGroups(
        List<DailyActivityGroupModel> groups,
        IReadOnlyList<WebActivitySegmentDataModel>? webSegments)
    {
        if (webSegments == null || webSegments.Count == 0)
            return [];

        var orderedSegments = webSegments
            .Where(seg => seg.Duration > 0)
            .OrderBy(seg => seg.StartTime)
            .ThenBy(seg => seg.Id)
            .ToList();

        if (groups.Count == 0)
            return orderedSegments.Select(ToDailyWebSegmentModel).ToList();

        var unmatched = new List<DailyWebSegmentModel>();
        const double toleranceSeconds = 60.0;

        foreach (var seg in orderedSegments)
        {
            var segStart = ToLocal(seg.StartTime);
            var segEnd = ToLocal(seg.EndTime);
            if (segEnd < segStart) segEnd = segStart;

            DailyActivityGroupModel? bestGroup = null;
            var bestOverlap = 0.0;
            var bestDistance = double.MaxValue;

            foreach (var group in groups)
            {
                var overlapStart = segStart > group.StartTime ? segStart : group.StartTime;
                var overlapEnd = segEnd < group.EndTime ? segEnd : group.EndTime;
                var overlapSeconds = (overlapEnd - overlapStart).TotalSeconds;
                if (overlapSeconds > bestOverlap)
                {
                    bestOverlap = overlapSeconds;
                    bestGroup = group;
                }
                else if (bestOverlap <= 0)
                {
                    var dist = segEnd < group.StartTime
                        ? (group.StartTime - segEnd).TotalSeconds
                        : segStart > group.EndTime
                            ? (segStart - group.EndTime).TotalSeconds
                            : 0;
                    if (dist <= toleranceSeconds && dist < bestDistance)
                    {
                        bestDistance = dist;
                        bestGroup = group;
                    }
                }
            }

            var model = ToDailyWebSegmentModel(seg);
            if (bestGroup != null)
                bestGroup.WebSegments.Add(model);
            else
                unmatched.Add(model);
        }

        return unmatched;
    }

    public static List<DailyWebHourModel> BuildDailyWebHours(
        EntityHoursModel usageHours,
        IReadOnlyList<WebActivitySegmentDataModel>? webSegments = null)
    {
        var rows = usageHours.Rows
            .Where(row => string.Equals(row.Kind, "site", StringComparison.Ordinal))
            .ToList();
        var hours = new List<DailyWebHourModel>();

        for (var index = 0; index < usageHours.Labels.Count; index++)
        {
            var hasBucketTime = DateTimeOffset.TryParse(
                usageHours.Labels[index],
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var bucketOffset);

            if (hasBucketTime && webSegments != null && webSegments.Count > 0)
            {
                var bucketStartUtc = bucketOffset.UtcDateTime;
                var bucketEndUtc = bucketStartUtc.AddHours(1);
                var coveredByExactSegments = webSegments.Any(seg =>
                {
                    if (seg.Duration <= 0) return false;
                    var segStartUtc = ToUtc(seg.StartTime);
                    var segEndUtc = ToUtc(seg.EndTime);
                    return segStartUtc < bucketEndUtc && segEndUtc > bucketStartUtc;
                });
                if (coveredByExactSegments)
                    continue;
            }

            var sites = rows
                .Where(row => row.Values.Length > index && row.Values[index] > 0)
                .Select(row => new DailyWebSiteHourModel
                {
                    Name = row.Name,
                    Duration = InsightBuilder.FormatDuration(row.Values[index]),
                    ActiveSeconds = (long)row.Values[index]
                })
                .OrderByDescending(site => site.ActiveSeconds)
                .ToList();
            if (sites.Count == 0) continue;

            var label = hasBucketTime
                ? bucketOffset.LocalDateTime.ToString("HH:00", CultureInfo.CurrentCulture)
                : usageHours.Labels[index];
            var totalSeconds = rows.Sum(row => row.Values.Length > index ? row.Values[index] : 0);

            hours.Add(new DailyWebHourModel
            {
                Hour = label,
                SiteName = string.Join(" · ", sites.Take(2).Select(site => site.Name)),
                Duration = InsightBuilder.FormatDuration(totalSeconds),
                Sites = sites
            });
        }

        return hours;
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

        var topTools = children
            .GroupBy(c => c.Name, StringComparer.Ordinal)
            .Select(g => new { Name = g.Key, Seconds = g.Sum(x => x.ActiveSeconds) })
            .OrderByDescending(x => x.Seconds)
            .Take(3)
            .Select(x => x.Name)
            .ToList();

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
            TopToolsText = string.Join(" · ", topTools),
            AccentColorHex = ResolveCategoryColorHex(categoryId, categoryName),
            CategoryId = categoryId,
            CategoryName = categoryName,
            Note = note,
            OverrideMask = overrideMask,
            SourceKeys = groupSessions.Select(ComputeStableSourceKey).ToList(),
            Children = children
        };
    }

    private static void FinalizeIndices(
        List<DailyActivityGroupModel> groups,
        IReadOnlyDictionary<int, string>? categoryColorLookup = null)
    {
        AssignDistinctCategoryColors(groups, categoryColorLookup);

        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            group.GroupIndex = i;
            group.IsFirstGroup = i == 0;
            group.IsLastGroup = i == groups.Count - 1;
            group.CanMergeWithNext = i < groups.Count - 1;

            if (i > 0)
            {
                var gapBeforeSecs = (long)(group.StartTime - groups[i - 1].EndTime).TotalSeconds;
                if (gapBeforeSecs >= ActivityGapLimitSeconds)
                {
                    group.GapBeforeText = string.Format(
                        CultureInfo.CurrentCulture,
                        Text(ResourceStrings.ActivityReviewNoRecordGap, "Unrecorded · {0}"),
                        InsightBuilder.FormatDuration(gapBeforeSecs));
                }
                else
                {
                    group.GapBeforeText = string.Empty;
                }
            }
            else
            {
                group.GapBeforeText = string.Empty;
            }

            for (var c = 0; c < group.Children.Count; c++)
            {
                group.Children[c].GroupIndex = i;
                group.Children[c].ChildIndex = c;
            }
        }
    }

    private static IReadOnlyDictionary<int, string>? MergeCategoryColorLookups(
        IReadOnlyList<AppSessionModel> sessions,
        IReadOnlyDictionary<int, string>? externalLookup)
    {
        Dictionary<int, string>? merged = externalLookup != null && externalLookup.Count > 0
            ? new Dictionary<int, string>(externalLookup)
            : null;

        foreach (var session in sessions)
        {
            var cat = session.AppModel?.Category;
            if (cat == null || cat.ID <= 0 || string.IsNullOrWhiteSpace(cat.Color))
                continue;
            merged ??= new Dictionary<int, string>();
            merged.TryAdd(cat.ID, cat.Color);
        }

        return merged;
    }

    private static void AssignDistinctCategoryColors(
        List<DailyActivityGroupModel> groups,
        IReadOnlyDictionary<int, string>? categoryColorLookup)
    {
        if (groups.Count == 0) return;

        var categoryTotals = groups
            .Where(g => g.CategoryId > 0)
            .GroupBy(g => g.CategoryId)
            .Select(g => new
            {
                CategoryId = g.Key,
                Name = g.First().CategoryName,
                Seconds = g.Sum(x => x.ActiveSeconds)
            })
            .OrderByDescending(x => x.Seconds)
            .ThenBy(x => x.CategoryId)
            .ToList();

        var assigned = new Dictionary<int, string>();
        var usedColors = new List<string>();

        foreach (var entry in categoryTotals)
        {
            string? picked = null;

            if (categoryColorLookup != null &&
                categoryColorLookup.TryGetValue(entry.CategoryId, out var customRaw) &&
                TryNormalizeHexColor(customRaw, out var customHex) &&
                IsColorDistinctFrom(customHex, usedColors))
            {
                picked = customHex;
            }

            if (picked == null)
            {
                var preferred = ResolveCategoryColorHex(entry.CategoryId, entry.Name);
                if (IsColorDistinctFrom(preferred, usedColors))
                {
                    picked = preferred;
                }
                else
                {
                    foreach (var candidate in NordCategoryPalette)
                    {
                        if (IsColorDistinctFrom(candidate, usedColors))
                        {
                            picked = candidate;
                            break;
                        }
                    }

                    picked ??= NordCategoryPalette.FirstOrDefault(c =>
                        !usedColors.Contains(c, StringComparer.OrdinalIgnoreCase)) ?? preferred;
                }
            }

            usedColors.Add(picked);
            assigned[entry.CategoryId] = picked;
        }

        foreach (var group in groups)
        {
            if (group.CategoryId <= 0)
                group.AccentColorHex = "#8C97AB";
            else if (assigned.TryGetValue(group.CategoryId, out var hex))
                group.AccentColorHex = hex;
        }
    }

    private static bool IsColorDistinctFrom(string candidateHex, IReadOnlyCollection<string> usedColors)
    {
        if (usedColors.Count == 0) return true;
        if (!TryParseRgb(candidateHex, out var c)) return true;

        const int minSquaredDistance = 5500;
        foreach (var existing in usedColors)
        {
            if (string.Equals(candidateHex, existing, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!TryParseRgb(existing, out var u)) continue;

            var dr = c.R - u.R;
            var dg = c.G - u.G;
            var db = c.B - u.B;
            if (dr * dr + dg * dg + db * db < minSquaredDistance)
                return false;
        }

        return true;
    }

    private static bool TryParseRgb(string hex, out (int R, int G, int B) rgb)
    {
        rgb = default;
        if (!TryNormalizeHexColor(hex, out var norm)) return false;
        var offset = norm.Length == 9 ? 3 : 1;
        rgb = (
            Convert.ToInt32(norm.Substring(offset, 2), 16),
            Convert.ToInt32(norm.Substring(offset + 2, 2), 16),
            Convert.ToInt32(norm.Substring(offset + 4, 2), 16));
        return true;
    }

    private static bool TryNormalizeHexColor(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var s = raw.Trim();
        if (!s.StartsWith('#')) s = "#" + s;
        if (s.Length is 7 or 9)
        {
            for (var i = 1; i < s.Length; i++)
            {
                if (!Uri.IsHexDigit(s[i])) return false;
            }
            normalized = s.ToUpperInvariant();
            return true;
        }
        return false;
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
                SessionCountText = string.Format(
                    CultureInfo.CurrentCulture,
                    Text(ResourceStrings.ActivityReviewRecordCount, "{0} records"),
                    appSessions.Count),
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
