using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Models;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.ViewModels;
using ShiJian.Client.Views;
using Xunit;

namespace ShiJian.Tests;

public class FourTabArchitectureTests
{
    [Fact]
    public void AppsPageViewModel_ComputeWeighted3DayScore_Uses06_025_015Weights()
    {
        var score = AppsPageViewModel.ComputeWeighted3DayScore(1000, 400, 200);
        // 1000*0.6 + 400*0.25 + 200*0.15 = 600 + 100 + 30 = 730
        Assert.Equal(730d, score, precision: 6);
        Assert.Equal(0d, AppsPageViewModel.ComputeWeighted3DayScore(-10, -20, -30));
    }

    [Fact]
    public void AppsPageViewModel_FilterAndSortItems_DefaultWeightedRecentThenTotalTieBreak()
    {
        var items = new List<AppsLibraryItem>
        {
            new()
            {
                Key = "app:1",
                PrimaryId = 1,
                Name = "GameOld",
                Subtitle = "game.exe",
                CategoryName = "游戏",
                TotalSeconds = 500000,
                Weighted3DayScore = AppsPageViewModel.ComputeWeighted3DayScore(0, 100, 100) // 40
            },
            new()
            {
                Key = "app:2",
                PrimaryId = 2,
                Name = "Weixin",
                Subtitle = "weixin.exe",
                CategoryName = "社交",
                TotalSeconds = 80000,
                Weighted3DayScore = AppsPageViewModel.ComputeWeighted3DayScore(3600, 1200, 600) // 2550
            },
            new()
            {
                Key = "site:3",
                PrimaryId = 3,
                IsSite = true,
                Name = "Bilibili",
                Subtitle = "bilibili.com",
                CategoryName = "未分类",
                IsUncategorized = true,
                TotalSeconds = 200000,
                Weighted3DayScore = AppsPageViewModel.ComputeWeighted3DayScore(0, 100, 100) // 40
            }
        };

        // 默认排序：近期活跃优先（Weixin），同分按历史累计降序（GameOld > Bilibili）
        var recent = AppsPageViewModel.FilterAndSortItems(items, "", typeModeId: 0, filterModeId: 0, sortModeId: 0);
        Assert.Equal(["Weixin", "GameOld", "Bilibili"], recent.Select(i => i.Name).ToArray());

        // 历史累计排序
        var byTotal = AppsPageViewModel.FilterAndSortItems(items, "", typeModeId: 0, filterModeId: 0, sortModeId: 1);
        Assert.Equal(["GameOld", "Bilibili", "Weixin"], byTotal.Select(i => i.Name).ToArray());

        // 仅看网站
        var sitesOnly = AppsPageViewModel.FilterAndSortItems(items, "", typeModeId: 2, filterModeId: 0, sortModeId: 0);
        Assert.Single(sitesOnly);
        Assert.Equal("Bilibili", sitesOnly[0].Name);

        // 仅看未分类 + 搜索关键词
        var uncatSearch = AppsPageViewModel.FilterAndSortItems(items, "bili", typeModeId: 0, filterModeId: 1, sortModeId: 0);
        Assert.Single(uncatSearch);
        Assert.Equal("Bilibili", uncatSearch[0].Name);
    }

    [Fact]
    public void EntityColorResolver_ResolvesCategoryAndAppOverrideCleanly()
    {
        var uncatLight = EntityColorResolver.ResolveCategoryAccent(null, isDark: false, isUncategorized: true);
        var uncatDark = EntityColorResolver.ResolveCategoryAccent(null, isDark: true, isUncategorized: true);
        Assert.Equal("#5E81AC", uncatLight);
        Assert.Equal("#88C0D0", uncatDark);

        var catColor = EntityColorResolver.ResolveSeriesColor("#2563EB", "app:1", isDark: false);
        Assert.StartsWith("#", catColor);

        var overrides = new Dictionary<string, string> { ["app:1"] = "#D97706" };
        var overridden = EntityColorResolver.ResolveSeriesColor("#2563EB", "app:1", isDark: false, appColorOverrides: overrides);
        Assert.NotEqual(catColor, overridden);
    }

    [Fact]
    public void MainViewModel_DockNavigationHasFourTabsWithoutDataPage()
    {
        var appConfig = TestStubProxy<IAppConfig>.Create(new()
        {
            [nameof(IAppConfig.GetConfig)] = _ => new ConfigModel()
        });
        var vm = new MainViewModel(
            TestStubProxy<IServiceProvider>.Create(new()),
            appConfig,
            TestStubProxy<IShiJianApiClient>.Create(new()),
            TestStubProxy<IProcessService>.Create(new()));

        try
        {
            Assert.Equal(
                [nameof(IndexPage), nameof(ChartPage), nameof(AppsPage), nameof(CategoryPage)],
                vm.Items!.Select(i => i.Uri).ToArray());
        }
        finally
        {
            vm.Dispose();
        }
    }

    private class TestStubProxy<T> : DispatchProxy where T : class
    {
        private Dictionary<string, Func<object?[], object?>> _handlers = [];

        public static T Create(Dictionary<string, Func<object?[], object?>> handlers)
        {
            var proxy = DispatchProxy.Create<T, TestStubProxy<T>>();
            ((TestStubProxy<T>)(object)proxy)._handlers = handlers;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod != null && _handlers.TryGetValue(targetMethod.Name, out var fn))
                return fn(args ?? []);
            if (targetMethod?.ReturnType == typeof(void))
                return null;
            if (targetMethod?.ReturnType == typeof(Task))
                return Task.CompletedTask;
            if (targetMethod?.ReturnType is { IsGenericType: true } rt && rt.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var resultType = rt.GetGenericArguments()[0];
                var defaultVal = resultType.IsValueType ? Activator.CreateInstance(resultType) : null;
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultType).Invoke(null, [defaultVal]);
            }
            if (targetMethod?.ReturnType.IsValueType == true)
                return Activator.CreateInstance(targetMethod.ReturnType);
            return null;
        }
    }

    [Fact]
    public void HeatmapBuilder_BuildsDayWeekMonthAndYearGrids()
    {
        var dayStart = new DateTime(2026, 12, 18, 0, 0, 0);
        var namedSpans = new List<(DateTime Start, DateTime End, string Name)>
        {
            (new DateTime(2026, 12, 18, 9, 0, 0), new DateTime(2026, 12, 18, 9, 30, 0), "Google Chrome"),
            (new DateTime(2026, 12, 18, 11, 0, 0), new DateTime(2026, 12, 18, 11, 20, 0), "Antigravity"),
            (new DateTime(2026, 12, 18, 15, 0, 0), new DateTime(2026, 12, 18, 15, 45, 0), "Snipaste")
        };
        var spans = namedSpans.Select(s => (s.Start, s.End)).ToList();

        var dayHeat = HeatmapBuilder.Build(0, namedSpans, spans, [], dayStart, dayStart.AddDays(1).AddSeconds(-1));
        Assert.True(dayHeat.HasData);
        Assert.Equal(24, dayHeat.ColumnLabels.Length);
        Assert.Contains(dayHeat.Rows, r => r.Label == "Google Chrome");
        Assert.Contains(dayHeat.Rows, r => r.Label == "Antigravity");
        Assert.Contains(dayHeat.Rows, r => r.Label == "Snipaste");

        var weekStart = new DateTime(2026, 12, 14, 0, 0, 0);
        var weekHeat = HeatmapBuilder.Build(1, namedSpans, spans, [], weekStart, weekStart.AddDays(7).AddSeconds(-1));
        Assert.True(weekHeat.HasData);
        Assert.Equal(7, weekHeat.Rows.Count);

        var monthTotals = new double[31];
        monthTotals[17] = 3600;
        var monthHeat = HeatmapBuilder.Build(2, [], [], monthTotals, new DateTime(2026, 12, 1), new DateTime(2026, 12, 31));
        Assert.True(monthHeat.HasData);
        Assert.True(monthHeat.IsCalendar);

        var yearHeat = HeatmapBuilder.Build(3, namedSpans, spans, [], new DateTime(2026, 1, 1), new DateTime(2026, 12, 31, 23, 59, 59));
        Assert.True(yearHeat.HasData);
        Assert.Equal(12, yearHeat.Rows.Count);
    }

    [Fact]
    public void LifetimeStatsFormatter_FormatsValuesAndHandlesNullServerFallback()
    {
        var fallbackOnly = LifetimeStatsFormatter.Format(null, 7200);
        Assert.Contains("2", fallbackOnly.TotalText);
        Assert.Equal("—", fallbackOnly.ActiveDaysText);
        Assert.Equal("—", fallbackOnly.LongestDayText);
        Assert.Equal("—", fallbackOnly.FirstDateText);

        var full = LifetimeStatsFormatter.Format(new EntityLifetimeStatsModel
        {
            TotalSeconds = 10800,
            ActiveDays = 3,
            LongestDaySeconds = 5400,
            LongestDayDate = "2026-11-08",
            FirstUsedDate = "2026-08-20",
            LastUsedDate = "2026-12-18"
        }, 0);
        Assert.Equal("3", full.ActiveDaysText);
        Assert.Equal("2026/08/20", full.FirstDateText);
        Assert.Contains("2026/11/08", full.LongestDayDateText);
        Assert.Contains("2026/12/18", full.LastActiveText);
    }
}
