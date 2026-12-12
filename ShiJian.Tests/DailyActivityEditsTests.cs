using System;
using System.Collections.Generic;
using System.Linq;
using ShiJian.Client.Librarys;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.ViewModels;
using Xunit;

namespace ShiJian.Tests;

public class DailyActivityEditsTests
{
    private static readonly DateTime Day = new(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ComputeStableSourceKey_IsDeterministicAndCaseInsensitiveOnAppName()
    {
        var appA = App(1, "Code", new CategoryModel { ID = 1, Name = "Dev" });
        var appB = App(99, "CODE", new CategoryModel { ID = 1, Name = "Dev" });

        var s1 = Session(10, appA, 0, 120);
        var s2 = Session(20, appB, 0, 120);

        Assert.Equal(DailyActivityBuilder.ComputeStableSourceKey(s1), DailyActivityBuilder.ComputeStableSourceKey(s2));
        Assert.StartsWith("app_session:code|", DailyActivityBuilder.ComputeStableSourceKey(s1), StringComparison.Ordinal);
    }

    [Fact]
    public void Edits_SupportUpdateSplitMergeReset_AndConserveActiveSeconds()
    {
        var dev = new CategoryModel { ID = 1, Name = "Development" };
        var design = new CategoryModel { ID = 2, Name = "Design" };
        var editor = App(1, "Editor", dev);
        var terminal = App(2, "Terminal", dev);
        var figma = App(3, "Figma", design);

        var sessions = new[]
        {
            Session(1, editor, 0, 300),
            Session(2, terminal, 360, 240),
            Session(3, figma, 1800, 420)
        };
        var expectedTotalSeconds = sessions.Sum(s => (long)s.Duration);

        // Initial automatic groups: [Development (Editor + Terminal), Design (Figma)]
        var initial = DailyActivityBuilder.BuildWithEdits(sessions, null);
        Assert.Equal(2, initial.Groups.Count);
        Assert.Equal(expectedTotalSeconds, initial.Groups.Sum(g => g.ActiveSeconds));
        Assert.Equal(2, initial.Groups[0].Children.Count);
        Assert.False(initial.Groups[0].Children[0].CanSplitBefore);
        Assert.True(initial.Groups[0].Children[1].CanSplitBefore);

        // 1. Update name, category, note on group 0
        var updatedEdits = DailyActivityBuilder.BuildEditsWithUpdate(
            initial.Groups, 0, "Core Architecture", 2, "Design", "Reviewed specs");
        var afterUpdate = DailyActivityBuilder.BuildWithEdits(sessions, updatedEdits);
        Assert.Equal("Core Architecture", afterUpdate.Groups[0].Name);
        Assert.Equal(2, afterUpdate.Groups[0].CategoryId);
        Assert.Equal("Reviewed specs", afterUpdate.Groups[0].Note);
        Assert.True(afterUpdate.Groups[0].IsEdited);
        Assert.Equal(expectedTotalSeconds, afterUpdate.Groups.Sum(g => g.ActiveSeconds));

        // 2. Split group 0 before child 1 (Terminal) -> front keeps custom name/note, back auto-derives
        var splitEdits = DailyActivityBuilder.BuildEditsWithSplit(afterUpdate.Groups, 0, 1);
        var afterSplit = DailyActivityBuilder.BuildWithEdits(sessions, splitEdits);
        Assert.Equal(3, afterSplit.Groups.Count);
        Assert.Equal("Core Architecture", afterSplit.Groups[0].Name);
        Assert.Equal("Reviewed specs", afterSplit.Groups[0].Note);
        Assert.Equal("Development", afterSplit.Groups[1].Name);
        Assert.False(afterSplit.Groups[1].HasNote);
        Assert.Equal(expectedTotalSeconds, afterSplit.Groups.Sum(g => g.ActiveSeconds));

        // 3. Merge group 1 and group 2 back together -> total active seconds still conserved
        var mergedEdits = DailyActivityBuilder.BuildEditsWithMergeNext(afterSplit.Groups, 1);
        var afterMerge = DailyActivityBuilder.BuildWithEdits(sessions, mergedEdits);
        Assert.Equal(2, afterMerge.Groups.Count);
        Assert.Equal(expectedTotalSeconds, afterMerge.Groups.Sum(g => g.ActiveSeconds));

        // 4. Reset group 0 clears name/category/note overrides
        var resetEdits = DailyActivityBuilder.BuildEditsWithResetGroup(afterMerge.Groups, 0);
        var afterReset = DailyActivityBuilder.BuildWithEdits(sessions, resetEdits);
        Assert.Equal("Development", afterReset.Groups[0].Name);
        Assert.False(afterReset.Groups[0].HasNote);
        Assert.Equal(expectedTotalSeconds, afterReset.Groups.Sum(g => g.ActiveSeconds));
    }

    [Fact]
    public void BuildWithEdits_ReportsStaleSourcesAndIncludesUneditedNewSessions()
    {
        var dev = new CategoryModel { ID = 1, Name = "Development" };
        var editor = App(1, "Editor", dev);
        var existingSession = Session(1, editor, 0, 300);
        var newSession = Session(2, editor, 3600, 180);

        var edits = DailyActivityBuilder.BuildEditsWithUpdate(
            DailyActivityBuilder.Build([existingSession]),
            0,
            "Morning Coding",
            1,
            "Development",
            "Note");
        // Inject a stale source key that does not exist in today's sessions
        edits[0].SourceKeys.Add("app_session:deleted|1000|1200");

        var result = DailyActivityBuilder.BuildWithEdits([existingSession, newSession], edits);

        Assert.Equal(1, result.StaleSourceCount);
        Assert.Equal(2, result.Groups.Count);
        Assert.Equal(480, result.Groups.Sum(g => g.ActiveSeconds));
    }

    [Fact]
    public void BuildWithEdits_AttachesMatchingTitleHintsOnlyWhenProvided()
    {
        var dev = new CategoryModel { ID = 1, Name = "Development" };
        var editor = App(1, "Editor", dev);
        var other = App(2, "Browser", dev);
        var session1 = Session(1, editor, 0, 300);
        var session2 = Session(2, other, 360, 120);

        var titles = new List<WindowTitleSegmentDataModel>
        {
            new()
            {
                Id = 1,
                AppModelId = 1,
                AppName = "Editor",
                StartTime = Day.AddSeconds(30),
                EndTime = Day.AddSeconds(120),
                Title = "Program.cs - Taix"
            },
            new()
            {
                Id = 2,
                AppModelId = 1,
                AppName = "Editor",
                StartTime = Day.AddSeconds(150),
                EndTime = Day.AddSeconds(240),
                Title = "[REDACTED] - Taix"
            },
            new()
            {
                Id = 3,
                AppModelId = 1,
                AppName = "Editor",
                StartTime = Day.AddSeconds(2000),
                EndTime = Day.AddSeconds(2100),
                Title = "Outside session"
            }
        };

        var withTitles = DailyActivityBuilder.BuildWithEdits([session1, session2], null, titles);
        var s1Model = withTitles.Groups[0].Children[0].Sessions[0];
        var s2Model = withTitles.Groups[0].Children[1].Sessions[0];
        Assert.True(s1Model.HasTitleHint);
        Assert.Contains("Program.cs - Taix", s1Model.TitleHint);
        Assert.Contains("[REDACTED] - Taix", s1Model.TitleHint);
        Assert.DoesNotContain("Outside session", s1Model.TitleHint);
        Assert.False(s2Model.HasTitleHint);

        var withoutTitles = DailyActivityBuilder.BuildWithEdits([session1, session2], null, []);
        Assert.False(withoutTitles.Groups[0].Children[0].Sessions[0].HasTitleHint);
    }

    [Fact]
    public void BuildDailyWebHours_OmitsHoursCoveredByExactWebSegmentsAndKeepsFallbackHours()
    {
        var hour10 = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.FromHours(8));
        var hour11 = new DateTimeOffset(2026, 12, 12, 11, 0, 0, TimeSpan.FromHours(8));

        var usageHours = new EntityHoursModel
        {
            Labels = [hour10.ToString("O"), hour11.ToString("O")],
            Rows =
            [
                new EntityHoursRow
                {
                    Key = "site:1",
                    Kind = "site",
                    Name = "GitHub",
                    Values = [600, 420]
                }
            ],
            BucketCount = 2
        };

        var segments = new List<WebActivitySegmentDataModel>
        {
            new()
            {
                Id = 1,
                SegmentId = "chrome-1",
                SiteId = 1,
                SiteName = "GitHub",
                Domain = "github.com",
                Title = "Pull Request",
                StartTime = hour10.UtcDateTime.AddMinutes(5),
                EndTime = hour10.UtcDateTime.AddMinutes(15),
                Duration = 600
            }
        };

        var builtSegments = DailyActivityBuilder.BuildDailyWebSegments(segments);
        var seg = Assert.Single(builtSegments);
        Assert.Equal("GitHub", seg.SiteName);
        Assert.Equal("Pull Request", seg.Title);

        // Hour 10 is covered by exact segments -> omitted from hourly fallback; hour 11 stays as fallback
        var fallbackHours = DailyActivityBuilder.BuildDailyWebHours(usageHours, segments);
        var onlyFallback = Assert.Single(fallbackHours);
        Assert.Equal("GitHub", onlyFallback.SiteName);
        Assert.Equal(420, Assert.Single(onlyFallback.Sites).ActiveSeconds);
    }

    [Fact]
    public void BuildHeroSummary_HandlesEmptyAndCategorizedGroups()
    {
        var dayLocal = new DateTime(2026, 12, 12);
        var emptyHero = DailyActivityBuilder.BuildHeroSummary([], dayLocal, dayLocal, dayLocal.AddHours(10));
        Assert.False(emptyHero.HasData);
        Assert.Empty(emptyHero.CategorySlices);
        Assert.NotEmpty(emptyHero.Headline);

        var dev = new CategoryModel { ID = 1, Name = "开发" };
        var design = new CategoryModel { ID = 2, Name = "设计" };
        var editor = App(1, "VS Code", dev);
        var figma = App(2, "Figma", design);

        // Two groups separated by a 40-minute gap
        var s1 = Session(1, editor, 0, 3600);
        var s2 = Session(2, figma, 6000, 1200);
        var groups = DailyActivityBuilder.Build([s1, s2]);

        Assert.Equal(2, groups.Count);
        Assert.True(groups[0].IsFirstGroup);
        Assert.False(groups[0].HasGapBefore);
        Assert.False(groups[1].IsFirstGroup);
        Assert.True(groups[1].IsLastGroup);
        Assert.True(groups[1].HasGapBefore);
        Assert.NotEmpty(groups[1].GapBeforeText);

        var activeHero = DailyActivityBuilder.BuildHeroSummary(
            groups,
            dayLocal,
            dayLocal.AddDays(1),
            dayLocal.AddDays(1).AddHours(9));
        Assert.True(activeHero.HasData);
        Assert.Equal(2, activeHero.CategorySlices.Count);
        Assert.Equal("开发", activeHero.CategorySlices[0].Name);
        Assert.Equal(3600, activeHero.CategorySlices[0].Seconds);
    }

    [Fact]
    public void AssignDistinctCategoryColors_PreventsCollisionsAndRespectsCustomColors()
    {
        var ai = new CategoryModel { ID = 3, Name = "AI" };
        var video = new CategoryModel { ID = 4, Name = "影音" };
        var tools = new CategoryModel { ID = 5, Name = "工具", Color = "#88c0d0" };

        var aiApp = App(1, "Codex", ai);
        var videoApp = App(2, "Player", video);
        var toolApp = App(3, "Terminal", tools);

        var result = DailyActivityBuilder.BuildWithEdits(
            [
                Session(1, aiApp, 0, 3600),
                Session(2, videoApp, 3700, 1800),
                Session(3, toolApp, 5600, 900)
            ],
            null,
            null,
            new Dictionary<int, string>
            {
                [3] = "#F96300",
                [4] = "#EA580C", // perceptually too close to #F96300 -> should fall back to distinct Nord color
                [5] = "#88c0d0"
            });

        Assert.Equal(3, result.Groups.Count);
        Assert.Equal("#F96300", result.Groups[0].AccentColorHex);
        Assert.NotEqual("#EA580C", result.Groups[1].AccentColorHex);
        Assert.Equal("#88C0D0", result.Groups[2].AccentColorHex);
        var distinctColors = result.Groups.Select(g => g.AccentColorHex).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal(3, distinctColors.Count);

        var hero = DailyActivityBuilder.BuildHeroSummary(result.Groups, Day.Date, Day.Date, Day.AddHours(12));
        Assert.Equal(3, hero.CategorySlices.Select(s => s.ColorHex).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void ActivityDayDataModel_DeserializesActiveNowAndCoveragePayload()
    {
        const string json = """
        {
          "date": "2026-12-12",
          "timezone": "Asia/Shanghai",
          "appSessions": [],
          "usageHours": { "labels": [], "rows": [], "bucketCount": 0 },
          "revision": 2,
          "canUndo": true,
          "edits": [],
          "webSegments": [],
          "activeNow": {
            "appName": "VS Code",
            "processName": "Code",
            "categoryId": 5,
            "categoryName": "开发",
            "startedAt": "2026-12-12T13:50:00Z",
            "elapsedSeconds": 185
          },
          "coverage": {
            "state": "partial",
            "hasAppSessions": true,
            "hasHourlyLogs": true,
            "hasDailyLogs": false,
            "hasWebSegments": false,
            "hasWebHourly": true,
            "recordedThrough": "2026-12-12T13:53:05Z",
            "reasons": ["web_hourly_only"]
          }
        }
        """;

        var model = System.Text.Json.JsonSerializer.Deserialize<ActivityDayDataModel>(
            json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(model);
        Assert.NotNull(model!.ActiveNow);
        Assert.Equal("VS Code", model.ActiveNow!.AppName);
        Assert.Equal(185, model.ActiveNow.ElapsedSeconds);
        Assert.NotNull(model.Coverage);
        Assert.Equal("partial", model.Coverage!.State);
        Assert.Contains("web_hourly_only", model.Coverage.Reasons);
    }

    [Fact]
    public void BuildWithEdits_NestsOverlappingWebSegmentsIntoBestMatchingGroup()
    {
        var dev = new CategoryModel { ID = 1, Name = "开发" };
        var design = new CategoryModel { ID = 2, Name = "设计" };
        var chrome = App(1, "Google Chrome", dev);
        var figma = App(2, "Figma", design);

        // Group 0: [Day+0 .. Day+1800], Group 1: [Day+3600 .. Day+5400]
        var sessions = new[]
        {
            Session(1, chrome, 0, 1800),
            Session(2, figma, 3600, 1800)
        };

        var webSegments = new List<WebActivitySegmentDataModel>
        {
            new()
            {
                Id = 1,
                SegmentId = "seg-overlap-dev",
                SiteId = 10,
                SiteName = "GitHub",
                Domain = "github.com",
                Title = "PR #42",
                StartTime = Day.AddSeconds(300),
                EndTime = Day.AddSeconds(900),
                Duration = 600
            },
            new()
            {
                Id = 2,
                SegmentId = "seg-unmatched",
                SiteId = 11,
                SiteName = "Docs",
                Domain = "docs.example.com",
                Title = "Outside window",
                StartTime = Day.AddSeconds(9000),
                EndTime = Day.AddSeconds(9300),
                Duration = 300
            }
        };

        var result = DailyActivityBuilder.BuildWithEdits(sessions, null, null, null, webSegments);
        Assert.Equal(2, result.Groups.Count);
        Assert.True(result.Groups[0].HasWebSegments);
        var attached = Assert.Single(result.Groups[0].WebSegments);
        Assert.Equal("GitHub", attached.SiteName);
        Assert.Equal("PR #42", attached.Title);

        Assert.False(result.Groups[1].HasWebSegments);
        var unmatched = Assert.Single(result.UnmatchedWebSegments);
        Assert.Equal("Docs", unmatched.SiteName);
    }

    [Fact]
    public void AiReviewPayloadBuilder_IncludesMinimalFieldsAndExcludesSecretsAndTitles()
    {
        var dev = new CategoryModel { ID = 1, Name = "开发" };
        var editor = App(1, "VS Code", dev);
        var sessions = new[] { Session(1, editor, 0, 1200) };

        var titles = new List<WindowTitleSegmentDataModel>
        {
            new()
            {
                Id = 1,
                AppModelId = 1,
                AppName = "VS Code",
                StartTime = Day,
                EndTime = Day.AddSeconds(600),
                Title = "secret-salary-sheet.xlsx"
            }
        };

        var built = DailyActivityBuilder.BuildWithEdits(sessions, null, titles);
        var edits = DailyActivityBuilder.BuildEditsWithUpdate(
            built.Groups,
            0,
            "My Secret Project",
            1,
            "开发",
            "private-phone-13800138000");
        var updated = DailyActivityBuilder.BuildWithEdits(sessions, edits, titles);

        var payload = AiReviewPayloadBuilder.BuildSanitizedPayload(Day.Date, updated.Groups);
        Assert.Contains("2026-12-12", payload);
        Assert.Contains("开发", payload);
        Assert.Contains("1200", payload);
        Assert.DoesNotContain("private-phone", payload);
        Assert.DoesNotContain("secret-salary-sheet", payload);
        Assert.DoesNotContain("My Secret Project", payload);
        Assert.DoesNotContain("VS Code", payload);

        var parsed = ShiJian.Client.Servicers.Instances.AiReviewService.ParseArguments("--model \"gpt 4\" '--print'");
        Assert.Equal(["--model", "gpt 4", "--print"], parsed);
    }

    private static AppModel App(int id, string name, CategoryModel? category) => new()
    {
        ID = id,
        Name = name,
        CategoryID = category?.ID ?? 0,
        Category = category
    };

    private static AppSessionModel Session(int id, AppModel app, int offsetSeconds, int durationSeconds)
    {
        var start = Day.AddSeconds(offsetSeconds);
        return new AppSessionModel
        {
            ID = id,
            AppModelID = app.ID,
            StartTime = start,
            EndTime = start.AddSeconds(durationSeconds),
            Duration = durationSeconds,
            AppModel = app
        };
    }
}
