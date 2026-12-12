using System;
using System.Collections.Generic;
using ShiJian.Client.Librarys;
using ShiJian.Client.Shared.Models.Entity;
using Xunit;

namespace ShiJian.Tests;

public class ActivityInsightFormatterTests
{
    [Fact]
    public void BuildCards_FormatsAllThreeInsightKindsAndCapsToMaxTwo()
    {
        var data = new ActivityInsightsDataModel
        {
            EndDate = "2026-12-12",
            EffectiveEndDate = "2026-12-11",
            Timezone = "Asia/Shanghai",
            Days = 7,
            ValidDaysInWindow = 6,
            BaselineValidDays = 6,
            ExcludedReasons = ["incomplete_today"],
            Insights =
            [
                new ActivityInsightItemDataModel
                {
                    Id = "first_use_shift:2026-12-11",
                    Kind = "first_use_shift",
                    Confidence = "high",
                    WindowStart = "2026-12-05",
                    WindowEnd = "2026-12-11",
                    BaselineStart = "2026-11-28",
                    BaselineEnd = "2026-12-04",
                    WindowDays = 7,
                    SampleDays = 6,
                    BaselineSampleDays = 6,
                    MatchedDays = 5,
                    BaselineValue = 600,
                    CurrentValue = 540,
                    DeltaValue = -60,
                    Unit = "minutes",
                    ExcludedReasons = ["incomplete_today"],
                    EvidenceDays =
                    [
                        new ActivityInsightEvidenceDayDataModel
                        {
                            Date = "2026-12-10",
                            Value = 540,
                            BaselineDate = "2026-12-03",
                            BaselineValue = 600,
                            SessionCount = 4
                        }
                    ]
                },
                new ActivityInsightItemDataModel
                {
                    Id = "recurring_slot:2026-12-11:2:afternoon",
                    Kind = "recurring_slot",
                    Confidence = "high",
                    WindowStart = "2026-12-05",
                    WindowEnd = "2026-12-11",
                    WindowDays = 7,
                    SampleDays = 6,
                    MatchedDays = 5,
                    CategoryId = 2,
                    CategoryName = "Design",
                    Slot = "afternoon",
                    CurrentValue = 45,
                    Unit = "minutes",
                    EvidenceDays =
                    [
                        new ActivityInsightEvidenceDayDataModel
                        {
                            Date = "2026-12-09",
                            Value = 45,
                            SessionCount = 3
                        }
                    ]
                },
                new ActivityInsightItemDataModel
                {
                    Id = "category_allocation_shift:2026-12-11:1:morning",
                    Kind = "category_allocation_shift",
                    Confidence = "medium",
                    WindowStart = "2026-12-05",
                    WindowEnd = "2026-12-11",
                    BaselineStart = "2026-11-28",
                    BaselineEnd = "2026-12-04",
                    WindowDays = 7,
                    SampleDays = 6,
                    BaselineSampleDays = 6,
                    MatchedDays = 6,
                    CategoryId = 1,
                    CategoryName = "Development",
                    Slot = "morning",
                    BaselineValue = 30,
                    CurrentValue = 60,
                    DeltaValue = 30,
                    Unit = "minutes"
                }
            ]
        };

        var cards = ActivityInsightFormatter.BuildCards(data, maxCount: 2);

        Assert.Equal(2, cards.Count);

        var first = cards[0];
        Assert.Equal("first_use_shift", first.Kind);
        Assert.Contains("earlier", first.Title, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("09:00", first.Summary);
        Assert.Contains("10:00", first.Summary);
        Assert.True(first.HasExclusionCaption);
        var evidence = Assert.Single(first.EvidenceDays);
        Assert.Equal(new DateTime(2026, 12, 10), evidence.Date);
        Assert.Equal("09:00", evidence.ValueLabel);
        Assert.True(evidence.HasBaselineLabel);

        var second = cards[1];
        Assert.Equal("recurring_slot", second.Kind);
        Assert.Contains("Design", second.Title);
        Assert.Contains("afternoon", second.Title, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new DateTime(2026, 12, 9), Assert.Single(second.EvidenceDays).Date);

        // Verify 3rd item formats cleanly when cap allows it
        var allCards = ActivityInsightFormatter.BuildCards(data, maxCount: 3);
        Assert.Equal(3, allCards.Count);
        Assert.Contains("Development", allCards[2].Title);
        Assert.Contains("increased", allCards[2].Title, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildCards_AndBuildEmptyMessage_HandleEmptyOrInsufficientWindows()
    {
        var insufficient = new ActivityInsightsDataModel
        {
            ValidDaysInWindow = 3,
            Insights = []
        };

        Assert.Empty(ActivityInsightFormatter.BuildCards(insufficient));
        Assert.Contains("3", ActivityInsightFormatter.BuildEmptyMessage(insufficient));

        var enoughSamplesButEmpty = new ActivityInsightsDataModel
        {
            ValidDaysInWindow = 6,
            Insights = []
        };
        Assert.NotEmpty(ActivityInsightFormatter.BuildEmptyMessage(enoughSamplesButEmpty));
        Assert.Empty(ActivityInsightFormatter.BuildCards(null));
    }
}
