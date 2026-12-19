using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShiJian.Client.Controls.Apps;
using ShiJian.Client.Controls.Charts;
using ShiJian.Client.Events;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Image;
using ShiJian.Client.Models;
using ShiJian.Client.Servicers;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.Shared.Models.Web;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.ViewModels;
using Xunit;

namespace ShiJian.Tests;

public class AppsPagePerformanceTests
{
    [Fact]
    public void PackIntoRows_HandlesEmptyOddEvenAndSingleColumn()
    {
        Assert.Empty(AppsPageViewModel.PackIntoRows([], 2));

        var items = Enumerable.Range(1, 5)
            .Select(i => new AppsLibraryItem { Key = $"app:{i}", PrimaryId = i, Name = $"App {i}" })
            .ToList();

        var twoColOdd = AppsPageViewModel.PackIntoRows(items, 2);
        Assert.Equal(3, twoColOdd.Count);
        Assert.True(twoColOdd[0].IsTwoColumn);
        Assert.True(twoColOdd[0].HasRight);
        Assert.Equal(1, twoColOdd[0].LeftColumnSpan);
        Assert.Same(items[0], twoColOdd[0].Left);
        Assert.Same(items[1], twoColOdd[0].Right);
        Assert.False(twoColOdd[2].HasRight);
        Assert.Same(items[4], twoColOdd[2].Left);

        var twoColEven = AppsPageViewModel.PackIntoRows(items.Take(4).ToList(), 2);
        Assert.Equal(2, twoColEven.Count);
        Assert.True(twoColEven[1].HasRight);

        var oneCol = AppsPageViewModel.PackIntoRows(items, 1);
        Assert.Equal(5, oneCol.Count);
        Assert.All(oneCol, r =>
        {
            Assert.False(r.IsTwoColumn);
            Assert.False(r.HasRight);
            Assert.Equal(2, r.LeftColumnSpan);
        });
    }

    [AvaloniaFact]
    public void AppsListBox_VirtualizesRowsAndRebindsAfterScrollAndColumnChange()
    {
        var items = Enumerable.Range(0, 300)
            .Select(i => new AppsLibraryItem
            {
                Key = $"app:{i}",
                PrimaryId = i,
                Name = $"App {i}",
                Subtitle = $"app{i}.exe",
                CategoryName = "未分类",
                TotalSeconds = 1000 + i,
                TodaySeconds = 60,
                Past7DaysSeconds = [10, 20, 30, 40, 50, 60, 70],
                Past7DaysLabels = ["1", "2", "3", "4", "5", "6", "7"]
            })
            .ToList();

        var list = new ListBox
        {
            ItemsSource = AppsPageViewModel.PackIntoRows(items, 2),
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
            ItemTemplate = new FuncDataTemplate<AppsLibraryRow>((_, _) =>
            {
                var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse("*,*") };
                var left = new AppsLibraryCard();
                left.Bind(StyledElement.DataContextProperty, new Avalonia.Data.Binding(nameof(AppsLibraryRow.Left)));
                var leftHost = new Border { Child = left };
                leftHost.Bind(Grid.ColumnSpanProperty, new Avalonia.Data.Binding(nameof(AppsLibraryRow.LeftColumnSpan)));
                Grid.SetColumn(leftHost, 0);

                var right = new AppsLibraryCard();
                right.Bind(StyledElement.DataContextProperty, new Avalonia.Data.Binding(nameof(AppsLibraryRow.Right)));
                var rightHost = new Border { Child = right };
                rightHost.Bind(Visual.IsVisibleProperty, new Avalonia.Data.Binding(nameof(AppsLibraryRow.HasRight)));
                Grid.SetColumn(rightHost, 1);

                grid.Children.Add(leftHost);
                grid.Children.Add(rightHost);
                return grid;
            }),
            AutoScrollToSelectedItem = false
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);

        var window = new Window { Width = 1000, Height = 520, Content = list };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            var panel = list.FindDescendantOfType<VirtualizingStackPanel>()!;
            var viewer = list.FindDescendantOfType<ScrollViewer>()!;

            // 150 行中只应实例化首屏及少量预缓冲行，绝不能全量创建
            Assert.InRange(panel.Children.Count, 2, 16);
            Assert.Null(list.ContainerFromIndex(149));

            viewer.ScrollToEnd();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            Assert.Null(list.ContainerFromIndex(0));
            Assert.NotNull(list.ContainerFromIndex(149));
            Assert.InRange(panel.Children.Count, 2, 16);

            // 切到 1 列 + 过滤收缩
            list.ItemsSource = AppsPageViewModel.PackIntoRows(items.Take(3).ToList(), 1);
            viewer.Offset = Vector.Zero;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(3, panel.Children.Count);
            var row0 = (AppsLibraryRow)list.ContainerFromIndex(0)!.DataContext!;
            Assert.False(row0.IsTwoColumn);
            Assert.Equal(2, row0.LeftColumnSpan);
            Assert.False(row0.HasRight);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Imager_LoadAsync_DeduplicatesConcurrentLoadsAndExtractsColor()
    {
        var tempFile = CreateSolidPngTempFile(r: 22, g: 163, b: 74);
        string? extractedKey = null;
        string? extractedHex = null;
        void Handler(string key, string hex)
        {
            if (string.Equals(key, Imager.NormalizeFailureKey(tempFile), StringComparison.OrdinalIgnoreCase))
            {
                extractedKey = key;
                extractedHex = hex;
            }
        }

        Imager.IconColorExtracted += Handler;
        try
        {
            var tasks = Enumerable.Range(0, 8)
                .Select(_ => Imager.LoadAsync(tempFile, decodeWidth: 24))
                .ToArray();
            var bitmaps = await Task.WhenAll(tasks);

            Assert.All(bitmaps, bmp => Assert.Same(bitmaps[0], bmp));
            Assert.NotSame(Imager.GetDefaultBitmap(), bitmaps[0]);
            Assert.NotNull(extractedKey);
            Assert.False(string.IsNullOrWhiteSpace(extractedHex));
            Assert.True(Imager.TryGetDominantColor(tempFile, out var cachedHex));
            Assert.Equal(extractedHex, cachedHex);
        }
        finally
        {
            Imager.IconColorExtracted -= Handler;
            TryDeleteFile(tempFile);
        }
    }

    [AvaloniaFact]
    public async Task AppsPageViewModel_LoadsWithoutBlocking_UpdatesColorOnExtract_AndAssignKeepsRows()
    {
        var greenIcon = CreateSolidPngTempFile(r: 7, g: 193, b: 96);
        var overrideIcon = CreateSolidPngTempFile(r: 220, g: 38, b: 38);

        var uncat = new CategoryModel { ID = 1, Name = "未分类", Color = "#8A8A8A", IsSystem = true };
        var dev = new CategoryModel { ID = 2, Name = "开发", Color = "#5E81AC", IsSystem = false };

        var app1 = new AppModel { ID = 1, Name = "GreenApp", File = "green.exe", IconFile = greenIcon, TotalTime = 3600, CategoryID = 1 };
        var app2 = new AppModel { ID = 2, Name = "OverrideApp", File = "override.exe", IconFile = overrideIcon, TotalTime = 1800, CategoryID = 1 };

        var appData = TestStubProxy<IAppData>.Create(new()
        {
            [nameof(IAppData.GetAllAppsAsync)] = _ => Task.FromResult<IReadOnlyCollection<AppModel>>([app1, app2])
        });
        var siteData = TestStubProxy<IWebSiteData>.Create(new()
        {
            [nameof(IWebSiteData.GetAllWebSitesAsync)] = _ => Task.FromResult<IReadOnlyCollection<WebSiteModel>>([])
        });
        var catData = TestStubProxy<ICategorys>.Create(new()
        {
            [nameof(ICategorys.GetCategoriesAsync)] = _ => Task.FromResult(new List<CategoryModel> { uncat, dev })
        });
        var mergeService = TestStubProxy<IAppMergeService>.Create(new()
        {
            [nameof(IAppMergeService.GetGroupsAsync)] = _ => Task.FromResult<IReadOnlyList<AppMergeGroup>>([])
        });
        var entityData = TestStubProxy<IEntityData>.Create(new()
        {
            [nameof(IEntityData.GetEntityHoursAsync)] = _ => Task.FromResult<EntityHoursModel?>(new EntityHoursModel { Rows = [] })
        });

        var colorStore = new StubColorStore(new Dictionary<string, string>
        {
            ["app:2"] = "#D97706"
        });
        EntityColorResolver.ConfigureOverrideStore(colorStore);

        var vm = new AppsPageViewModel(
            appData,
            siteData,
            TestStubProxy<IWebData>.Create(new()),
            catData,
            entityData,
            mergeService,
            TestStubProxy<IAppUpdateService>.Create(new()),
            TestStubProxy<INavigationService>.Create(new()),
            TestStubProxy<IStateService>.Create(new()),
            TestStubProxy<IToastService>.Create(new()),
            new StubAppEventService());

        try
        {
            await vm.RefreshAsync();
            Dispatcher.UIThread.RunJobs();

            Assert.Single(vm.FilteredRows);
            var item1 = vm.FilteredItems.Single(i => i.PrimaryId == 1);
            var item2 = vm.FilteredItems.Single(i => i.PrimaryId == 2);

            // 初始加载不得阻塞等待图标解码，此时新临时图标不应已进入主色缓存
            Assert.False(Imager.TryGetDominantColor(greenIcon, out _));
            var initialColor1 = item1.SeriesColorHex;
            var initialColor2 = item2.SeriesColorHex;

            // 模拟可见卡片解码图标触发主色提取
            await Imager.LoadAsync(greenIcon, decodeWidth: 24);
            await Imager.LoadAsync(overrideIcon, decodeWidth: 24);
            Dispatcher.UIThread.RunJobs();

            Assert.NotEqual(initialColor1, item1.SeriesColorHex);
            // 手动覆盖颜色的实体不得被图标提取覆盖
            Assert.Equal(initialColor2, item2.SeriesColorHex);

            // 默认「全部」视图下修改分类不应重建 FilteredRows（零闪烁、不丢滚动位置）
            var rowsBeforeAssign = vm.FilteredRows;
            await vm.AssignCategoryAsync(item1, dev);
            Assert.Same(rowsBeforeAssign, vm.FilteredRows);
            Assert.Equal(dev.ID, item1.CategoryId);
            Assert.Equal(dev.Name, item1.CategoryName);
        }
        finally
        {
            EntityColorResolver.ConfigureOverrideStore(null);
            vm.Dispose();
            TryDeleteFile(greenIcon);
            TryDeleteFile(overrideIcon);
        }
    }

    [AvaloniaFact]
    public void SparklineChart_ResetsTooltipOnValuesChange_AndRendersZeroSeriesSafely()
    {
        var chart = new SparklineChart
        {
            Width = 220,
            Height = 80,
            Values = [0, 0, 0, 0, 0, 0, 0],
            Labels = ["1", "2", "3", "4", "5", "6", "7"],
            StrokeHex = "#5E81AC",
            TrackBrush = Brushes.Gray,
            DotCenterBrush = Brushes.White
        };

        var window = new Window { Width = 240, Height = 100, Content = chart };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            ToolTip.SetTip(chart, "old tooltip");
            chart.Values = [100, 200, 300, 400, 500, 600, 700];
            Dispatcher.UIThread.RunJobs();

            Assert.Null(ToolTip.GetTip(chart));

            // 再切回全零序列，确保面积渐变跳过路径不抛异常
            chart.Values = [0, 0, 0, 0, 0, 0, 0];
            chart.StrokeHex = "#BF616A";
            chart.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            window.Close();
        }
    }

    private static string CreateSolidPngTempFile(byte r, byte g, byte b, byte a = 255)
    {
        var path = Path.Combine(Path.GetTempPath(), $"shijian-perf-{Guid.NewGuid():N}.png");
        using var bmp = new WriteableBitmap(
            new PixelSize(16, 16),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);
        using (var fb = bmp.Lock())
        {
            var rowBytes = fb.Size.Width * 4;
            var buffer = new byte[fb.RowBytes * fb.Size.Height];
            for (var y = 0; y < fb.Size.Height; y++)
            {
                var rowStart = y * fb.RowBytes;
                for (var x = 0; x < rowBytes; x += 4)
                {
                    buffer[rowStart + x + 0] = b;
                    buffer[rowStart + x + 1] = g;
                    buffer[rowStart + x + 2] = r;
                    buffer[rowStart + x + 3] = a;
                }
            }
            Marshal.Copy(buffer, 0, fb.Address, buffer.Length);
        }
        bmp.Save(path);
        return path;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // ignored
        }
    }

    private sealed class StubAppEventService : IAppEventService
    {
        public IObservable<AppChangedEvent> AppChanged => NeverObservable<AppChangedEvent>.Instance;
        public IObservable<WebSiteChangedEvent> WebSiteChanged => NeverObservable<WebSiteChangedEvent>.Instance;
        public long ChangeVersion => 0;
        public void PublishAppChanged(AppModel app, AppChangeType changeType) { }
        public void PublishWebSiteChanged(WebSiteModel site, AppChangeType changeType) { }
    }

    private sealed class NeverObservable<T> : IObservable<T>
    {
        public static readonly NeverObservable<T> Instance = new();
        public IDisposable Subscribe(IObserver<T> observer) => EmptyDisposable.Instance;
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static readonly EmptyDisposable Instance = new();
        public void Dispose() { }
    }

    private sealed class StubColorStore(Dictionary<string, string> map) : IEntityColorStore
    {
        public event Action<string, string?>? ColorChanged;

        public IReadOnlyDictionary<string, string> GetOverridesSnapshot() => map;

        public string? GetOverride(string? entityKey) =>
            entityKey != null && map.TryGetValue(entityKey, out var hex) ? hex : null;

        public Task SetOverrideAsync(string entityKey, string hexColor)
        {
            map[entityKey] = hexColor;
            ColorChanged?.Invoke(entityKey, hexColor);
            return Task.CompletedTask;
        }

        public Task ClearOverrideAsync(string entityKey)
        {
            map.Remove(entityKey);
            ColorChanged?.Invoke(entityKey, null);
            return Task.CompletedTask;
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
}
