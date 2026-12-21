using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using ShiJian.Client.Controls;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Models;
using ShiJian.Client.Servicers.Instances;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Shared.Models;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Models.Web;
using ShiJian.Client.Shared.Servicers.Interfaces;
using ShiJian.Client.ViewModels;
using Xunit;

namespace ShiJian.Tests;

public class ShellLauncherTests
{
    [Fact]
    public async Task EnsureBackendReadyAsync_WhenAutoLaunchDisabled_SkipsProbeAndLaunch()
    {
        var probeCount = 0;
        var launchCount = 0;
        var launcher = new ShellLauncher(
            healthCheckAsync: _ =>
            {
                probeCount++;
                return Task.FromResult(false);
            },
            isAutoLaunchEnabled: () => false,
            resolveShellPath: () => @"C:\Program Files\ShiJian\shijian-shell.exe",
            fileExists: _ => true,
            startShellProcess: _ =>
            {
                launchCount++;
                return true;
            });

        var ready = await launcher.EnsureBackendReadyAsync();

        Assert.True(ready);
        Assert.Equal(0, probeCount);
        Assert.Equal(0, launchCount);
    }

    [Fact]
    public async Task EnsureBackendReadyAsync_WhenServerAlreadyHealthy_DoesNotLaunchShell()
    {
        var probeCount = 0;
        var launchCount = 0;
        var launcher = new ShellLauncher(
            healthCheckAsync: _ =>
            {
                probeCount++;
                return Task.FromResult(true);
            },
            isAutoLaunchEnabled: () => true,
            resolveShellPath: () => @"C:\Program Files\ShiJian\shijian-shell.exe",
            fileExists: _ => true,
            startShellProcess: _ =>
            {
                launchCount++;
                return true;
            });

        var ready = await launcher.EnsureBackendReadyAsync();

        Assert.True(ready);
        Assert.Equal(1, probeCount);
        Assert.Equal(0, launchCount);
    }

    [Fact]
    public async Task EnsureBackendReadyAsync_WhenServerDown_LaunchesShellAndWaitsUntilHealthy()
    {
        var probeCount = 0;
        var launchCount = 0;
        string? launchedPath = null;
        var launcher = new ShellLauncher(
            healthCheckAsync: _ =>
            {
                probeCount++;
                return Task.FromResult(probeCount >= 3);
            },
            isAutoLaunchEnabled: () => true,
            resolveShellPath: () => @"C:\Program Files\ShiJian\shijian-shell.exe",
            fileExists: _ => true,
            startShellProcess: path =>
            {
                launchCount++;
                launchedPath = path;
                return true;
            },
            readyTimeout: TimeSpan.FromSeconds(2),
            pollInterval: TimeSpan.FromMilliseconds(10));

        var ready = await launcher.EnsureBackendReadyAsync();

        Assert.True(ready);
        Assert.Equal(1, launchCount);
        Assert.Equal(@"C:\Program Files\ShiJian\shijian-shell.exe", launchedPath);
        Assert.Equal(3, probeCount);
    }

    [Fact]
    public async Task EnsureBackendReadyAsync_WhenShellExecutableMissing_ReturnsFalseWithoutLaunching()
    {
        var launchCount = 0;
        var launcher = new ShellLauncher(
            healthCheckAsync: _ => Task.FromResult(false),
            isAutoLaunchEnabled: () => true,
            resolveShellPath: () => @"C:\Program Files\ShiJian\shijian-shell.exe",
            fileExists: _ => false,
            startShellProcess: _ =>
            {
                launchCount++;
                return true;
            },
            readyTimeout: TimeSpan.FromSeconds(2),
            pollInterval: TimeSpan.FromMilliseconds(10));

        var ready = await launcher.EnsureBackendReadyAsync();

        Assert.False(ready);
        Assert.Equal(0, launchCount);
    }

    [Fact]
    public async Task EnsureBackendReadyAsync_WhenServerNeverBecomesHealthy_TimesOutAndReturnsFalse()
    {
        var launchCount = 0;
        var probeCount = 0;
        var launcher = new ShellLauncher(
            healthCheckAsync: _ =>
            {
                probeCount++;
                return Task.FromResult(false);
            },
            isAutoLaunchEnabled: () => true,
            resolveShellPath: () => @"C:\Program Files\ShiJian\shijian-shell.exe",
            fileExists: _ => true,
            startShellProcess: _ =>
            {
                launchCount++;
                return true;
            },
            readyTimeout: TimeSpan.FromMilliseconds(120),
            pollInterval: TimeSpan.FromMilliseconds(20));

        var ready = await launcher.EnsureBackendReadyAsync();

        Assert.False(ready);
        Assert.Equal(1, launchCount);
        Assert.True(probeCount >= 2);
    }

    [AvaloniaFact]
    public async Task MainViewModel_CheckConnection_RefreshesCurrentPageOnlyWhenRecoveringFromDisconnected()
    {
        var isHealthy = true;
        var configLoadCount = 0;
        var categoryLoadCount = 0;
        var webCategoryLoadCount = 0;

        var categories = StubProxy<ICategorys>.Create(new()
        {
            [nameof(ICategorys.GetCategoriesAsync)] = _ =>
            {
                categoryLoadCount++;
                return Task.FromResult(new List<CategoryModel>());
            }
        });

        var webData = StubProxy<IWebData>.Create(new()
        {
            [nameof(IWebData.GetWebSiteCategoriesAsync)] = _ =>
            {
                webCategoryLoadCount++;
                return Task.FromResult<IReadOnlyList<WebSiteCategoryModel>>(Array.Empty<WebSiteCategoryModel>());
            }
        });

        var serviceProvider = StubProxy<IServiceProvider>.Create(new()
        {
            [nameof(IServiceProvider.GetService)] = args =>
            {
                var requested = args?[0] as Type;
                if (requested == typeof(ICategorys)) return categories;
                if (requested == typeof(IWebData)) return webData;
                return null;
            }
        });

        var appConfig = StubProxy<IAppConfig>.Create(new()
        {
            [nameof(IAppConfig.GetConfig)] = _ => new ConfigModel(),
            [nameof(IAppConfig.LoadAsync)] = _ =>
            {
                configLoadCount++;
                return Task.CompletedTask;
            }
        });

        var apiClient = StubProxy<IShiJianApiClient>.Create(new()
        {
            [nameof(IShiJianApiClient.HealthCheckAsync)] = _ => Task.FromResult(isHealthy)
        });

        var vm = new MainViewModel(
            serviceProvider,
            appConfig,
            apiClient,
            StubProxy<IProcessService>.Create(new()));

        var pageContainer = new PageContainer();
        var stubPageVm = new TrackingModelBase();
        typeof(PageContainer)
            .GetProperty(nameof(PageContainer.CurrentViewModel))!
            .SetValue(pageContainer, stubPageVm);
        vm.PageContainer = pageContainer;

        try
        {
            // Checking -> Connected: should load config, NOT refresh current page or reload categories
            await vm.CheckConnectionAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ConnectionStatus.Connected, vm.ConnectionStatus);
            Assert.Equal(1, configLoadCount);
            Assert.Equal(0, categoryLoadCount);
            Assert.Equal(0, webCategoryLoadCount);
            Assert.Equal(0, stubPageVm.RefreshCount);

            // Connected -> Disconnected
            isHealthy = false;
            await vm.CheckConnectionAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ConnectionStatus.Disconnected, vm.ConnectionStatus);
            Assert.Equal(0, stubPageVm.RefreshCount);

            // Disconnected -> Connected: should reload config, categories, AND refresh current page
            isHealthy = true;
            await vm.CheckConnectionAsync();
            for (var i = 0; i < 20 && (stubPageVm.RefreshCount == 0 || categoryLoadCount == 0 || webCategoryLoadCount == 0); i++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10);
            }

            Assert.Equal(ConnectionStatus.Connected, vm.ConnectionStatus);
            Assert.Equal(2, configLoadCount);
            Assert.Equal(1, categoryLoadCount);
            Assert.Equal(1, webCategoryLoadCount);
            Assert.Equal(1, stubPageVm.RefreshCount);
        }
        finally
        {
            vm.Dispose();
        }
    }

    private sealed class TrackingModelBase : ModelBase
    {
        public int RefreshCount { get; private set; }

        public override Task RefreshAsync()
        {
            RefreshCount++;
            return Task.CompletedTask;
        }
    }

    private class StubProxy<T> : DispatchProxy where T : class
    {
        private Dictionary<string, Func<object?[]?, object?>> _handlers = new();

        public static T Create(Dictionary<string, Func<object?[]?, object?>> handlers)
        {
            var proxy = Create<T, StubProxy<T>>();
            ((StubProxy<T>)(object)proxy)._handlers = handlers;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod != null && _handlers.TryGetValue(targetMethod.Name, out var handler))
            {
                return handler(args);
            }

            var returnType = targetMethod?.ReturnType;
            if (returnType == null || returnType == typeof(void))
                return null;
            if (returnType == typeof(Task))
                return Task.CompletedTask;
            if (returnType.IsValueType)
                return Activator.CreateInstance(returnType);
            return null;
        }
    }
}
