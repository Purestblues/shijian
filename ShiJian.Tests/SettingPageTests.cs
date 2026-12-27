using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShiJian.Client;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.Controls.SettingPanel;
using ShiJian.Client.Librarys;
using ShiJian.Client.Models;
using ShiJian.Client.Platform.Abstractions.Primitives;
using ShiJian.Client.Servicers.Updater;
using ShiJian.Client.Shared.Helpers;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.ViewModels;
using Xunit;

namespace ShiJian.Tests;

public class SettingPageTests
{
    [Fact]
    public void AppVersionHelper_PreservesForkSuffixAndNormalizesTag()
    {
        var displayVersion = AppVersionHelper.GetDisplayVersion(typeof(AppVersionHelper).Assembly);
        Assert.False(string.IsNullOrWhiteSpace(displayVersion));
        Assert.DoesNotContain('+', displayVersion);

        Assert.Equal("1.3.4-fork.11", AppVersionHelper.NormalizeTagVersion("v1.3.4-fork.11"));
        Assert.Equal("2.0.0-dev", AppVersionHelper.NormalizeTagVersion("V2.0.0-dev"));
        Assert.Equal(string.Empty, AppVersionHelper.NormalizeTagVersion("   "));
    }

    [Fact]
    public void GithubRelease_IsCanUpdate_HandlesNormalizedVersionsAndEmptyInfo()
    {
        var same = new GithubRelease("https://example.invalid", "1.3.4-fork.11");
        same.Info.Version = "1.3.4-fork.11";
        Assert.False(same.IsCanUpdate());

        var sameWithVPrefix = new GithubRelease("https://example.invalid", "v1.3.4-fork.11");
        sameWithVPrefix.Info.Version = "1.3.4-fork.11";
        Assert.False(sameWithVPrefix.IsCanUpdate());

        var newer = new GithubRelease("https://example.invalid", "1.3.4-fork.11");
        newer.Info.Version = "1.3.4-fork.12";
        Assert.True(newer.IsCanUpdate());

        var emptyRemote = new GithubRelease("https://example.invalid", "1.3.4-fork.11");
        Assert.False(emptyRemote.IsCanUpdate());
    }

    [Fact]
    public void SettingPageModel_ClampsTabIndexAndUpdatesActiveFlags()
    {
        var model = new SettingPageModel();
        var changedProps = new List<string>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null) changedProps.Add(e.PropertyName);
        };

        Assert.True(model.IsTab0Selected);
        Assert.False(model.IsTab3Selected);

        model.TabbarSelectedIndex = 3;
        Assert.Equal(3, model.TabbarSelectedIndex);
        Assert.False(model.IsTab0Selected);
        Assert.True(model.IsTab3Selected);
        Assert.Contains(nameof(SettingPageModel.IsTab3Selected), changedProps);

        model.TabbarSelectedIndex = 99;
        Assert.Equal(5, model.TabbarSelectedIndex);
        Assert.True(model.IsTab5Selected);

        model.TabbarSelectedIndex = -5;
        Assert.Equal(0, model.TabbarSelectedIndex);
        Assert.True(model.IsTab0Selected);
    }

    [Fact]
    public void GeneralAndBehaviorModels_MapEveryConfigToDiscreteTabsAndDropRetentionUi()
    {
        var validGeneralGroups = new HashSet<string>(StringComparer.Ordinal)
        {
            "基础", "Basics",
            "概览页", "Overview",
            "外观", "Appearance",
            "采集与统计", "Tracking"
        };
        var validBehaviorGroups = new HashSet<string>(StringComparer.Ordinal)
        {
            "监测偏好", "Monitoring",
            "忽略应用", "Ignore Application",
            "忽略URL", "Ignore URL",
            "应用白名单", "Application Whitelist"
        };

        foreach (var pi in typeof(GeneralModel).GetProperties())
        {
            var attrs = pi.GetCustomAttributes<ConfigAttribute>().ToList();
            if (pi.Name == nameof(GeneralModel.DataRetentionDays))
            {
                Assert.Empty(attrs);
                continue;
            }

            foreach (var attr in attrs)
            {
                Assert.Contains(attr.Group, validGeneralGroups);
            }
        }

        foreach (var pi in typeof(BehaviorModel).GetProperties())
        {
            foreach (var attr in pi.GetCustomAttributes<ConfigAttribute>())
            {
                Assert.Contains(attr.Group, validBehaviorGroups);
            }
        }
    }

    [AvaloniaFact]
    public void SettingPanel_IncludeGroups_FiltersRenderedGroupsAndPreservesSiblingProperties()
    {
        var originalLang = SystemLanguage.CurrentLanguage;
        SystemLanguage.CurrentLanguage = CultureCode.ZhCn;

        var config = new GeneralModel
        {
            Language = 1,
            ThemeColor = "#FF112233",
            Theme = 2
        };

        var basicPanel = new SettingPanel
        {
            IncludeGroups = "基础|Basics|概览页|Overview",
            Data = config
        };
        var appearancePanel = new SettingPanel
        {
            IncludeGroups = "外观|Appearance",
            Data = config
        };

        var window = new Window
        {
            Width = 600,
            Height = 600,
            Content = new StackPanel
            {
                Children = { basicPanel, appearancePanel }
            }
        };

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var basicHeaders = basicPanel.GetVisualDescendants()
                .OfType<TextBlock>()
                .Select(t => t.Text)
                .ToList();
            Assert.Contains("基础", basicHeaders);
            Assert.Contains("概览页", basicHeaders);
            Assert.DoesNotContain("外观", basicHeaders);

            var appearanceHeaders = appearancePanel.GetVisualDescendants()
                .OfType<TextBlock>()
                .Select(t => t.Text)
                .ToList();
            Assert.Contains("外观", appearanceHeaders);
            Assert.DoesNotContain("基础", appearanceHeaders);

            // 深拷贝并写回同一份数据对象的某一项时，不应破坏另一分页持有的字段值
            var updated = Assert.IsType<GeneralModel>(SettingPanel.DeepCopy(appearancePanel.Data, typeof(GeneralModel)));
            updated.Theme = 1;
            basicPanel.Data = updated;
            appearancePanel.Data = updated;

            var latestBasic = Assert.IsType<GeneralModel>(basicPanel.Data);
            Assert.Equal("#FF112233", latestBasic.ThemeColor);
            Assert.Equal(1, latestBasic.Language);
            Assert.Equal(1, latestBasic.Theme);
        }
        finally
        {
            SystemLanguage.CurrentLanguage = originalLang;
            window.Close();
        }
    }

    [Fact]
    public void SettingPageModel_WebDavPropertiesAndBusyState_NotifyProperly()
    {
        var model = new SettingPageModel();
        var changed = new List<string>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null) changed.Add(e.PropertyName);
        };

        Assert.True(model.WebDavNotBusy);
        model.WebDavBusy = true;
        Assert.False(model.WebDavNotBusy);
        Assert.Contains(nameof(SettingPageModel.WebDavBusy), changed);
        Assert.Contains(nameof(SettingPageModel.WebDavNotBusy), changed);

        Assert.False(model.HasWebDavRemoteBackups);
        model.WebDavRemoteBackups =
        [
            new ShiJian.Client.Shared.Models.Data.RemoteBackupItem
            {
                FileName = "shijian-20261114.shijian-backup",
                SizeBytes = 2048,
                LastModified = "2026-11-14",
                DeviceName = "DEV-PC"
            }
        ];
        Assert.True(model.HasWebDavRemoteBackups);
    }

    [Fact]
    public void SettingPageModel_S3PropertiesAndBusyState_NotifyProperly()
    {
        var model = new SettingPageModel();
        var changed = new List<string>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null) changed.Add(e.PropertyName);
        };

        Assert.True(model.S3NotBusy);
        Assert.True(model.S3ForcePathStyle);
        Assert.Equal("auto", model.S3Region);
        Assert.Equal("ShiJian", model.S3Prefix);

        model.S3Busy = true;
        Assert.False(model.S3NotBusy);
        Assert.Contains(nameof(SettingPageModel.S3Busy), changed);
        Assert.Contains(nameof(SettingPageModel.S3NotBusy), changed);

        model.S3ForcePathStyle = false;
        Assert.False(model.S3ForcePathStyle);
        Assert.Contains(nameof(SettingPageModel.S3ForcePathStyle), changed);
    }

    [AvaloniaFact]
    public async Task SettingPageViewModel_S3TestAndLoadBackups_CallApiAndSetModalTitle()
    {
        bool testCalled = false;
        bool listCalled = false;
        using var vm = CreateViewModel(
            apiHandlers: new()
            {
                [nameof(ShiJian.Client.Librarys.Api.IShiJianApiClient.TestS3Async)] = _ =>
                {
                    testCalled = true;
                    return Task.FromResult(new ShiJian.Client.Shared.Models.Data.S3TestResult
                    {
                        Ok = true,
                        Message = "OK",
                        RemoteUrl = "https://r2.example.com/b/ShiJian/",
                        BackupCount = 1
                    });
                },
                [nameof(ShiJian.Client.Librarys.Api.IShiJianApiClient.GetS3BackupsAsync)] = _ =>
                {
                    listCalled = true;
                    return Task.FromResult(new List<ShiJian.Client.Shared.Models.Data.RemoteBackupItem>
                    {
                        new()
                        {
                            FileName = "shijian_test_20261219T060000Z.shijian-backup",
                            SizeBytes = 1024,
                            LastModified = "2026-12-19T06:00:00Z",
                            DeviceName = "test"
                        }
                    });
                }
            });

        vm.S3Endpoint = "https://r2.example.com";
        vm.S3Bucket = "b";
        vm.S3AccessKeyId = "ak";
        vm.S3SecretAccessKey = "sk";

        vm.TestS3Command.Execute(null);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.True(testCalled);

        vm.LoadS3BackupsCommand.Execute(null);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.True(listCalled);
        Assert.True(vm.WebDavRemoteModalVisible);
        Assert.True(vm.HasWebDavRemoteBackups);
        Assert.Equal("S3 云端备份历史", vm.RemoteModalTitle);
    }

    [Fact]
    public async Task SettingPageViewModel_ExportBackup_WritesArchiveInsteadOfCsv()
    {
        var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"shijian-test-{Guid.NewGuid():N}.shijian-backup");
        var csvDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"shijian-csv-{Guid.NewGuid():N}");
        byte[] expectedBytes = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00];
        bool csvDataCalled = false;
        bool csvWebCalled = false;
        bool savePickerCalled = false;
        bool? exportedIncludeCloud = null;
        string? exportedPassword = "unset";

        try
        {
            using var vm = CreateViewModel(
                dialogHandlers: new()
                {
                    [nameof(ShiJian.Client.Servicers.Interfaces.IDialogService.ShowSaveFilePickerAsync)] = _ =>
                    {
                        savePickerCalled = true;
                        return Task.FromResult<string?>(tempFile);
                    },
                    [nameof(ShiJian.Client.Servicers.Interfaces.IDialogService.ShowFolderPickerAsync)] = _ => Task.FromResult<string?>(csvDir)
                },
                dataHandlers: new()
                {
                    [nameof(ShiJian.Client.Shared.Servicers.Interfaces.IData.ExportToExcelAsync)] = _ =>
                    {
                        csvDataCalled = true;
                        return Task.CompletedTask;
                    }
                },
                webDataHandlers: new()
                {
                    [nameof(ShiJian.Client.Shared.Servicers.Interfaces.IWebData.ExportAsync)] = _ =>
                    {
                        csvWebCalled = true;
                        return Task.CompletedTask;
                    }
                },
                apiHandlers: new()
                {
                    [nameof(ShiJian.Client.Librarys.Api.IShiJianApiClient.ExportBackupAsync)] = args =>
                    {
                        exportedIncludeCloud = args.Length > 2 && args[2] is bool b ? b : null;
                        exportedPassword = args.Length > 3 ? args[3] as string : null;
                        return Task.FromResult((expectedBytes, "backup.shijian-backup"));
                    }
                });

            vm.ExportDataCommand.Execute(null);
            Assert.True(vm.BackupExportModalVisible);
            Assert.False(vm.BackupExportIncludeCloudData);
            Assert.True(vm.CanConfirmBackupExport);

            vm.ConfirmBackupExportCommand.Execute(null);
            await Task.Delay(50, TestContext.Current.CancellationToken);

            Assert.True(savePickerCalled);
            Assert.False(csvDataCalled);
            Assert.False(csvWebCalled);
            Assert.Equal(false, exportedIncludeCloud);
            Assert.Null(exportedPassword);
            Assert.False(vm.BackupExportModalVisible);
            Assert.True(System.IO.File.Exists(tempFile));
            Assert.Equal(expectedBytes, await System.IO.File.ReadAllBytesAsync(tempFile, TestContext.Current.CancellationToken));

            vm.ExportCsvCommand.Execute(null);
            await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.True(csvDataCalled);
            Assert.True(csvWebCalled);
        }
        finally
        {
            if (System.IO.File.Exists(tempFile)) System.IO.File.Delete(tempFile);
        }
    }

    [AvaloniaFact]
    public async Task SettingPageViewModel_ExportBackupWithCloudData_EnforcesPasswordAndClearsAfterExport()
    {
        var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"shijian-enc-{Guid.NewGuid():N}.shijian-backup");
        bool apiCalled = false;
        bool? capturedCloud = null;
        string? capturedPassword = null;

        try
        {
            using var vm = CreateViewModel(
                dialogHandlers: new()
                {
                    [nameof(ShiJian.Client.Servicers.Interfaces.IDialogService.ShowSaveFilePickerAsync)] = _ =>
                        Task.FromResult<string?>(tempFile)
                },
                apiHandlers: new()
                {
                    [nameof(ShiJian.Client.Librarys.Api.IShiJianApiClient.ExportBackupAsync)] = args =>
                    {
                        apiCalled = true;
                        capturedCloud = args.Length > 2 && args[2] is bool b ? b : null;
                        capturedPassword = args.Length > 3 ? args[3] as string : null;
                        return Task.FromResult((new byte[] { 1, 2, 3, 4 }, "enc.shijian-backup"));
                    }
                });

            vm.ExportDataCommand.Execute(null);
            vm.BackupExportIncludeCloudData = true;
            Assert.False(vm.CanConfirmBackupExport);
            Assert.True(vm.HasBackupExportError);

            vm.ConfirmBackupExportCommand.Execute(null);
            await Task.Delay(30, TestContext.Current.CancellationToken);
            Assert.False(apiCalled);

            // 长度不足 8 位仍被阻断
            vm.BackupExportPassword = "short";
            vm.BackupExportConfirmPassword = "short";
            Assert.False(vm.CanConfirmBackupExport);

            // 两次不一致仍被阻断
            vm.BackupExportPassword = "StrongPassword#1";
            vm.BackupExportConfirmPassword = "StrongPassword#2";
            Assert.False(vm.CanConfirmBackupExport);

            // 合法密码且一致 -> 允许导出并在完成后清空内存密码
            vm.BackupExportConfirmPassword = "StrongPassword#1";
            Assert.True(vm.CanConfirmBackupExport);
            Assert.False(vm.HasBackupExportError);

            vm.ConfirmBackupExportCommand.Execute(null);
            await Task.Delay(50, TestContext.Current.CancellationToken);

            Assert.True(apiCalled);
            Assert.Equal(true, capturedCloud);
            Assert.Equal("StrongPassword#1", capturedPassword);
            Assert.False(vm.BackupExportModalVisible);
            Assert.Equal(string.Empty, vm.BackupExportPassword);
            Assert.Equal(string.Empty, vm.BackupExportConfirmPassword);
        }
        finally
        {
            if (System.IO.File.Exists(tempFile)) System.IO.File.Delete(tempFile);
        }
    }

    [AvaloniaFact]
    public async Task SettingPageViewModel_ImportEncryptedBackup_PromptsPasswordRejectsWrongAndReloadsOnSuccess()
    {
        var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"shijian-imp-{Guid.NewGuid():N}.shijian-backup");
        await System.IO.File.WriteAllBytesAsync(tempFile, [0x50, 0x4B, 0x03, 0x04], TestContext.Current.CancellationToken);
        bool importCalled = false;
        string? importPwd = null;
        bool reloadCalled = false;

        try
        {
            using var vm = CreateViewModel(
                dialogHandlers: new()
                {
                    [nameof(ShiJian.Client.Servicers.Interfaces.IDialogService.ShowOpenFilePickerAsync)] = _ =>
                        Task.FromResult<string?>(tempFile),
                    [nameof(ShiJian.Client.Servicers.Interfaces.IDialogService.ShowActionDialogAsync)] = _ =>
                        Task.FromResult(0)
                },
                apiHandlers: new()
                {
                    [nameof(ShiJian.Client.Librarys.Api.IShiJianApiClient.InspectBackupAsync)] = args =>
                    {
                        var pwd = args.Length > 1 ? args[1] as string : null;
                        if (string.IsNullOrEmpty(pwd))
                        {
                            return Task.FromResult(new ShiJian.Client.Shared.Models.Data.BackupInspectResult
                            {
                                Valid = true,
                                Compatible = true,
                                RequiresPassword = true,
                                Manifest = new() { Encrypted = true, IncludesCloudBackupData = true }
                            });
                        }
                        if (pwd != "GoodPass#2026")
                        {
                            throw new InvalidOperationException("密码错误或数据包已损坏");
                        }
                        return Task.FromResult(new ShiJian.Client.Shared.Models.Data.BackupInspectResult
                        {
                            Valid = true,
                            Compatible = true,
                            Sha256Verified = true,
                            SqliteIntegrityOk = true,
                            RequiresPassword = false,
                            Manifest = new()
                            {
                                FormatVersion = 2,
                                AppVersion = "3.3.0",
                                SchemaVersion = 10,
                                IncludesConfig = true,
                                IncludesPluginRegistry = true,
                                IncludesCloudBackupData = true,
                                Encrypted = true,
                                Counts = new() { Apps = 2, DailyLogs = 3 }
                            }
                        });
                    },
                    [nameof(ShiJian.Client.Librarys.Api.IShiJianApiClient.ImportBackupAsync)] = args =>
                    {
                        importCalled = true;
                        importPwd = args.Length > 2 ? args[2] as string : null;
                        return Task.FromResult(new ShiJian.Client.Shared.Models.Data.BackupImportResult
                        {
                            Mode = "merge",
                            RestoredConfig = true,
                            RestoredCloudBackupData = true,
                            RestoredPluginRegistry = true,
                            Counts = new() { DailyLogs = 3, HoursLogs = 5, WebBrowseLogs = 1 }
                        });
                    }
                },
                appConfigReloadHandler: () =>
                {
                    reloadCalled = true;
                    return Task.CompletedTask;
                });

            vm.ImportBackupCommand.Execute(null);
            await Task.Delay(50, TestContext.Current.CancellationToken);

            Assert.True(vm.BackupImportPasswordModalVisible);
            Assert.False(importCalled);

            // 错误密码：展示错误，不调用 ImportBackupAsync
            vm.BackupImportPassword = "WrongPassword";
            vm.ConfirmBackupImportPasswordCommand.Execute(null);
            await Task.Delay(50, TestContext.Current.CancellationToken);

            Assert.True(vm.BackupImportPasswordModalVisible);
            Assert.True(vm.HasBackupImportPasswordError);
            Assert.False(importCalled);

            // 正确密码：解锁并完成导入 + 重载配置 + 清空密码
            vm.BackupImportPassword = "GoodPass#2026";
            vm.ConfirmBackupImportPasswordCommand.Execute(null);
            await Task.Delay(60, TestContext.Current.CancellationToken);

            Assert.False(vm.BackupImportPasswordModalVisible);
            Assert.Equal(string.Empty, vm.BackupImportPassword);
            Assert.True(importCalled);
            Assert.Equal("GoodPass#2026", importPwd);
            Assert.True(reloadCalled);
        }
        finally
        {
            if (System.IO.File.Exists(tempFile)) System.IO.File.Delete(tempFile);
        }
    }

    [AvaloniaFact]
    public void SettingPage_DataTabAndModals_RenderBackupWebDavAndSaveButton()
    {
        using var vm = CreateViewModel();
        vm.TabbarSelectedIndex = 3;
        vm.MergeEditorVisible = true;
        vm.WebDavRemoteModalVisible = true;
        vm.WebDavRemoteBackups =
        [
            new ShiJian.Client.Shared.Models.Data.RemoteBackupItem
            {
                FileName = "shijian-20261114.shijian-backup",
                SizeBytes = 4096,
                LastModified = "2026-11-14T03:00:00Z",
                DeviceName = "TEST-PC"
            }
        ];

        var page = new ShiJian.Client.Views.SettingPage(vm);
        var window = new Window
        {
            Width = 1280,
            Height = 900,
            Content = page
        };

        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var texts = page.GetVisualDescendants()
                .OfType<TextBlock>()
                .Select(t => t.Text)
                .Where(t => !string.IsNullOrEmpty(t))
                .ToList();

            Assert.Contains("导出备份", texts);
            Assert.Contains("导入备份", texts);
            Assert.Contains("选择备份包", texts);
            Assert.Contains("导出 CSV", texts);
            Assert.Contains("WebDAV 云同步", texts);
            Assert.Contains("S3 云同步", texts);
            Assert.Contains("Endpoint 地址", texts);
            Assert.Contains("Bucket 名称", texts);
            Assert.Contains("Region 区域", texts);
            Assert.Contains("Access Key ID", texts);
            Assert.Contains("Secret Access Key", texts);
            Assert.Contains("测试连接", texts);
            Assert.Contains("立即同步", texts);
            Assert.Contains("云端备份历史", texts);
            Assert.DoesNotContain("导出为csv格式", texts);

            var toggles = page.GetVisualDescendants()
                .OfType<ShiJian.Client.Controls.Toggle.Toggle>()
                .ToList();
            Assert.Contains(toggles, t => t.OnText == "开" && t.OffText == "关");

            // 弹窗内容现托管在 <base:PageModal> 的 ModalContent 中（关闭态未挂入可视化树，DynamicResource 尚未解析）；
            // 先收集页面上的弹窗，再挂载到同一 Window 下以触发 DynamicResource 解析和可视树布局。
            var modals = page.GetVisualDescendants().OfType<PageModal>().ToList();
            var pageButtons = page.GetVisualDescendants()
                .OfType<ShiJian.Client.Controls.Button.Button>()
                .Select(b => b.Content?.ToString())
                .ToList();
            var pageScrolls = page.GetVisualDescendants()
                .OfType<ScrollViewer>()
                .Where(s => s.Name != "ContentScrollViewer")
                .ToList();

            var modalHost = new Panel { DataContext = vm };
            foreach (var modal in modals)
            {
                if (modal.ModalContent is not { } content) continue;
                modal.ClearValue(PageModal.ModalContentProperty);
                modalHost.Children.Add(content);
            }

            window.Content = modalHost;
            Dispatcher.UIThread.RunJobs();

            var buttonContents = pageButtons
                .Concat(modalHost.GetVisualDescendants()
                    .OfType<ShiJian.Client.Controls.Button.Button>()
                    .Select(b => b.Content?.ToString()))
                .ToList();
            Assert.Contains("保存", buttonContents);

            var modalScrolls = pageScrolls
                .Concat(modalHost.GetVisualDescendants().OfType<ScrollViewer>())
                .Distinct()
                .ToList();
            Assert.True(modalScrolls.Count >= 2);
            Assert.All(modalScrolls, sv => Assert.True(sv.ClipToBounds));
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void SettingPageViewModel_MergeGroupErrorClearsWhenTwoMembersSelected()
    {
        var apps = new IReadOnlyCollection<ShiJian.Client.Shared.Models.AppModel>[]
        {
            new List<ShiJian.Client.Shared.Models.AppModel>
            {
                new() { ID = 1, Name = "Code", Description = "Visual Studio Code", TotalTime = 1200 },
                new() { ID = 2, Name = "devenv", Description = "Visual Studio", TotalTime = 600 }
            }
        }[0];
        var vm = CreateViewModel(
            appDataHandlers: new Dictionary<string, Func<object?[], object?>>
            {
                [nameof(ShiJian.Client.Shared.Servicers.Interfaces.IAppData.GetAllAppsAsync)] =
                    _ => Task.FromResult<IReadOnlyCollection<ShiJian.Client.Shared.Models.AppModel>>(apps)
            },
            webSiteDataHandlers: new Dictionary<string, Func<object?[], object?>>
            {
                [nameof(ShiJian.Client.Shared.Servicers.Interfaces.IWebSiteData.GetAllWebSitesAsync)] =
                    _ => Task.FromResult<IReadOnlyCollection<ShiJian.Client.Shared.Models.Web.WebSiteModel>>([])
            });

        vm.OpenCreateMergeGroupCommand.Execute(null);
        Assert.True(vm.MergeEditorVisible);
        Assert.Equal(2, vm.MergeEditorCandidates.Count);

        vm.MergeEditorName = "IDE 套件";
        vm.ToggleMergeCandidateCommand.Execute(vm.MergeEditorCandidates[0]);
        vm.SaveMergeGroupCommand.Execute(null);

        Assert.True(vm.HasMergeEditorError);
        Assert.False(string.IsNullOrEmpty(vm.MergeEditorError));

        vm.ToggleMergeCandidateCommand.Execute(vm.MergeEditorCandidates[1]);

        Assert.Equal(2, vm.MergeEditorSelectedMembers.Count);
        Assert.False(vm.HasMergeEditorError);
        Assert.Equal(string.Empty, vm.MergeEditorError);
    }

    private static ShiJian.Client.ViewModels.SettingPageViewModel CreateViewModel(
        Dictionary<string, Func<object?[], object?>>? dialogHandlers = null,
        Dictionary<string, Func<object?[], object?>>? dataHandlers = null,
        Dictionary<string, Func<object?[], object?>>? webDataHandlers = null,
        Dictionary<string, Func<object?[], object?>>? apiHandlers = null,
        Dictionary<string, Func<object?[], object?>>? appDataHandlers = null,
        Dictionary<string, Func<object?[], object?>>? webSiteDataHandlers = null,
        Dictionary<string, Func<object?[], object?>>? clipboardHandlers = null,
        Dictionary<string, Func<object?[], object?>>? toastHandlers = null,
        Func<Task>? appConfigReloadHandler = null)
    {
        var config = new ConfigModel();
        var appConfig = StubProxy<ShiJian.Client.Shared.Servicers.Interfaces.IAppConfig>.Create(new Dictionary<string, Func<object?[], object?>>
        {
            [nameof(ShiJian.Client.Shared.Servicers.Interfaces.IAppConfig.GetConfig)] = _ => config,
            [nameof(ShiJian.Client.Shared.Servicers.Interfaces.IAppConfig.SaveAsync)] = _ => Task.CompletedTask,
            [nameof(ShiJian.Client.Shared.Servicers.Interfaces.IAppConfig.ReloadFromServerAsync)] = _ =>
                appConfigReloadHandler != null ? appConfigReloadHandler() : Task.CompletedTask
        });
        var toast = StubProxy<ShiJian.Client.Servicers.Interfaces.IToastService>.Create(toastHandlers ?? []);
        var data = StubProxy<ShiJian.Client.Shared.Servicers.Interfaces.IData>.Create(dataHandlers ?? []);
        var webData = StubProxy<ShiJian.Client.Shared.Servicers.Interfaces.IWebData>.Create(webDataHandlers ?? []);
        var appData = StubProxy<ShiJian.Client.Shared.Servicers.Interfaces.IAppData>.Create(appDataHandlers ?? []);
        var webSiteData = StubProxy<ShiJian.Client.Shared.Servicers.Interfaces.IWebSiteData>.Create(webSiteDataHandlers ?? []);
        var dialog = StubProxy<ShiJian.Client.Servicers.Interfaces.IDialogService>.Create(dialogHandlers ?? []);
        var process = StubProxy<ShiJian.Client.Servicers.Interfaces.IProcessService>.Create(new());
        var uiServicer = StubProxy<ShiJian.Client.Servicers.IUIServicer>.Create(new());
        var updater = new UpdateCheckerService(uiServicer, null!);
        var merge = StubProxy<ShiJian.Client.Servicers.Interfaces.IAppMergeService>.Create(new());
        var entityData = StubProxy<ShiJian.Client.Shared.Servicers.Interfaces.IEntityData>.Create(new());
        var nav = StubProxy<ShiJian.Client.Servicers.Interfaces.INavigationService>.Create(new());
        var state = StubProxy<ShiJian.Client.Servicers.Interfaces.IStateService>.Create(new());
        var apiClient = StubProxy<ShiJian.Client.Librarys.Api.IShiJianApiClient>.Create(apiHandlers ?? []);
        var clipboard = StubProxy<ShiJian.Client.Servicers.Interfaces.IClipboardService>.Create(clipboardHandlers ?? []);

        return new ShiJian.Client.ViewModels.SettingPageViewModel(
            appConfig, toast, data, webData, appData, webSiteData,
            dialog, process, updater, merge, entityData, nav, state, apiClient, clipboard);
    }

    [Fact]
    public void SettingPageViewModel_HasSixTabsIncludingAiMcp_AndDefaultsMcpDisabled()
    {
        var vm = CreateViewModel();

        Assert.Equal(6, vm.TabbarData.Count);
        Assert.Equal(6, vm.TabbarIcons.Count);
        Assert.False(vm.McpEnabled);
        Assert.False(vm.HasMcpToken);
        Assert.Contains("/mcp", vm.McpHttpUrl);
        Assert.Contains("--mcp", vm.McpStdioCommand);
    }

    [Fact]
    public void SettingPageViewModel_EnablingMcpAutoGeneratesTokenAndPromptWithPriorityRules()
    {
        var vm = CreateViewModel();

        vm.McpEnabled = true;

        Assert.True(vm.HasMcpToken);
        Assert.StartsWith("sj_mcp_", vm.McpToken);
        Assert.Contains(vm.McpHttpUrl, vm.McpInstallPrompt);
        Assert.Contains(vm.McpToken, vm.McpInstallPrompt);
        Assert.Contains("--mcp", vm.McpInstallPrompt);
        var isEnglish = !CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase);
        if (isEnglish)
        {
            Assert.Contains("Priority", vm.McpInstallPrompt);
            Assert.Contains("READ-ONLY", vm.McpInstallPrompt);
        }
        else
        {
            Assert.Contains("优先", vm.McpInstallPrompt);
            Assert.Contains("只读", vm.McpInstallPrompt);
        }

        var oldToken = vm.McpToken;
        vm.RegenerateMcpTokenCommand.Execute(null);
        Assert.NotEqual(oldToken, vm.McpToken);
        Assert.Contains(vm.McpToken, vm.McpInstallPrompt);

        // 显式断言中英文双语提示词生成逻辑，确保无论 CI 语言环境如何，双语模板的优先原则与安全红线均得到完整覆盖
        var cnPrompt = SettingPageViewModel.BuildMcpInstallPrompt(vm.McpHttpUrl, vm.McpStdioCommand, "http://127.0.0.1:49152", true, vm.McpToken, isEnglish: false);
        Assert.Contains("优先", cnPrompt);
        Assert.Contains("只读", cnPrompt);
        Assert.Contains(vm.McpToken, cnPrompt);

        var enPrompt = SettingPageViewModel.BuildMcpInstallPrompt(vm.McpHttpUrl, vm.McpStdioCommand, "http://127.0.0.1:49152", true, vm.McpToken, isEnglish: true);
        Assert.Contains("Priority", enPrompt);
        Assert.Contains("READ-ONLY", enPrompt);
        Assert.Contains(vm.McpToken, enPrompt);
    }

    [Fact]
    public void SettingPageViewModel_ProvidesBilingualMcpExamplePrompts_AndCopiesPromptToClipboard()
    {
        string? copiedText = null;
        var successToastCount = 0;
        var clipboardHandlers = new Dictionary<string, Func<object?[], object?>>
        {
            [nameof(ShiJian.Client.Servicers.Interfaces.IClipboardService.SetTextAsync)] = args =>
            {
                copiedText = args.Length > 0 ? args[0]?.ToString() : null;
                return Task.CompletedTask;
            }
        };
        var toastHandlers = new Dictionary<string, Func<object?[], object?>>
        {
            [nameof(ShiJian.Client.Servicers.Interfaces.IToastService.Success)] = _ =>
            {
                successToastCount++;
                return null;
            }
        };

        var vm = CreateViewModel(clipboardHandlers: clipboardHandlers, toastHandlers: toastHandlers);

        Assert.False(vm.McpEnabled);
        Assert.Equal(5, vm.McpExamplePrompts.Count);

        var cnPrompts = SettingPageViewModel.BuildMcpExamplePrompts(isEnglish: false);
        var enPrompts = SettingPageViewModel.BuildMcpExamplePrompts(isEnglish: true);

        Assert.Equal(5, cnPrompts.Count);
        Assert.Equal(5, enPrompts.Count);

        foreach (var item in cnPrompts.Concat(enPrompts))
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Key));
            Assert.False(string.IsNullOrWhiteSpace(item.Tag));
            Assert.False(string.IsNullOrWhiteSpace(item.Title));
            Assert.False(string.IsNullOrWhiteSpace(item.Description));
            Assert.False(string.IsNullOrWhiteSpace(item.Prompt));
            Assert.False(string.IsNullOrWhiteSpace(item.CopyAutomationName));
        }

        Assert.Contains(cnPrompts, p => p.Prompt.Contains("分类") && p.Prompt.Contains("manage_category"));
        Assert.Contains(cnPrompts, p => p.Prompt.Contains("合并") && p.Prompt.Contains("manage_merge_group"));
        Assert.Contains(cnPrompts, p => p.Prompt.Contains("趋势报告") && p.Prompt.Contains("get_usage_overview") && p.Prompt.Contains("HTML"));

        Assert.Contains(enPrompts, p => p.Prompt.Contains("manage_category"));
        Assert.Contains(enPrompts, p => p.Prompt.Contains("manage_merge_group"));
        Assert.Contains(enPrompts, p => p.Prompt.Contains("get_usage_overview") && p.Prompt.Contains("HTML"));

        var cnTrend = Assert.Single(cnPrompts, p => p.Key == "usage_trend_report");
        Assert.Equal("趋势报告", cnTrend.Tag);
        Assert.Contains("深层动向", cnTrend.Prompt);
        Assert.Contains("数据事实", cnTrend.Prompt);
        Assert.Contains("待验证假设", cnTrend.Prompt);
        Assert.Contains("证据链", cnTrend.Prompt);
        Assert.Contains("get_usage_overview", cnTrend.Prompt);
        Assert.Contains("HTML", cnTrend.Prompt);

        var enTrend = Assert.Single(enPrompts, p => p.Key == "usage_trend_report");
        Assert.Equal("Trend Report", enTrend.Tag);
        Assert.Contains("deeper shifts", enTrend.Prompt);
        Assert.Contains("Data Facts", enTrend.Prompt);
        Assert.Contains("Hypotheses to Verify", enTrend.Prompt);
        Assert.Contains("evidence chain", enTrend.Prompt);
        Assert.Contains("get_usage_overview", enTrend.Prompt);
        Assert.Contains("HTML", enTrend.Prompt);

        var expectedOtherKeys = new[] { "auto_categorize", "auto_merge_groups", "daily_focus_review", "cleanup_ignore_rules" };
        foreach (var key in expectedOtherKeys)
        {
            Assert.Contains(cnPrompts, p => p.Key == key);
            Assert.Contains(enPrompts, p => p.Key == key);
        }

        var firstPrompt = vm.McpExamplePrompts[0];
        vm.CopyMcpExamplePromptCommand.Execute(firstPrompt.Prompt);

        Assert.Equal(firstPrompt.Prompt, copiedText);
        Assert.Equal(1, successToastCount);
    }

    [Fact]
    public void SettingPageViewModel_Initializes11ThemeCards_AndTracksLockedAccentSelection()
    {
        using var vm = CreateViewModel();

        Assert.Equal(11, vm.ThemeCards.Count);
        Assert.False(vm.IsThemeAccentLocked);

        var obsidianCard = Assert.Single(vm.ThemeCards, c => c.Theme == AppTheme.Obsidian);
        vm.SelectThemeCommand.Execute(obsidianCard);
        Assert.True(obsidianCard.IsSelected);
        Assert.True(vm.IsThemeAccentLocked);
        Assert.Equal((int)AppTheme.Obsidian, Assert.IsType<GeneralModel>(vm.GeneralSettings).Theme);

        var lightCard = Assert.Single(vm.ThemeCards, c => c.Theme == AppTheme.Light);
        vm.SelectThemeCommand.Execute(lightCard);
        Assert.True(lightCard.IsSelected);
        Assert.False(obsidianCard.IsSelected);
        Assert.False(vm.IsThemeAccentLocked);
        Assert.Equal((int)AppTheme.Light, Assert.IsType<GeneralModel>(vm.GeneralSettings).Theme);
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
            if (targetMethod?.ReturnType.IsValueType == true)
                return Activator.CreateInstance(targetMethod.ReturnType);
            return null;
        }
    }
}
