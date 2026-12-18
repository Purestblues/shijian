using System;
using System.Collections.Generic;
using Avalonia.Headless.XUnit;
using ShiJian.Client.Controls.Charts;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Librarys;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.ViewModels;
using Xunit;

namespace ShiJian.Tests;

public class ChartPageAnalyticsTests
{
    private static EntityHoursModel MakeHours(params (int catId, double[] values)[] rows)
    {
        var list = new List<EntityHoursRow>();
        for (var i = 0; i < rows.Length; i++)
        {
            list.Add(new EntityHoursRow
            {
                Key = $"app:{i + 1}",
                Kind = "app",
                Name = $"App{i + 1}",
                CategoryId = rows[i].catId,
                Values = rows[i].values
            });
        }
        return new EntityHoursModel
        {
            BucketCount = rows.Length > 0 ? rows[0].values.Length : 0,
            Rows = list
        };
    }

    [Fact]
    public void BuildCategoryBreakdown_ComputesShareDeltaAndUncategorized()
    {
        var visualMap = new Dictionary<int, ChartDataMapper.CategoryVisualInfo>
        {
            [1] = new("办公", null, "#527CE6", false),
            [2] = new("社交", null, "#E83E8C", false),
            [9] = new("未分类", null, "#E4E3DF", true)
        };

        var cur = MakeHours(
            (1, [1200, 600]),
            (2, [300, 300]),
            (9, [300, 0]));
        var prev = MakeHours(
            (1, [900, 0]),
            (0, [600, 0]));

        var items = ChartPageViewModel.BuildCategoryBreakdown(
            cur, prev, visualMap, "未分类", "昨日", "新增");

        Assert.Equal(3, items.Count);
        Assert.Equal("办公", items[0].Name);
        Assert.Equal(1800, items[0].CurrentSeconds);
        Assert.Equal(900, items[0].PreviousSeconds);
        Assert.True(items[0].IsClickable);
        Assert.Equal("+100%", items[0].DeltaText);
        Assert.True(items[0].IsUp);
        Assert.Equal("66.7%", items[0].ShareText);
        Assert.Equal(1d, items[0].Ratio, 3);
        Assert.Equal(0.5d, items[0].CompareRatio, 3);

        var social = Assert.Single(items, i => i.Name == "社交");
        Assert.Equal("新增", social.DeltaText);
        Assert.True(social.IsUp);

        var uncat = Assert.Single(items, i => i.Name == "未分类");
        Assert.Equal(0, uncat.CategoryId);
        Assert.False(uncat.IsClickable);
        Assert.Equal("-50%", uncat.DeltaText);
        Assert.True(uncat.IsDown);
    }

    [Fact]
    public void BuildRankingRows_FiltersByKindAndComputesShareAndDelta()
    {
        var cur = new EntityListModel
        {
            Rows =
            [
                new EntityModel { Key = "app:1", Kind = "app", Name = "VS Code", Seconds = 1800, CategoryId = 1, CategoryName = "办公", CategoryColor = "#527CE6" },
                new EntityModel { Key = "site:1", Kind = "site", Name = "github.com", Seconds = 900, CategoryId = 2, CategoryName = "工具", CategoryColor = "#5F6B7C" },
                new EntityModel { Key = "app:2", Kind = "app", Name = "Weixin", Seconds = 300 }
            ]
        };
        var prev = new EntityListModel
        {
            Rows =
            [
                new EntityModel { Key = "app:1", Kind = "app", Name = "VS Code", Seconds = 900 },
                new EntityModel { Key = "site:1", Kind = "site", Name = "github.com", Seconds = 1800 }
            ]
        };

        var all = ChartPageViewModel.BuildRankingRows(cur, prev, 0, 8, "新增");
        Assert.Equal(3, all.Count);
        Assert.Equal("VS Code", all[0].Name);
        Assert.Equal("60%", all[0].ShareText);
        Assert.Equal("+100%", all[0].DeltaText);
        Assert.True(all[0].HasCategory);

        var apps = ChartPageViewModel.BuildRankingRows(cur, prev, 1, 8, "新增");
        Assert.Equal(2, apps.Count);
        Assert.All(apps, r => Assert.NotEqual("site", r.Entity.Kind));
        Assert.Equal("新增", apps[1].DeltaText);

        var sites = ChartPageViewModel.BuildRankingRows(cur, prev, 2, 8, "新增");
        Assert.Single(sites);
        Assert.Equal("github.com", sites[0].Name);
        Assert.Equal("100%", sites[0].ShareText);
        Assert.Equal("-50%", sites[0].DeltaText);
    }

    [Fact]
    public void BuildTopMovers_OrdersRisingAndFallingAndSkipsTinyNoise()
    {
        var cur = new EntityListModel
        {
            Rows =
            [
                new EntityModel { Key = "app:1", Kind = "app", Name = "A", Seconds = 2000 },
                new EntityModel { Key = "app:2", Kind = "app", Name = "B", Seconds = 600 },
                new EntityModel { Key = "app:3", Kind = "app", Name = "Noise", Seconds = 120 }
            ]
        };
        var prev = new EntityListModel
        {
            Rows =
            [
                new EntityModel { Key = "app:1", Kind = "app", Name = "A", Seconds = 500 },
                new EntityModel { Key = "app:2", Kind = "app", Name = "B", Seconds = 1800 },
                new EntityModel { Key = "app:3", Kind = "app", Name = "Noise", Seconds = 90 },
                new EntityModel { Key = "site:4", Kind = "site", Name = "OldSite", Seconds = 900 }
            ]
        };

        var (rising, falling) = ChartPageViewModel.BuildTopMovers(cur, prev, take: 3);

        var up = Assert.Single(rising);
        Assert.Equal("A", up.Name);
        Assert.Equal(1500, up.DeltaSeconds);

        Assert.Equal(2, falling.Count);
        Assert.Equal("B", falling[0].Name);
        Assert.Equal(-1200, falling[0].DeltaSeconds);
        Assert.Equal("OldSite", falling[1].Name);
        Assert.Equal(-900, falling[1].DeltaSeconds);
    }

    [Fact]
    public void BuildRhythmBands_SplitsDayWeekAndYearCorrectly()
    {
        var dayBuckets = new double[24];
        dayBuckets[1] = 600;
        dayBuckets[9] = 1200;
        dayBuckets[15] = 1800;
        dayBuckets[21] = 0;

        var dayBands = ChartPageViewModel.BuildRhythmBands(dayBuckets, 0, new DateTime(2026, 12, 18));
        Assert.Equal(4, dayBands.Count);
        Assert.Equal("10m", dayBands[0].ValueText);
        Assert.Equal("20m", dayBands[1].ValueText);
        Assert.Equal("30m", dayBands[2].ValueText);
        Assert.Equal("0s", dayBands[3].ValueText);
        Assert.Equal(1d, dayBands[2].Ratio, 3);

        // Monday 2026-12-14 .. Sunday 2026-12-20
        var weekBuckets = new double[] { 600, 600, 600, 0, 0, 1200, 600 };
        var weekBands = ChartPageViewModel.BuildRhythmBands(weekBuckets, 1, new DateTime(2026, 12, 14));
        Assert.Equal(2, weekBands.Count);
        Assert.Equal("30m", weekBands[0].ValueText);
        Assert.Equal("30m", weekBands[1].ValueText);
        Assert.Equal(1d, weekBands[0].Ratio, 3);

        var yearBuckets = new double[] { 100, 200, 300, 0, 0, 0, 600, 0, 0, 1200, 0, 0 };
        var yearBands = ChartPageViewModel.BuildRhythmBands(yearBuckets, 3, new DateTime(2026, 1, 1));
        Assert.Equal(4, yearBands.Count);
        Assert.Equal("Q1 (1–3)", yearBands[0].Label);
        Assert.Equal("10m", yearBands[0].ValueText);
        Assert.Equal("20m", yearBands[3].ValueText);
    }

    [AvaloniaFact]
    public void ColumnChart_CompareValues_UpdatesMaximumOnlyWhenCompareVisible()
    {
        var chart = new ColumnChart
        {
            IsStack = true,
            DataValueType = ChartDataValueType.Seconds,
            Data =
            [
                new ChartsDataModel
                {
                    Name = "办公",
                    Color = "#527CE6",
                    Values = [600, 1200, 300]
                }
            ],
            CompareValues = [3600, 600],
            IsCompareVisible = false
        };

        chart.UpdateComputedValues();
        Assert.Equal("20m", chart.Maximum);

        chart.IsCompareVisible = true;
        Assert.Equal("1h", chart.Maximum);
        var activeCompare = chart.GetActiveCompareArray(3);
        Assert.NotNull(activeCompare);
        Assert.Equal([3600d, 600d], activeCompare);
    }
}
