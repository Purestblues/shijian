using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using ShiJian.Client.Models.Navigation;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Category;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Models.Web;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.ViewModels;
using Xunit;

namespace ShiJian.Tests;

public class CategorySummaryPageTests
{
    [AvaloniaFact]
    public async Task OnNavigatedToAsync_LoadsAllSections_AndSupportsSelectionAndColorUpdate()
    {
        var aiCategory = new CategoryModel
        {
            ID = 1,
            Name = "AI",
            IconFile = "icon:ai",
            Color = "#527CE6",
            IsDirectoryMatch = true,
            Directories = "[\"D:\\\\AI\"]",
            IsUrlMatch = true,
            UrlPatterns = "[\"chatgpt.com\"]"
        };
        var officeCategory = new CategoryModel
        {
            ID = 2,
            Name = "Office",
            IconFile = "icon:office",
            Color = "#2E8B57"
        };
        var savedCategories = new List<CategoryModel>();
        var lastMemberCalls = new List<(CategorySummaryKind Kind, int CatId, DateTime Start, DateTime End)>();
        var lastLifetimeCalls = new List<(CategorySummaryKind Kind, int CatId)>();

        var summaryData = StubProxy<ICategorySummaryData>.Create(new()
        {
            [nameof(ICategorySummaryData.GetLifetimeStatsAsync)] = args =>
            {
                var kind = (CategorySummaryKind)args![0]!;
                var catId = (int)args[1]!;
                lastLifetimeCalls.Add((kind, catId));
                return Task.FromResult<EntityLifetimeStatsModel?>(new EntityLifetimeStatsModel
                {
                    TotalSeconds = catId == 1 ? 7200 : 3600,
                    ActiveDays = catId == 1 ? 4 : 2,
                    LongestDaySeconds = 3600,
                    LongestDayDate = "2026-12-19",
                    FirstUsedDate = "2026-11-01",
                    LastUsedDate = "2026-12-21"
                });
            },
            [nameof(ICategorySummaryData.GetSummaryAsync)] = args =>
            {
                var start = (DateTime)args![2]!;
                var end = (DateTime)args[3]!;
                var days = new List<DailyPointModel>();
                for (var d = start.Date; d <= end.Date; d = d.AddDays(1))
                    days.Add(new DailyPointModel { Date = d, Seconds = d == start.Date ? 1800 : 0 });

                var hours = Enumerable.Repeat(0L, 24).ToList();
                hours[14] = 1800;

                return Task.FromResult(new CategorySummaryModel
                {
                    CategoryName = "AI",
                    TotalSeconds = 1800,
                    ActiveDays = 1,
                    AverageDailySeconds = 1800,
                    DailyTrend = days,
                    HourlyDistribution = hours
                });
            },
            [nameof(ICategorySummaryData.GetMembersAsync)] = args =>
            {
                var kind = (CategorySummaryKind)args![0]!;
                var catId = (int)args[1]!;
                var start = (DateTime)args[2]!;
                var end = (DateTime)args[3]!;
                lastMemberCalls.Add((kind, catId, start, end));
                return Task.FromResult(new List<CategoryMemberModel>
                {
                    new() { Id = 10, Name = start.Hour == 14 ? "Cursor-14h" : "Cursor-All", Seconds = 1800, Kind = "app" }
                });
            }
        });

        var categoryService = StubProxy<ICategorys>.Create(new()
        {
            [nameof(ICategorys.GetCategoriesAsync)] = _ => Task.FromResult(new List<CategoryModel> { aiCategory, officeCategory }),
            [nameof(ICategorys.UpdateAsync)] = args =>
            {
                savedCategories.Add((CategoryModel)args![0]!);
                return Task.CompletedTask;
            }
        });

        var appData = StubProxy<IAppData>.Create(new()
        {
            [nameof(IAppData.GetAppsByCategoryIDAsync)] = _ => Task.FromResult<IReadOnlyCollection<AppModel>>(
            [
                new() { ID = 10, Name = "cursor", CategoryID = 1 }
            ])
        });

        var webData = StubProxy<IWebData>.Create(new()
        {
            [nameof(IWebData.GetWebSitesAsync)] = _ => Task.FromResult<IReadOnlyCollection<WebSiteModel>>(
            [
                new() { ID = 20, Title = "ChatGPT", Domain = "chatgpt.com", CategoryID = 1 }
            ])
        });

        var entityData = StubProxy<IEntityData>.Create(new()
        {
            [nameof(IEntityData.GetEntitySummaryAsync)] = _ => Task.FromResult<EntitySummaryModel?>(new EntitySummaryModel
            {
                TotalSeconds = 3600,
                AppSeconds = 2000,
                SiteSeconds = 1600
            })
        });

        var navData = StubProxy<INavigationDataService>.Create(new()
        {
            [$"get_{nameof(INavigationDataService.Data)}"] = _ =>
                CategorySummaryNavigationContext.Create(CategorySummaryKind.Unified, 1, "AI")
        });

        string? navigatedPage = null;
        var navService = StubProxy<INavigationService>.Create(new()
        {
            [nameof(INavigationService.NavigateTo)] = args =>
            {
                navigatedPage = (string?)args![0];
                return null;
            }
        });

        var toastService = StubProxy<IToastService>.Create([]);

        using var vm = new CategorySummaryPageViewModel(
            summaryData, categoryService, webData, appData, navData, entityData, navService, toastService);

        await vm.OnNavigatedToAsync();
        Dispatcher.UIThread.RunJobs();

        // 基本信息 + 生涯 4 卡 + 折线图 + 月度总览 + 成员
        Assert.Equal("AI", vm.CategoryName);
        Assert.Equal(2, vm.CategoryOptions.Count);
        Assert.Equal(1, vm.SelectedCategoryOption?.Id);
        Assert.Contains("1", vm.MemberCountSummary);
        Assert.True(vm.HasRuleSummary);

        Assert.Equal("2h", vm.LifetimeTotalText);
        Assert.Equal("4", vm.LifetimeActiveDaysText);
        Assert.Equal("1h", vm.LifetimeLongestDayText);
        Assert.Equal("2026/11/01", vm.LifetimeFirstDateText);

        Assert.Single(vm.ChartData);
        Assert.Equal(24, vm.ChartData[0].Values.Length);
        Assert.Equal(3600, vm.DataMaximum);
        Assert.Equal(vm.CategoryAccentColor, vm.ChartData[0].Color);

        Assert.NotNull(vm.MonthlyHeatmapData);
        Assert.Single(vm.MonthlyHeatmapData!);
        Assert.Equal("30m", vm.MonthlyTotalText);
        Assert.Equal("50.00%", vm.MonthlyRatioText);

        Assert.Single(vm.SelectedMembers);
        Assert.Equal("Cursor-All", vm.SelectedMembers[0].Name);

        // 点击折线图第 14 小时节点 -> 过滤成员列表
        vm.ColumnSelectedIndex = 14;
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.HasColumnSelection);
        Assert.Equal("14:00", vm.SelectedColumnLabel);
        Assert.Equal("Cursor-14h", vm.SelectedMembers[0].Name);

        // 清除选中 -> 返回全周期
        vm.ClearColumnSelectionCommand.Execute(null);
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.HasColumnSelection);
        Assert.Equal("Cursor-All", vm.SelectedMembers[0].Name);

        // 改分类色 -> 持久化并同步图表颜色
        await vm.ApplyCategoryColorAsync("#E05A47");
        Dispatcher.UIThread.RunJobs();
        Assert.Single(savedCategories);
        Assert.Equal("#E05A47", savedCategories[0].Color);
        Assert.Equal(vm.CategoryAccentColor, vm.ChartData[0].Color);

        // 切换分类下拉 -> 重新加载生涯统计
        vm.SelectedCategoryOption = vm.CategoryOptions[1];
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, vm.CategoryId);
        Assert.Equal("1h", vm.LifetimeTotalText);
        Assert.Contains(lastLifetimeCalls, c => c.CatId == 2);

        // 管理成员按钮 -> 跳转 CategoryMembersPage
        vm.ManageMembersCommand.Execute(null);
        Assert.Equal("CategoryMembersPage", navigatedPage);
    }

    [AvaloniaFact]
    public async Task LifetimeStats_HandlesNullFromOldServerGracefully()
    {
        var summaryData = StubProxy<ICategorySummaryData>.Create(new()
        {
            [nameof(ICategorySummaryData.GetLifetimeStatsAsync)] = _ => Task.FromResult<EntityLifetimeStatsModel?>(null),
            [nameof(ICategorySummaryData.GetSummaryAsync)] = _ => Task.FromResult(new CategorySummaryModel()),
            [nameof(ICategorySummaryData.GetMembersAsync)] = _ => Task.FromResult(new List<CategoryMemberModel>())
        });
        var categoryService = StubProxy<ICategorys>.Create(new()
        {
            [nameof(ICategorys.GetCategoriesAsync)] = _ => Task.FromResult(new List<CategoryModel>
            {
                new() { ID = 1, Name = "AI", IsSystem = false }
            })
        });
        var appData = StubProxy<IAppData>.Create(new()
        {
            [nameof(IAppData.GetAppsByCategoryIDAsync)] = _ => Task.FromResult<IReadOnlyCollection<AppModel>>([])
        });
        var webData = StubProxy<IWebData>.Create(new()
        {
            [nameof(IWebData.GetWebSitesAsync)] = _ => Task.FromResult<IReadOnlyCollection<WebSiteModel>>([])
        });
        var entityData = StubProxy<IEntityData>.Create(new()
        {
            [nameof(IEntityData.GetEntitySummaryAsync)] = _ => Task.FromResult<EntitySummaryModel?>(null)
        });
        var navData = StubProxy<INavigationDataService>.Create(new()
        {
            [$"get_{nameof(INavigationDataService.Data)}"] = _ =>
                CategorySummaryNavigationContext.Create(CategorySummaryKind.App, 1, "AI")
        });

        using var vm = new CategorySummaryPageViewModel(
            summaryData, categoryService, webData, appData, navData, entityData,
            StubProxy<INavigationService>.Create([]), StubProxy<IToastService>.Create([]));

        await vm.OnNavigatedToAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("—", vm.LifetimeTotalText);
        Assert.Equal("—", vm.LifetimeActiveDaysText);
        Assert.Equal("—", vm.LifetimeLongestDayText);
        Assert.Equal("—", vm.LifetimeFirstDateText);
    }

    private class StubProxy<T> : DispatchProxy where T : class
    {
        private Dictionary<string, Func<object?[], object?>> _handlers = [];

        public static T Create(Dictionary<string, Func<object?[], object?>> handlers)
        {
            var proxy = DispatchProxy.Create<T, StubProxy<T>>();
            ((StubProxy<T>)(object)proxy)._handlers = handlers;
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
}
