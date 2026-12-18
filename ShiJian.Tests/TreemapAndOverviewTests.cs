using System.Collections.Generic;
using System.Linq;
using Avalonia;
using ShiJian.Client.Controls.Charts;
using ShiJian.Client.Controls.Charts.Model;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.ViewModels;
using Xunit;

namespace ShiJian.Tests;

public class TreemapAndOverviewTests
{
    [Fact]
    public void TreemapLayout_ComputeSquarified_ConservesAreaAndFillsBoundsWithoutOverlap()
    {
        var items = new List<TreemapItem>
        {
            new() { Key = "a", Name = "Bilibili", Value = 26580 },
            new() { Key = "b", Name = "Word", Value = 20820 },
            new() { Key = "c", Name = "Browser", Value = 20580 },
            new() { Key = "d", Name = "Antigravity", Value = 16620 },
            new() { Key = "e", Name = "Weixin", Value = 10740 },
            new() { Key = "f", Name = "Other", Value = 9420 }
        };

        var bounds = new Rect(0, 0, 500, 320);
        var rects = TreemapLayout.ComputeSquarified(items, bounds);

        Assert.Equal(items.Count, rects.Count);

        var totalArea = rects.Sum(r => r.Bounds.Width * r.Bounds.Height);
        Assert.InRange(totalArea, bounds.Width * bounds.Height - 0.5, bounds.Width * bounds.Height + 0.5);

        foreach (var r in rects)
        {
            Assert.True(r.Bounds.Width > 0 && r.Bounds.Height > 0);
            Assert.True(r.Bounds.X >= bounds.X - 0.01);
            Assert.True(r.Bounds.Y >= bounds.Y - 0.01);
            Assert.True(r.Bounds.Right <= bounds.Right + 0.01);
            Assert.True(r.Bounds.Bottom <= bounds.Bottom + 0.01);
        }

        for (var i = 0; i < rects.Count; i++)
        {
            for (var j = i + 1; j < rects.Count; j++)
            {
                var intersect = rects[i].Bounds.Intersect(rects[j].Bounds);
                Assert.True(intersect.Width <= 0.01 || intersect.Height <= 0.01);
            }
        }
    }

    [Fact]
    public void TreemapLayout_ComputeSquarified_HandlesEmptyAndZeroValues()
    {
        Assert.Empty(TreemapLayout.ComputeSquarified([], new Rect(0, 0, 300, 200)));

        var zeroOnly = new List<TreemapItem>
        {
            new() { Key = "z", Name = "Zero", Value = 0 }
        };
        Assert.Empty(TreemapLayout.ComputeSquarified(zeroOnly, new Rect(0, 0, 300, 200)));
    }

    [Fact]
    public void IndexPageViewModel_BuildTreemapItems_MergesTailAndGroupsByCategory()
    {
        var rows = new List<EntityModel>();
        for (var i = 0; i < 15; i++)
        {
            rows.Add(new EntityModel
            {
                Key = $"app:{i + 1}",
                Kind = "app",
                Name = $"App{i + 1}",
                Seconds = (15 - i) * 100,
                CategoryId = (i % 2) + 1,
                CategoryName = (i % 2) == 0 ? "办公" : "工具",
                CategoryColor = (i % 2) == 0 ? "#527CE6" : "#4C8D96"
            });
        }

        var categoryMap = new Dictionary<int, CategoryModel>
        {
            [1] = new() { ID = 1, Name = "办公", Color = "#527CE6" },
            [2] = new() { ID = 2, Name = "工具", Color = "#4C8D96" }
        };

        var appTiles = IndexPageViewModel.BuildTreemapItems(rows, categoryMap, useCategoryMode: false, isDark: false, maxIndividualTiles: 11);
        Assert.Equal(12, appTiles.Count);
        Assert.True(appTiles[^1].IsOther);
        Assert.Equal(100 + 200 + 300 + 400, appTiles[^1].Value);

        var catTiles = IndexPageViewModel.BuildTreemapItems(rows, categoryMap, useCategoryMode: true, isDark: false);
        Assert.Equal(2, catTiles.Count);
        Assert.Equal("办公", catTiles[0].Name);
        Assert.Equal("工具", catTiles[1].Name);
        Assert.Equal(rows.Sum(r => r.Seconds), catTiles.Sum(t => t.Value));
    }

    [Fact]
    public void DataPageViewModel_FilterMultiDayEntities_FiltersByTypeAndKeyword()
    {
        var items = new List<ChartsDataModel>
        {
            new()
            {
                Name = "Microsoft Word",
                CategoryName = "办公",
                Data = new EntityModel { Key = "app:1", Kind = "app", Name = "Microsoft Word" }
            },
            new()
            {
                Name = "Bilibili",
                CategoryName = "娱乐",
                Data = new EntityModel { Key = "site:2", Kind = "site", Name = "Bilibili" }
            },
            new()
            {
                Name = "GitHub",
                CategoryName = "工具",
                Data = new EntityModel { Key = "site:3", Kind = "site", Name = "GitHub" }
            }
        };

        Assert.Equal(3, DataPageViewModel.FilterMultiDayEntities(items, 0, null).Count);

        var appsOnly = DataPageViewModel.FilterMultiDayEntities(items, 1, null);
        Assert.Single(appsOnly);
        Assert.Equal("Microsoft Word", appsOnly[0].Name);

        var sitesOnly = DataPageViewModel.FilterMultiDayEntities(items, 2, null);
        Assert.Equal(2, sitesOnly.Count);

        var searchCat = DataPageViewModel.FilterMultiDayEntities(items, 0, "娱乐");
        Assert.Single(searchCat);
        Assert.Equal("Bilibili", searchCat[0].Name);
    }
}
