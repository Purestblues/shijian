using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.Controls.Window;
using ShiJian.Client.Foundation;
using ShiJian.Client.Foundation.Rx;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Api;
using ShiJian.Client.Logging;
using ShiJian.Client.Models;
using ShiJian.Client.Platform.Abstractions.Primitives;
using ShiJian.Client.Servicers.Interfaces;
using ShiJian.Client.Servicers.Updater;
using ShiJian.Client.Shared.Event;
using ShiJian.Client.Shared.Helpers;
using ShiJian.Client.Shared.Models.Config;
using ShiJian.Client.Shared.Models.Data;
using ShiJian.Client.Shared.Servicers.Interfaces;

namespace ShiJian.Client.ViewModels;

public class SettingPageViewModel : SettingPageModel
{
    private readonly IDialogService _dialogService;
    private readonly UpdateCheckerService _updateCheckerService;
    private readonly IWebData _webDataService;
    private readonly IAppData _appDataService;
    private readonly IWebSiteData _webSiteDataService;
    private readonly IAppConfig _appConfig;
    private readonly IData _dataService;
    private readonly IProcessService _processService;
    private readonly IAppMergeService _appMergeService;
    private readonly IEntityData _entityData;
    private readonly INavigationService _navigationService;
    private readonly IStateService _stateService;
    private readonly IShiJianApiClient _apiClient;
    private readonly IClipboardService? _clipboardService;

    /// <summary>与 <c>BrowserOptions</c> 一一对应的浏览器标识（第一项是空串 = 自动推荐）</summary>
    private readonly List<string> _browserReferences = [];
    private bool _isLoadingBrowsers;
    private bool _isLoadingWebDav;
    private bool _isLoadingS3;
    private bool _isLoadingMcp;
    private string _activeRemoteSource = "webdav";
    private CancellationTokenSource? _webDavSaveDebounceCts;
    private CancellationTokenSource? _s3SaveDebounceCts;
    private readonly IToastService _toastService;
    private ConfigModel _config;
    private List<MergeCandidateRow> _allMergeCandidates = [];
    private int _editingGroupId;
    private byte[]? _pendingImportBytes;

    public SettingPageViewModel(
        IAppConfig appConfig,
        IToastService toastService,
        IData data,
        IWebData webData,
        IAppData appData,
        IWebSiteData webSiteData,
        IDialogService dialogService,
        IProcessService processService,
        UpdateCheckerService updateCheckerService,
        IAppMergeService appMergeService,
        IEntityData entityData,
        INavigationService navigationService,
        IStateService stateService,
        IShiJianApiClient apiClient,
        IClipboardService? clipboardService = null)
    {
        _appConfig = appConfig;
        _toastService = toastService;
        _dataService = data;
        _webDataService = webData;
        _appDataService = appData;
        _webSiteDataService = webSiteData;
        _dialogService = dialogService;
        _processService = processService;
        _updateCheckerService = updateCheckerService;
        _appMergeService = appMergeService;
        _entityData = entityData;
        _navigationService = navigationService;
        _stateService = stateService;
        _apiClient = apiClient;
        _clipboardService = clipboardService;
        _config = appConfig.GetConfig();

        OpenURL = AsyncRelayCommand.Create<object>(OnOpenURL).DisposeWith(Disposables);
        DelDataCommand = AsyncRelayCommand.CreateFromTask<object>(OnDelDataAsync).DisposeWith(Disposables);
        ExportDataCommand = AsyncRelayCommand.Create<object>(OnOpenExportBackupModal).DisposeWith(Disposables);
        CloseBackupExportModalCommand = AsyncRelayCommand.Create<object>(_ => CloseAndClearBackupExportModal()).DisposeWith(Disposables);
        ConfirmBackupExportCommand = AsyncRelayCommand.CreateFromTask(OnConfirmBackupExportAsync).DisposeWith(Disposables);
        ToggleBackupExportPasswordVisibilityCommand = AsyncRelayCommand.Create<object>(_ => { BackupExportShowPassword = !BackupExportShowPassword; }).DisposeWith(Disposables);
        ExportCsvCommand = AsyncRelayCommand.CreateFromTask<object>(OnExportCsvAsync).DisposeWith(Disposables);
        ImportBackupCommand = AsyncRelayCommand.CreateFromTask<object>(OnImportBackupAsync).DisposeWith(Disposables);
        CloseBackupImportPasswordModalCommand = AsyncRelayCommand.Create<object>(_ => CloseAndClearBackupImportPasswordModal()).DisposeWith(Disposables);
        ConfirmBackupImportPasswordCommand = AsyncRelayCommand.CreateFromTask(OnConfirmBackupImportPasswordAsync).DisposeWith(Disposables);
        ToggleBackupImportPasswordVisibilityCommand = AsyncRelayCommand.Create<object>(_ => { BackupImportShowPassword = !BackupImportShowPassword; }).DisposeWith(Disposables);
        TestWebDavCommand = AsyncRelayCommand.CreateFromTask(OnTestWebDavAsync).DisposeWith(Disposables);
        SyncWebDavCommand = AsyncRelayCommand.CreateFromTask(OnSyncWebDavAsync).DisposeWith(Disposables);
        LoadWebDavBackupsCommand = AsyncRelayCommand.CreateFromTask(OnLoadWebDavBackupsAsync).DisposeWith(Disposables);
        RestoreWebDavMergeCommand = AsyncRelayCommand.CreateFromTask<object>(item => OnRestoreWebDavBackupAsync(item, "merge")).DisposeWith(Disposables);
        RestoreWebDavReplaceCommand = AsyncRelayCommand.CreateFromTask<object>(item => OnRestoreWebDavBackupAsync(item, "replace")).DisposeWith(Disposables);
        CloseWebDavRemoteModalCommand = AsyncRelayCommand.Create<object>(_ => { WebDavRemoteModalVisible = false; }).DisposeWith(Disposables);
        TestS3Command = AsyncRelayCommand.CreateFromTask(OnTestS3Async).DisposeWith(Disposables);
        SyncS3Command = AsyncRelayCommand.CreateFromTask(OnSyncS3Async).DisposeWith(Disposables);
        LoadS3BackupsCommand = AsyncRelayCommand.CreateFromTask(OnLoadS3BackupsAsync).DisposeWith(Disposables);
        CheckUpdate = AsyncRelayCommand.CreateFromTask(OnCheckUpdateAsync).DisposeWith(Disposables);
        DissolveMergeGroupCommand = AsyncRelayCommand.CreateFromTask<object>(OnDissolveMergeGroupAsync).DisposeWith(Disposables);
        ResetMergeGroupsCommand = AsyncRelayCommand.CreateFromTask<object>(OnResetMergeGroupsAsync).DisposeWith(Disposables);
        OpenCreateMergeGroupCommand = AsyncRelayCommand.CreateFromTask(OnOpenCreateMergeGroupAsync).DisposeWith(Disposables);
        OpenEditMergeGroupCommand = AsyncRelayCommand.CreateFromTask<object>(OnOpenEditMergeGroupAsync).DisposeWith(Disposables);
        ToggleMergeCandidateCommand = AsyncRelayCommand.Create<object>(OnToggleMergeCandidate).DisposeWith(Disposables);
        SetMergePrimaryCommand = AsyncRelayCommand.Create<object>(OnSetMergePrimary).DisposeWith(Disposables);
        SaveMergeGroupCommand = AsyncRelayCommand.CreateFromTask(OnSaveMergeGroupAsync).DisposeWith(Disposables);
        CloseMergeEditorCommand = AsyncRelayCommand.Create<object>(_ => { MergeEditorVisible = false; }).DisposeWith(Disposables);
        CopyMcpHttpUrlCommand = AsyncRelayCommand.CreateFromTask(_ => CopyTextAsync(McpHttpUrl)).DisposeWith(Disposables);
        CopyMcpStdioCommand = AsyncRelayCommand.CreateFromTask(_ => CopyTextAsync(McpStdioCommand)).DisposeWith(Disposables);
        CopyMcpTokenCommand = AsyncRelayCommand.CreateFromTask(_ => CopyMcpTokenAsync()).DisposeWith(Disposables);
        ToggleMcpTokenVisibilityCommand = AsyncRelayCommand.Create<object>(_ => { McpTokenRevealed = !McpTokenRevealed; }).DisposeWith(Disposables);
        RegenerateMcpTokenCommand = AsyncRelayCommand.CreateFromTask(OnRegenerateMcpTokenAsync).DisposeWith(Disposables);
        CopyMcpPromptCommand = AsyncRelayCommand.CreateFromTask(_ => CopyMcpPromptAsync()).DisposeWith(Disposables);
        CopyMcpExamplePromptCommand = AsyncRelayCommand.CreateFromTask<object>(OnCopyMcpExamplePromptAsync).DisposeWith(Disposables);
        SaveWebSocketPortCommand = AsyncRelayCommand.CreateFromTask(OnSaveWebSocketPortAsync).DisposeWith(Disposables);
        CopyBrowserExtPathCommand = AsyncRelayCommand.CreateFromTask(_ => OnCopyBrowserExtPathAsync()).DisposeWith(Disposables);
        OpenBrowserExtFolderCommand = AsyncRelayCommand.Create<object>(_ => OnOpenBrowserExtFolder()).DisposeWith(Disposables);
        OpenBrowserExtTabCommand = AsyncRelayCommand.Create<object>(_ => { TabbarSelectedIndex = 2; }).DisposeWith(Disposables);
        SelectThemeCommand = AsyncRelayCommand.Create<object>(OnSelectTheme).DisposeWith(Disposables);

        appConfig.ConfigChanged += OnConfigChanged;

        Initialize();

        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(McpEnabled))
            {
                _ = OnMcpEnabledChangedAsync();
            }
            else if (e.PropertyName is nameof(BackupExportIncludeCloudData)
                     or nameof(BackupExportPassword)
                     or nameof(BackupExportConfirmPassword)
                     or nameof(BackupExportBusy))
            {
                UpdateBackupExportValidation();
            }
            else if (e.PropertyName == nameof(BackupImportPassword) && HasBackupImportPasswordError)
            {
                BackupImportPasswordError = string.Empty;
            }
        };

        // 默认浏览器下拉框换项即保存（没有「保存」按钮，和其他设置项一致）
        WhenPropertyChanged(this, x => x.SelectedBrowser, _ => OnSelectedBrowserChangedAsync());
        ObservablePropertyChangedExtensions.WhenPropertyChanged(this, x => x.MergeEditorSearch)
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(150))
            .ObserveOn(AvaloniaContextScheduler.Instance)
            .Subscribe(_ => FilterMergeCandidates())
            .DisposeWith(Disposables);

        WhenPropertyChanged(this, x => x.WebDavEnabled, _ => OnWebDavImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavMergeOnSync, _ => OnWebDavImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.SelectedWebDavSyncMode, _ => OnWebDavImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavUrl, _ => OnWebDavDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavRemoteFolder, _ => OnWebDavDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavUsername, _ => OnWebDavDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavPassword, _ => OnWebDavDebouncedTextChangedAsync());

        WhenPropertyChanged(this, x => x.S3Enabled, _ => OnS3EnabledChangedAsync());
        WhenPropertyChanged(this, x => x.S3MergeOnSync, _ => OnS3ImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.S3ForcePathStyle, _ => OnS3ImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.SelectedS3SyncMode, _ => OnS3ImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.S3Endpoint, _ => OnS3DebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.S3Region, _ => OnS3DebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.S3Bucket, _ => OnS3DebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.S3Prefix, _ => OnS3DebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.S3AccessKeyId, _ => OnS3DebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.S3SecretAccessKey, _ => OnS3DebouncedTextChangedAsync());
    }

    public ICommand DissolveMergeGroupCommand { get; }
    public ICommand ResetMergeGroupsCommand { get; }
    public ICommand OpenCreateMergeGroupCommand { get; }
    public ICommand OpenEditMergeGroupCommand { get; }
    public ICommand ToggleMergeCandidateCommand { get; }
    public ICommand SetMergePrimaryCommand { get; }
    public ICommand SaveMergeGroupCommand { get; }
    public ICommand CloseMergeEditorCommand { get; }
    public ICommand CopyMcpHttpUrlCommand { get; }
    public ICommand CopyMcpStdioCommand { get; }
    public ICommand CopyMcpTokenCommand { get; }
    public ICommand ToggleMcpTokenVisibilityCommand { get; }
    public ICommand RegenerateMcpTokenCommand { get; }
    public ICommand CopyMcpPromptCommand { get; }
    public ICommand CopyMcpExamplePromptCommand { get; }
    public ICommand SaveWebSocketPortCommand { get; }
    public ICommand CopyBrowserExtPathCommand { get; }
    public ICommand OpenBrowserExtFolderCommand { get; }
    public ICommand OpenBrowserExtTabCommand { get; }
    public ICommand SelectThemeCommand { get; }

    /// <summary>进设置页时恢复分页状态并刷新一次（应用表可能在别的页面里改过）</summary>
    public override async Task OnNavigatedToAsync()
    {
        TryRestoreState(_navigationService, _stateService);
        await LoadBrowsersAsync();
        await LoadMergeGroupsAsync();
        await base.OnNavigatedToAsync();
    }

    public override void OnNavigatedFrom()
    {
        SaveState(_stateService);
        base.OnNavigatedFrom();
    }

    /// <summary>
    /// 默认浏览器：扩展早期版本上报的站点记录没有浏览器标识（`BrowserRef` 为 NULL），
    /// 这些历史记录统一归给这里选的浏览器。第一项「自动推荐」= 不指定，由服务端取出现最多的标识。
    /// </summary>
    private async Task LoadBrowsersAsync()
    {
        _isLoadingBrowsers = true;
        try
        {
            var browsers = await _entityData.GetBrowsersAsync();

            _browserReferences.Clear();
            var options = new List<SelectItemModel>
            {
                new() { Id = 0, Name = ResourceStrings.BrowserAuto }
            };
            _browserReferences.Add(string.Empty);

            foreach (var browser in browsers)
            {
                var label = string.IsNullOrWhiteSpace(browser.AppName)
                    ? browser.Reference
                    : $"{browser.AppName} ({browser.Reference})";
                options.Add(new SelectItemModel { Id = options.Count, Name = label });
                _browserReferences.Add(browser.Reference);
            }

            BrowserOptions = options;

            var current = _config.General.DefaultBrowser ?? string.Empty;
            var index = _browserReferences.FindIndex(reference =>
                string.Equals(reference, current, StringComparison.OrdinalIgnoreCase));
            SelectedBrowser = options[index < 0 ? 0 : index];
        }
        catch (Exception ex)
        {
            Logger.Warn($"加载默认浏览器候选失败：{ex.Message}");
        }
        finally
        {
            _isLoadingBrowsers = false;
        }
    }

    /// <summary>下拉框换项即落配置（没有「保存」按钮，与其他设置项一致）</summary>
    public async Task OnSelectedBrowserChangedAsync()
    {
        if (_isLoadingBrowsers) return;

        var option = SelectedBrowser;
        if (option == null) return;

        var reference = option.Id >= 0 && option.Id < _browserReferences.Count
            ? _browserReferences[option.Id]
            : string.Empty;

        if (string.Equals(_config.General.DefaultBrowser, reference, StringComparison.Ordinal)) return;

        _config.General.DefaultBrowser = reference;
        try
        {
            await _appConfig.SaveAsync();
        }
        catch (Exception ex)
        {
            Logger.Error($"保存默认浏览器失败：{ex.Message}", ex);
        }
    }

    private async Task LoadMergeGroupsAsync()
    {
        try
        {
            var groups = await _appMergeService.GetGroupsAsync(force: true);
            MergeGroups.Clear();
            foreach (var group in groups)
            {
                var kindLabel = group.Kind == "mixed"
                    ? ResourceStrings.MergeKindMixed
                    : group.Kind == "site"
                        ? ResourceStrings.MergeCandidateSite
                        : group.IsAuto
                            ? string.Empty
                            : ResourceStrings.MergeKindManual;

                MergeGroups.Add(new AppMergeGroupRow
                {
                    Key = group.Key,
                    Name = group.Name,
                    Count = group.MemberNames.Count,
                    MembersText = string.Join(" · ", group.MemberNames),
                    IsRenamed = group.Name != group.MemberNames.FirstOrDefault(),
                    Kind = group.Kind,
                    IsAuto = group.IsAuto,
                    KindLabel = kindLabel
                });
            }

            HasMergeGroups = MergeGroups.Count > 0;
        }
        catch (Exception ex)
        {
            Logger.Error($"加载子母程序合并组失败：{ex.Message}", ex);
        }
    }

    private async Task OnOpenCreateMergeGroupAsync()
    {
        await OpenMergeEditorAsync(null);
    }

    private async Task OnOpenEditMergeGroupAsync(object obj)
    {
        if (obj is not AppMergeGroupRow row) return;
        var group = _appMergeService.Groups.FirstOrDefault(g => g.Key == row.Key);
        if (group == null) return;
        await OpenMergeEditorAsync(group);
    }

    private async Task OpenMergeEditorAsync(AppMergeGroup? existing)
    {
        MergeEditorError = string.Empty;
        MergeEditorSearch = string.Empty;
        _editingGroupId = existing != null && int.TryParse(existing.Key, out var gid) ? gid : 0;
        IsMergeEditorCreate = existing == null;
        MergeEditorName = existing?.Name ?? string.Empty;

        try
        {
            var appsTask = _appDataService.GetAllAppsAsync();
            var sitesTask = _webSiteDataService.GetAllWebSitesAsync();
            await Task.WhenAll(appsTask, sitesTask);

            var selectedSet = existing != null
                ? new HashSet<string>(existing.MemberRefs, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var primaryRef = existing?.PrimaryRef ?? string.Empty;

            var candidates = new List<MergeCandidateRow>();
            foreach (var app in appsTask.Result.Where(a => !string.IsNullOrWhiteSpace(a.Name)).OrderByDescending(a => a.TotalTime))
            {
                var r = AppMergePlanner.CanonicalMemberRef(false, app.Name!);
                candidates.Add(new MergeCandidateRow
                {
                    Ref = r,
                    Name = AppMergePlanner.AppDisplayName(app),
                    Subtitle = app.Name!,
                    Icon = app.IconFile,
                    IsSite = false,
                    IsSelected = selectedSet.Contains(r),
                    IsPrimary = string.Equals(r, primaryRef, StringComparison.OrdinalIgnoreCase)
                });
            }

            foreach (var site in sitesTask.Result.Where(s => !string.IsNullOrWhiteSpace(s.Domain)).OrderByDescending(s => s.Duration))
            {
                var r = AppMergePlanner.CanonicalMemberRef(true, site.Domain!);
                candidates.Add(new MergeCandidateRow
                {
                    Ref = r,
                    Name = AppMergePlanner.SiteDisplayName(site),
                    Subtitle = site.Domain!,
                    Icon = site.IconFile,
                    IsSite = true,
                    IsSelected = selectedSet.Contains(r),
                    IsPrimary = string.Equals(r, primaryRef, StringComparison.OrdinalIgnoreCase)
                });
            }

            _allMergeCandidates = candidates;
            SyncMergeSelectionState();
            FilterMergeCandidates();
            MergeEditorVisible = true;
        }
        catch (Exception ex)
        {
            Logger.Error($"打开合并编辑器失败：{ex.Message}", ex);
            _toastService.Error(ResourceStrings.OperationFailedRetry);
        }
    }

    private void OnToggleMergeCandidate(object obj)
    {
        if (obj is not MergeCandidateRow row) return;
        row.IsSelected = !row.IsSelected;
        if (!row.IsSelected)
        {
            row.IsPrimary = false;
        }
        SyncMergeSelectionState();
    }

    private void OnSetMergePrimary(object obj)
    {
        if (obj is not MergeCandidateRow target) return;
        target.IsSelected = true;
        foreach (var item in _allMergeCandidates)
        {
            item.IsPrimary = ReferenceEquals(item, target);
        }
        SyncMergeSelectionState();
    }

    private void SyncMergeSelectionState()
    {
        var selected = _allMergeCandidates.Where(c => c.IsSelected).ToList();
        if (selected.Count > 0 && !selected.Any(c => c.IsPrimary))
        {
            selected[0].IsPrimary = true;
        }

        if (selected.Count >= 2 && !string.IsNullOrEmpty(MergeEditorError))
        {
            MergeEditorError = string.Empty;
        }

        MergeEditorSelectedMembers.Clear();
        foreach (var item in selected)
        {
            MergeEditorSelectedMembers.Add(item);
        }
    }

    private void FilterMergeCandidates()
    {
        var keyword = (MergeEditorSearch ?? string.Empty).Trim();
        var filtered = string.IsNullOrEmpty(keyword)
            ? _allMergeCandidates
            : _allMergeCandidates.Where(c =>
                c.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || c.Subtitle.Contains(keyword, StringComparison.OrdinalIgnoreCase));

        MergeEditorCandidates = new ObservableCollection<MergeCandidateRow>(filtered);
    }

    private async Task OnSaveMergeGroupAsync()
    {
        MergeEditorError = string.Empty;
        var selected = _allMergeCandidates.Where(c => c.IsSelected).ToList();
        if (selected.Count < 2)
        {
            var err = ResourceStrings.MergeGroupNeedTwo;
            MergeEditorError = string.IsNullOrWhiteSpace(err) ? "请至少选择 2 个成员" : err;
            return;
        }

        var primary = selected.FirstOrDefault(c => c.IsPrimary) ?? selected[0];
        var refs = selected.Select(c => c.Ref).ToList();

        try
        {
            if (_editingGroupId > 0)
            {
                await _appMergeService.UpdateGroupAsync(_editingGroupId, MergeEditorName, primary.Ref, refs);
            }
            else
            {
                await _appMergeService.CreateGroupAsync(MergeEditorName, primary.Ref, refs);
            }

            MergeEditorVisible = false;
            _toastService.Success(ResourceStrings.MergeGroupSaved);
            await LoadMergeGroupsAsync();
        }
        catch (Exception ex)
        {
            Logger.Warn($"保存合并组失败：{ex.Message}");
            MergeEditorError = ex.Message;
        }
    }

    private async Task OnDissolveMergeGroupAsync(object obj)
    {
        if (obj is not AppMergeGroupRow row) return;

        try
        {
            await _appMergeService.DissolveAsync(row.Key);
            _toastService.Success(ResourceStrings.MergeGroupDissolved);
            await LoadMergeGroupsAsync();
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Error(ResourceStrings.OperationFailedRetry);
        }
    }

    private async Task OnResetMergeGroupsAsync(object obj)
    {
        try
        {
            await _appMergeService.ResetAsync();
            _toastService.Success(ResourceStrings.MergeGroupRestored);
            await LoadMergeGroupsAsync();
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Error(ResourceStrings.OperationFailedRetry);
        }
    }

    public object GeneralSettings
    {
        get => _config.General;
        set
        {
            if (value is GeneralModel general && _config.General != general)
            {
                _config.General = general;
                _ = _appConfig.SaveAsync();
                OnPropertyChanged();
            }
        }
    }

    public object BehaviorSettings
    {
        get => _config.Behavior;
        set
        {
            if (value is BehaviorModel behavior && _config.Behavior != behavior)
            {
                _config.Behavior = behavior;
                _ = _appConfig.SaveAsync();
                OnPropertyChanged();
            }
        }
    }

    public string RefreshShortcut
    {
        get => _config.Shortcut?.Refresh ?? string.Empty;
        set
        {
            _config.Shortcut ??= new ShortcutModel();
            if (_config.Shortcut.Refresh == value) return;
            _config.Shortcut.Refresh = value ?? string.Empty;
            _ = _appConfig.SaveAsync();
            OnPropertyChanged();
        }
    }

    public string SearchShortcut
    {
        get => _config.Shortcut?.Search ?? string.Empty;
        set
        {
            _config.Shortcut ??= new ShortcutModel();
            if (_config.Shortcut.Search == value) return;
            _config.Shortcut.Search = value ?? string.Empty;
            _ = _appConfig.SaveAsync();
            OnPropertyChanged();
        }
    }

    // 鼠标后退键始终可用，与此配置无关
    public string NavigateBackShortcut
    {
        get => _config.Shortcut?.NavigateBack ?? string.Empty;
        set
        {
            _config.Shortcut ??= new ShortcutModel();
            if (_config.Shortcut.NavigateBack == value) return;
            _config.Shortcut.NavigateBack = value ?? string.Empty;
            _ = _appConfig.SaveAsync();
            OnPropertyChanged();
        }
    }

    public ICommand OpenURL { get; }
    public ICommand CheckUpdate { get; }
    public ICommand DelDataCommand { get; }
    public ICommand ExportDataCommand { get; }
    public ICommand CloseBackupExportModalCommand { get; }
    public ICommand ConfirmBackupExportCommand { get; }
    public ICommand ToggleBackupExportPasswordVisibilityCommand { get; }
    public ICommand ExportCsvCommand { get; }
    public ICommand ImportBackupCommand { get; }
    public ICommand CloseBackupImportPasswordModalCommand { get; }
    public ICommand ConfirmBackupImportPasswordCommand { get; }
    public ICommand ToggleBackupImportPasswordVisibilityCommand { get; }
    public ICommand TestWebDavCommand { get; }
    public ICommand SyncWebDavCommand { get; }
    public ICommand LoadWebDavBackupsCommand { get; }
    public ICommand RestoreWebDavMergeCommand { get; }
    public ICommand RestoreWebDavReplaceCommand { get; }
    public ICommand CloseWebDavRemoteModalCommand { get; }
    public ICommand TestS3Command { get; }
    public ICommand SyncS3Command { get; }
    public ICommand LoadS3BackupsCommand { get; }

    private void OnConfigChanged(object? sender, ConfigChangedEventArgs e)
    {
        if (e.HasChange("General.Language"))
        {
            if (TabbarData.Count > 0) TabbarData[0] = ResourceStrings.SettingTabGeneral;
            if (TabbarData.Count > 1) TabbarData[1] = ResourceStrings.SettingTabAppearance;
            if (TabbarData.Count > 2) TabbarData[2] = ResourceStrings.SettingTabTracking;
            if (TabbarData.Count > 3) TabbarData[3] = ResourceStrings.SettingTabData;
            if (TabbarData.Count > 4) TabbarData[4] = ResourceStrings.SettingTabAbout;
            if (TabbarData.Count > 5) TabbarData[5] = ResourceStrings.SettingTabAiMcp;
            OnPropertyChanged(nameof(TabbarData));
            RefreshWebDavSyncModeOptions();
            RefreshS3SyncModeOptions();
            RefreshMcpDerivedViews();
            RefreshThemeCardLabels();
            RemoteModalTitle = string.Equals(_activeRemoteSource, "s3", StringComparison.OrdinalIgnoreCase)
                ? ResourceStrings.S3RemoteModalTitle
                : ResourceStrings.WebDavRemoteModalTitle;
        }

        if (e.HasChange("General.Theme"))
        {
            _config.General.Theme = e.NewConfig.General.Theme;
            SyncThemeCardsSelection();
        }

        // 别处编辑了 Shortcut 也同步刷新本地输入框
        if (e.HasAnyChange("Shortcut.Refresh", "Shortcut.Search", "Shortcut.NavigateBack"))
        {
            OnPropertyChanged(nameof(RefreshShortcut));
            OnPropertyChanged(nameof(SearchShortcut));
            OnPropertyChanged(nameof(NavigateBackShortcut));
        }

        if (e.HasAnyChange("WebDav.Enabled", "WebDav.Url", "WebDav.SyncMode", "WebDav.LastSyncAtUtc"))
        {
            LoadWebDavFromConfig();
        }

        if (e.HasAnyChange("S3.Enabled", "S3.Endpoint", "S3.Bucket", "S3.SyncMode", "S3.LastSyncAtUtc"))
        {
            LoadS3FromConfig();
        }

        if (e.HasAnyChange("General.WebSocketPort"))
        {
            WebSocketPortText = (_config.General.WebSocketPort is >= 1024 and <= 65535
                ? _config.General.WebSocketPort
                : 8908).ToString(CultureInfo.InvariantCulture);
        }

        if (e.HasAnyChange("Mcp.Enabled", "Mcp.Token"))
        {
            LoadMcpFromConfig();
        }
    }

    private void Initialize()
    {
        Data = _config.General;
        TabbarData =
        [
            ResourceStrings.SettingTabGeneral,
            ResourceStrings.SettingTabAppearance,
            ResourceStrings.SettingTabTracking,
            ResourceStrings.SettingTabData,
            ResourceStrings.SettingTabAbout,
            ResourceStrings.SettingTabAiMcp
        ];
        TabbarIcons =
        [
            IconTypes.Settings,
            IconTypes.SetlockScreen,
            IconTypes.BulletedList,
            IconTypes.Folder,
            IconTypes.Info,
            IconTypes.OEM
        ];
        Version = AppVersionHelper.GetDisplayVersion();
        DelDataStartMonthDate = DateTime.Now;
        DelDataEndMonthDate = DateTime.Now;
        ExportDataStartMonthDate = DateTime.Now;
        ExportDataEndMonthDate = DateTime.Now;
        RemoteModalTitle = ResourceStrings.WebDavRemoteModalTitle;
        RefreshWebDavSyncModeOptions();
        LoadWebDavFromConfig();
        RefreshS3SyncModeOptions();
        LoadS3FromConfig();
        LoadMcpFromConfig();
        InitializeThemeCards();
        RefreshBrowserExtensionInfo();
        WebSocketPortText = (_config.General.WebSocketPort is >= 1024 and <= 65535
            ? _config.General.WebSocketPort
            : 8908).ToString(CultureInfo.InvariantCulture);
    }

    private void InitializeThemeCards()
    {
        static Avalonia.Media.IBrush Brush(string hex) =>
            new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(hex));

        ThemeCardOption Make(
            AppTheme theme,
            string sidebar,
            string canvas,
            string card,
            string border,
            string accent,
            string text,
            string subText,
            bool isSplit = false) => new()
        {
            Theme = theme,
            IsSystemSplit = isSplit,
            PreviewSidebarBrush = Brush(sidebar),
            PreviewCanvasBrush = Brush(canvas),
            PreviewCardBrush = Brush(card),
            PreviewBorderBrush = Brush(border),
            PreviewAccentBrush = Brush(accent),
            PreviewTextBrush = Brush(text),
            PreviewSubTextBrush = Brush(subText)
        };

        ThemeCards =
        [
            Make(AppTheme.System, "#E6EBF2", "#EEF1F6", "#FFFFFF", "#DCE2EC", "#4C76E0", "#242B38", "#7B869B", isSplit: true),
            Make(AppTheme.Light, "#E6EBF2", "#EEF1F6", "#FFFFFF", "#DCE2EC", "#4C76E0", "#242B38", "#7B869B"),
            Make(AppTheme.Dark, "#111319", "#161920", "#1E222B", "#2A303E", "#7BA3F5", "#EDF0F5", "#727E94"),
            Make(AppTheme.Azure, "#DFECF5", "#EAF2F8", "#FFFFFF", "#CCE0EE", "#337BC2", "#1E3040", "#7992A6"),
            Make(AppTheme.Paper, "#ECE5D8", "#F4EFE6", "#FCF9F4", "#E2D8C8", "#B66A3C", "#2E261E", "#8E8072"),
            Make(AppTheme.Sage, "#E2EBE5", "#ECF2EE", "#FAFDFB", "#D2E0D7", "#3B8568", "#1F2F28", "#788E84"),
            Make(AppTheme.Rose, "#EFE4E9", "#F6EFF2", "#FFFBFD", "#E5D4DC", "#C25A78", "#34232B", "#937A87"),
            Make(AppTheme.Lavender, "#E7E3F3", "#F1EFF8", "#FCFBFD", "#DAD5EB", "#6E63C8", "#262338", "#817C9B"),
            Make(AppTheme.Obsidian, "#090A0D", "#0D0E12", "#16181F", "#232631", "#6E8EF7", "#F2F4F8", "#6B7385"),
            Make(AppTheme.Espresso, "#13100D", "#191512", "#241E1A", "#352C26", "#D99B52", "#F2EAE2", "#85766A"),
            Make(AppTheme.Forest, "#0D1311", "#121A17", "#1B2622", "#283832", "#5FB892", "#E8F1EC", "#6C857A")
        ];

        RefreshThemeCardLabels();
        SyncThemeCardsSelection();
    }

    private void RefreshThemeCardLabels()
    {
        foreach (var card in ThemeCards)
        {
            card.DisplayName = card.Theme switch
            {
                AppTheme.System => ResourceStrings.ThemeNameSystem,
                AppTheme.Light => ResourceStrings.ThemeNameLight,
                AppTheme.Dark => ResourceStrings.ThemeNameDark,
                AppTheme.Azure => ResourceStrings.ThemeNameAzure,
                AppTheme.Paper => ResourceStrings.ThemeNamePaper,
                AppTheme.Sage => ResourceStrings.ThemeNameSage,
                AppTheme.Rose => ResourceStrings.ThemeNameRose,
                AppTheme.Lavender => ResourceStrings.ThemeNameLavender,
                AppTheme.Obsidian => ResourceStrings.ThemeNameObsidian,
                AppTheme.Espresso => ResourceStrings.ThemeNameEspresso,
                AppTheme.Forest => ResourceStrings.ThemeNameForest,
                _ => card.Theme.ToString()
            };

            card.PolarityLabel = card.Theme switch
            {
                AppTheme.System => ResourceStrings.ThemePolarityAuto,
                AppTheme.Dark or AppTheme.Obsidian or AppTheme.Espresso or AppTheme.Forest => ResourceStrings.ThemePolarityDark,
                _ => ResourceStrings.ThemePolarityLight
            };
        }
    }

    private void SyncThemeCardsSelection()
    {
        var current = Enum.IsDefined(typeof(AppTheme), _config.General.Theme)
            ? (AppTheme)_config.General.Theme
            : AppTheme.System;

        foreach (var card in ThemeCards)
            card.IsSelected = card.Theme == current;

        IsThemeAccentLocked = ShiJian.Client.Servicers.ThemeServicer.IsAccentLocked(current);
    }

    private void OnSelectTheme(object? obj)
    {
        if (obj is not ThemeCardOption option) return;
        _config.General.Theme = (int)option.Theme;
        SyncThemeCardsSelection();
        _ = _appConfig.SaveAsync();
    }

    private void RefreshBrowserExtensionInfo()
    {
        BrowserExtensionPath = BrowserExtensionLocator.ResolveChromeExtensionDirectory();
        BrowserExtensionExists = BrowserExtensionLocator.HasChromeExtensionDirectory();
        FirefoxExtensionSigned = BrowserExtensionLocator.HasSignedFirefoxExtension();
    }

    private async Task OnSaveWebSocketPortAsync()
    {
        if (!int.TryParse(WebSocketPortText?.Trim(), out var port) || port < 1024 || port > 65535)
        {
            WebSocketPortError = ResourceStrings.WebSocketPortInvalid;
            return;
        }
        WebSocketPortError = string.Empty;
        _config.General.WebSocketPort = port;
        try
        {
            await _appConfig.SaveAsync();
            _toastService.Success(string.Format(ResourceStrings.WebSocketPortSaved, port));
        }
        catch (Exception ex)
        {
            Logger.Error($"保存 WebSocket 端口失败：{ex.Message}", ex);
            _toastService.Error(ResourceStrings.OperationFailedRetry);
        }
    }

    private async Task OnCopyBrowserExtPathAsync()
    {
        if (string.IsNullOrWhiteSpace(BrowserExtensionPath) || _clipboardService == null) return;
        await _clipboardService.SetTextAsync(BrowserExtensionPath);
        _toastService.Success(ResourceStrings.BrowserExtCopiedToast);
    }

    private void OnOpenBrowserExtFolder()
    {
        if (string.IsNullOrWhiteSpace(BrowserExtensionPath)) return;
        if (Directory.Exists(BrowserExtensionPath))
        {
            _processService.OpenUrl(BrowserExtensionPath);
        }
        else
        {
            _processService.OpenUrl("https://github.com/Purestblues/shijian/tree/main/shijian-browser-extension");
        }
    }

    private static readonly string[] WebDavSyncModes = ["manual", "startup", "hourly", "daily"];

    private void RefreshWebDavSyncModeOptions()
    {
        var currentKey = ResolveWebDavSyncModeKey();
        _isLoadingWebDav = true;
        try
        {
            var options = new List<SelectItemModel>
            {
                new() { Id = 0, Name = ResourceStrings.WebDavSyncModeManual },
                new() { Id = 1, Name = ResourceStrings.WebDavSyncModeStartup },
                new() { Id = 2, Name = ResourceStrings.WebDavSyncModeHourly },
                new() { Id = 3, Name = ResourceStrings.WebDavSyncModeDaily }
            };
            WebDavSyncModeOptions = options;
            var idx = Array.FindIndex(WebDavSyncModes, m => string.Equals(m, currentKey, StringComparison.OrdinalIgnoreCase));
            SelectedWebDavSyncMode = options[idx < 0 ? 0 : idx];
            UpdateWebDavStatusText();
        }
        finally
        {
            _isLoadingWebDav = false;
        }
    }

    private string ResolveWebDavSyncModeKey()
    {
        if (SelectedWebDavSyncMode != null && SelectedWebDavSyncMode.Id >= 0 && SelectedWebDavSyncMode.Id < WebDavSyncModes.Length)
            return WebDavSyncModes[SelectedWebDavSyncMode.Id];
        return _config.WebDav?.SyncMode ?? "manual";
    }

    private void LoadWebDavFromConfig()
    {
        _isLoadingWebDav = true;
        try
        {
            _config.WebDav ??= new WebDavModel();
            var dav = _config.WebDav;
            WebDavEnabled = dav.Enabled;
            WebDavUrl = dav.Url ?? string.Empty;
            WebDavRemoteFolder = string.IsNullOrWhiteSpace(dav.RemoteFolder) ? "ShiJian" : dav.RemoteFolder;
            WebDavUsername = dav.Username ?? string.Empty;
            WebDavPassword = dav.Password ?? string.Empty;
            WebDavMergeOnSync = dav.MergeOnSync;
            var idx = Array.FindIndex(WebDavSyncModes, m => string.Equals(m, dav.SyncMode ?? "manual", StringComparison.OrdinalIgnoreCase));
            if (WebDavSyncModeOptions.Count > 0)
                SelectedWebDavSyncMode = WebDavSyncModeOptions[idx < 0 ? 0 : idx];
            UpdateWebDavStatusText();
        }
        finally
        {
            _isLoadingWebDav = false;
        }
    }

    private void ApplyWebDavFieldsToConfig()
    {
        _config.WebDav ??= new WebDavModel();
        _config.WebDav.Enabled = WebDavEnabled;
        _config.WebDav.Url = WebDavUrl?.Trim() ?? string.Empty;
        _config.WebDav.RemoteFolder = string.IsNullOrWhiteSpace(WebDavRemoteFolder) ? "ShiJian" : WebDavRemoteFolder.Trim();
        _config.WebDav.Username = WebDavUsername?.Trim() ?? string.Empty;
        _config.WebDav.Password = WebDavPassword ?? string.Empty;
        _config.WebDav.SyncMode = ResolveWebDavSyncModeKey();
        _config.WebDav.MergeOnSync = WebDavMergeOnSync;
    }

    private async Task OnWebDavImmediateSettingChangedAsync()
    {
        if (_isLoadingWebDav) return;
        ApplyWebDavFieldsToConfig();
        await _appConfig.SaveAsync();
    }

    private async Task OnWebDavDebouncedTextChangedAsync()
    {
        if (_isLoadingWebDav) return;
        ApplyWebDavFieldsToConfig();

        _webDavSaveDebounceCts?.Cancel();
        _webDavSaveDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _webDavSaveDebounceCts = cts;
        try
        {
            await Task.Delay(450, cts.Token);
            ApplyWebDavFieldsToConfig();
            await _appConfig.SaveAsync();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task FlushWebDavConfigAsync()
    {
        _webDavSaveDebounceCts?.Cancel();
        _webDavSaveDebounceCts?.Dispose();
        _webDavSaveDebounceCts = null;
        ApplyWebDavFieldsToConfig();
        await _appConfig.SaveAsync();
    }

    private void UpdateWebDavStatusText()
    {
        var dav = _config.WebDav;
        if (dav == null || string.IsNullOrWhiteSpace(dav.LastSyncAtUtc))
        {
            WebDavStatusText = ResourceStrings.WebDavNeverSynced;
            return;
        }

        var displayTime = DateTimeOffset.TryParse(dav.LastSyncAtUtc, out var dto)
            ? dto.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture)
            : dav.LastSyncAtUtc;
        var status = string.IsNullOrWhiteSpace(dav.LastSyncStatus) ? "OK" : dav.LastSyncStatus;
        WebDavStatusText = string.Format(ResourceStrings.WebDavLastSyncFormat, displayTime, status);
    }

    private void RefreshS3SyncModeOptions()
    {
        var currentKey = ResolveS3SyncModeKey();
        _isLoadingS3 = true;
        try
        {
            var options = new List<SelectItemModel>
            {
                new() { Id = 0, Name = ResourceStrings.WebDavSyncModeManual },
                new() { Id = 1, Name = ResourceStrings.WebDavSyncModeStartup },
                new() { Id = 2, Name = ResourceStrings.WebDavSyncModeHourly },
                new() { Id = 3, Name = ResourceStrings.WebDavSyncModeDaily }
            };
            S3SyncModeOptions = options;
            var idx = Array.FindIndex(WebDavSyncModes, m => string.Equals(m, currentKey, StringComparison.OrdinalIgnoreCase));
            SelectedS3SyncMode = options[idx < 0 ? 0 : idx];
            UpdateS3StatusText();
        }
        finally
        {
            _isLoadingS3 = false;
        }
    }

    private string ResolveS3SyncModeKey()
    {
        if (SelectedS3SyncMode != null && SelectedS3SyncMode.Id >= 0 && SelectedS3SyncMode.Id < WebDavSyncModes.Length)
            return WebDavSyncModes[SelectedS3SyncMode.Id];
        return _config.S3?.SyncMode ?? "manual";
    }

    private void LoadS3FromConfig()
    {
        _isLoadingS3 = true;
        try
        {
            _config.S3 ??= new S3Model();
            var s3 = _config.S3;
            S3Enabled = s3.Enabled;
            S3Endpoint = s3.Endpoint ?? string.Empty;
            S3Region = string.IsNullOrWhiteSpace(s3.Region) ? "auto" : s3.Region;
            S3Bucket = s3.Bucket ?? string.Empty;
            S3Prefix = string.IsNullOrWhiteSpace(s3.Prefix) ? "ShiJian" : s3.Prefix;
            S3AccessKeyId = s3.AccessKeyId ?? string.Empty;
            S3SecretAccessKey = s3.SecretAccessKey ?? string.Empty;
            S3ForcePathStyle = s3.ForcePathStyle;
            S3MergeOnSync = s3.MergeOnSync;
            var idx = Array.FindIndex(WebDavSyncModes, m => string.Equals(m, s3.SyncMode ?? "manual", StringComparison.OrdinalIgnoreCase));
            if (S3SyncModeOptions.Count > 0)
                SelectedS3SyncMode = S3SyncModeOptions[idx < 0 ? 0 : idx];
            UpdateS3StatusText();
        }
        finally
        {
            _isLoadingS3 = false;
        }
    }

    private void ApplyS3FieldsToConfig()
    {
        _config.S3 ??= new S3Model();
        _config.S3.Enabled = S3Enabled;
        _config.S3.Endpoint = S3Endpoint?.Trim() ?? string.Empty;
        _config.S3.Region = string.IsNullOrWhiteSpace(S3Region) ? "auto" : S3Region.Trim();
        _config.S3.Bucket = S3Bucket?.Trim() ?? string.Empty;
        _config.S3.Prefix = string.IsNullOrWhiteSpace(S3Prefix) ? "ShiJian" : S3Prefix.Trim();
        _config.S3.AccessKeyId = S3AccessKeyId?.Trim() ?? string.Empty;
        _config.S3.SecretAccessKey = S3SecretAccessKey ?? string.Empty;
        _config.S3.ForcePathStyle = S3ForcePathStyle;
        _config.S3.SyncMode = ResolveS3SyncModeKey();
        _config.S3.MergeOnSync = S3MergeOnSync;
    }

    private bool HasRequiredS3Fields() =>
        !string.IsNullOrWhiteSpace(S3Endpoint) &&
        !string.IsNullOrWhiteSpace(S3Bucket) &&
        !string.IsNullOrWhiteSpace(S3AccessKeyId) &&
        !string.IsNullOrEmpty(S3SecretAccessKey);

    private async Task OnS3EnabledChangedAsync()
    {
        if (_isLoadingS3) return;
        if (S3Enabled && !HasRequiredS3Fields())
        {
            _toastService.Toast(ResourceStrings.S3RequiredFields, ToastType.Error, IconTypes.IncidentTriangle);
            _isLoadingS3 = true;
            try
            {
                S3Enabled = false;
            }
            finally
            {
                _isLoadingS3 = false;
            }
            return;
        }

        ApplyS3FieldsToConfig();
        try
        {
            await _appConfig.SaveAsync();
        }
        catch (Exception ex)
        {
            Logger.Warn($"保存 S3 开关配置失败：{ex.Message}");
            _toastService.Toast(ex.Message, ToastType.Error, IconTypes.IncidentTriangle);
            _isLoadingS3 = true;
            try
            {
                S3Enabled = false;
                _config.S3.Enabled = false;
            }
            finally
            {
                _isLoadingS3 = false;
            }
        }
    }

    private async Task OnS3ImmediateSettingChangedAsync()
    {
        if (_isLoadingS3) return;
        ApplyS3FieldsToConfig();
        try
        {
            await _appConfig.SaveAsync();
        }
        catch (Exception ex)
        {
            Logger.Warn($"保存 S3 配置失败：{ex.Message}");
            _toastService.Toast(ex.Message, ToastType.Error, IconTypes.IncidentTriangle);
        }
    }

    private async Task OnS3DebouncedTextChangedAsync()
    {
        if (_isLoadingS3) return;
        ApplyS3FieldsToConfig();

        _s3SaveDebounceCts?.Cancel();
        _s3SaveDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _s3SaveDebounceCts = cts;
        try
        {
            await Task.Delay(450, cts.Token);
            ApplyS3FieldsToConfig();
            await _appConfig.SaveAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn($"自动保存 S3 配置失败：{ex.Message}");
        }
    }

    private async Task FlushS3ConfigAsync()
    {
        _s3SaveDebounceCts?.Cancel();
        _s3SaveDebounceCts?.Dispose();
        _s3SaveDebounceCts = null;
        ApplyS3FieldsToConfig();
        await _appConfig.SaveAsync();
    }

    private void UpdateS3StatusText()
    {
        var s3 = _config.S3;
        if (s3 == null || string.IsNullOrWhiteSpace(s3.LastSyncAtUtc))
        {
            S3StatusText = ResourceStrings.WebDavNeverSynced;
            return;
        }

        var displayTime = DateTimeOffset.TryParse(s3.LastSyncAtUtc, out var dto)
            ? dto.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture)
            : s3.LastSyncAtUtc;
        var status = string.IsNullOrWhiteSpace(s3.LastSyncStatus) ? "OK" : s3.LastSyncStatus;
        S3StatusText = string.Format(ResourceStrings.WebDavLastSyncFormat, displayTime, status);
    }

    private async Task OnDelDataAsync(object obj)
    {
        if (DelDataStartMonthDate > DelDataEndMonthDate)
        {
            _toastService.Toast(ResourceStrings.TimeRangeSelectionError, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }

        var isConfirm = await _dialogService.ShowConfirmDialogAsync(
            ResourceStrings.DeleteConfirmation,
            ResourceStrings.WantPerformAction);
        if (isConfirm)
        {
            await _dataService.ClearRangeAsync(DelDataStartMonthDate, DelDataEndMonthDate);
            await _webDataService.ClearAsync(DelDataStartMonthDate, DelDataEndMonthDate);
            _toastService.Success(ResourceStrings.OperationCompleted);
        }
    }

    private const int MinBackupPasswordLength = 8;

    /// <summary>打开导出全量备份选项弹窗（默认不勾选云备份/敏感凭据）</summary>
    private void OnOpenExportBackupModal(object? _)
    {
        BackupExportIncludeCloudData = false;
        BackupExportPassword = string.Empty;
        BackupExportConfirmPassword = string.Empty;
        BackupExportShowPassword = false;
        BackupExportBusy = false;
        BackupExportError = string.Empty;
        BackupExportPasswordStrengthText = string.Empty;
        UpdateBackupExportValidation();
        BackupExportModalVisible = true;
    }

    private void CloseAndClearBackupExportModal()
    {
        BackupExportModalVisible = false;
        BackupExportPassword = string.Empty;
        BackupExportConfirmPassword = string.Empty;
        BackupExportShowPassword = false;
        BackupExportError = string.Empty;
        BackupExportPasswordStrengthText = string.Empty;
        BackupExportBusy = false;
        UpdateBackupExportValidation();
    }

    private void CloseAndClearBackupImportPasswordModal()
    {
        BackupImportPasswordModalVisible = false;
        BackupImportPassword = string.Empty;
        BackupImportShowPassword = false;
        BackupImportPasswordError = string.Empty;
        BackupImportPasswordBusy = false;
        BackupImportFileName = string.Empty;
        _pendingImportBytes = null;
    }

    private void UpdateBackupExportValidation()
    {
        if (!BackupExportIncludeCloudData)
        {
            BackupExportPasswordStrengthText = string.Empty;
            BackupExportError = string.Empty;
            CanConfirmBackupExport = !BackupExportBusy;
            return;
        }

        var pwd = BackupExportPassword ?? string.Empty;
        var confirm = BackupExportConfirmPassword ?? string.Empty;

        BackupExportPasswordStrengthText = ComputePasswordStrengthText(pwd);

        if (pwd.Length < MinBackupPasswordLength)
        {
            BackupExportError = ResourceStrings.BackupExportPasswordTooShort;
            CanConfirmBackupExport = false;
            return;
        }

        if (!string.Equals(pwd, confirm, StringComparison.Ordinal))
        {
            BackupExportError = ResourceStrings.BackupExportPasswordMismatch;
            CanConfirmBackupExport = false;
            return;
        }

        BackupExportError = string.Empty;
        CanConfirmBackupExport = !BackupExportBusy;
    }

    private static string ComputePasswordStrengthText(string password)
    {
        if (string.IsNullOrEmpty(password)) return string.Empty;
        var score = 0;
        if (password.Length >= 8) score++;
        if (password.Length >= 12) score++;
        if (password.Any(char.IsUpper) && password.Any(char.IsLower)) score++;
        if (password.Any(char.IsDigit)) score++;
        if (password.Any(ch => !char.IsLetterOrDigit(ch))) score++;

        if (score >= 4) return ResourceStrings.BackupExportPasswordStrengthStrong;
        if (score >= 2) return ResourceStrings.BackupExportPasswordStrengthMedium;
        return ResourceStrings.BackupExportPasswordStrengthWeak;
    }

    /// <summary>主导出动作：生成 `.shijian-backup` 全量数据包（云备份与 MCP 凭据可选且勾选后强制加密）</summary>
    private async Task OnConfirmBackupExportAsync()
    {
        UpdateBackupExportValidation();
        if (!CanConfirmBackupExport) return;

        var includeCloud = BackupExportIncludeCloudData;
        var exportPassword = includeCloud ? BackupExportPassword : null;

        BackupExportBusy = true;
        try
        {
            var suggestedName = $"shijian-backup-{DateTime.Now:yyyyMMdd-HHmm}.shijian-backup";
            var filePath = await _dialogService.ShowSaveFilePickerAsync(
                suggestedName,
                ".shijian-backup",
                ResourceStrings.BackupFileFilter,
                ["*.shijian-backup"],
                ResourceStrings.ExportData);
            if (string.IsNullOrEmpty(filePath)) return;

            var (data, _) = await _apiClient.ExportBackupAsync(
                includeIcons: true,
                appVersion: AppVersionHelper.GetDisplayVersion(),
                includeCloudBackupData: includeCloud,
                password: exportPassword);
            await File.WriteAllBytesAsync(filePath, data);
            CloseAndClearBackupExportModal();
            _toastService.Success(string.Format(ResourceStrings.BackupExportSuccess, Path.GetFileName(filePath)));
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.BackupExportFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            BackupExportBusy = false;
            exportPassword = null;
        }
    }

    /// <summary>可选表格导出：按选定月份范围导出应用与网页明细为 CSV</summary>
    private async Task OnExportCsvAsync(object obj)
    {
        try
        {
            if (ExportDataStartMonthDate > ExportDataEndMonthDate)
            {
                _toastService.Toast(ResourceStrings.TimeRangeSelectionError, ToastType.Error, IconTypes.IncidentTriangle);
                return;
            }

            var folder = await _dialogService.ShowFolderPickerAsync();
            if (string.IsNullOrEmpty(folder)) return;

            var exportStart = new DateTime(ExportDataStartMonthDate.Year, ExportDataStartMonthDate.Month, 1);
            var exportEnd = new DateTime(ExportDataEndMonthDate.Year, ExportDataEndMonthDate.Month, DateTime.DaysInMonth(ExportDataEndMonthDate.Year, ExportDataEndMonthDate.Month));
            await _dataService.ExportToExcelAsync(folder, exportStart, exportEnd);
            await _webDataService.ExportAsync(folder, exportStart, exportEnd);
            _toastService.Success(ResourceStrings.DataExportCompleted);
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(ResourceStrings.DataExportFailed, ToastType.Error, IconTypes.IncidentTriangle);
        }
    }

    /// <summary>从 `.shijian-backup` 校验完整性（加密包先弹密码框解锁）并执行 merge / replace 导入恢复</summary>
    private async Task OnImportBackupAsync(object obj)
    {
        try
        {
            var filePath = await _dialogService.ShowOpenFilePickerAsync(
                ResourceStrings.BackupFileFilter,
                ["*.shijian-backup", "*.taix-backup", "*.db"],
                ResourceStrings.ChooseBackupFile);
            if (string.IsNullOrEmpty(filePath)) return;

            var bytes = await File.ReadAllBytesAsync(filePath);
            var inspect = await _apiClient.InspectBackupAsync(bytes);
            if (inspect.RequiresPassword)
            {
                _pendingImportBytes = bytes;
                BackupImportFileName = Path.GetFileName(filePath);
                BackupImportPassword = string.Empty;
                BackupImportShowPassword = false;
                BackupImportPasswordError = string.Empty;
                BackupImportPasswordBusy = false;
                BackupImportPasswordModalVisible = true;
                return;
            }

            await ContinueImportAfterInspectAsync(bytes, inspect, password: null);
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.BackupImportFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
    }

    private async Task OnConfirmBackupImportPasswordAsync()
    {
        var bytes = _pendingImportBytes;
        if (bytes == null || bytes.Length == 0)
        {
            CloseAndClearBackupImportPasswordModal();
            return;
        }

        var password = BackupImportPassword;
        if (string.IsNullOrEmpty(password))
        {
            BackupImportPasswordError = ResourceStrings.BackupImportPasswordRequired;
            return;
        }

        BackupImportPasswordBusy = true;
        BackupImportPasswordError = string.Empty;
        try
        {
            var inspect = await _apiClient.InspectBackupAsync(bytes, password);
            if (!inspect.Valid || inspect.RequiresPassword)
            {
                BackupImportPasswordError = ResourceStrings.BackupImportPasswordWrong;
                return;
            }

            // 校验通过：立刻关闭弹窗并清空密码输入框与暂存字节，仅在当前调用帧完成导入
            CloseAndClearBackupImportPasswordModal();
            await ContinueImportAfterInspectAsync(bytes, inspect, password);
        }
        catch (Exception ex)
        {
            Logger.Warn($"加密备份校验失败: {ex.GetType().Name}");
            BackupImportPasswordError = ResourceStrings.BackupImportPasswordWrong;
        }
        finally
        {
            BackupImportPasswordBusy = false;
            password = string.Empty;
        }
    }

    private async Task ContinueImportAfterInspectAsync(byte[] bytes, BackupInspectResult inspect, string? password)
    {
        if (!inspect.Valid || !inspect.Compatible)
        {
            var reason = !string.IsNullOrWhiteSpace(inspect.CompatibilityNote)
                ? inspect.CompatibilityNote
                : (!inspect.Sha256Verified ? "SHA-256 mismatch" : "Integrity check failed");
            _toastService.Toast(string.Format(ResourceStrings.BackupInvalidFile, reason), ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }

        var createdAt = DateTimeOffset.TryParse(inspect.Manifest.CreatedAtUtc, out var dto)
            ? dto.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture)
            : inspect.Manifest.CreatedAtUtc;
        var counts = inspect.Manifest.Counts;
        var summary = string.Format(
            ResourceStrings.BackupInspectSummary,
            createdAt,
            string.IsNullOrWhiteSpace(inspect.Manifest.DeviceName) ? "-" : inspect.Manifest.DeviceName,
            inspect.Manifest.AppVersion,
            inspect.Manifest.SchemaVersion,
            counts.Apps,
            counts.DailyLogs,
            counts.HoursLogs,
            counts.WebSites,
            counts.WebBrowseLogs,
            counts.Categories,
            FormatByteSize(bytes.LongLength));

        if (inspect.Manifest.IncludesConfig || inspect.Manifest.IncludesPluginRegistry || inspect.Manifest.IncludesCloudBackupData)
        {
            var extrasLine = string.Format(
                ResourceStrings.BackupInspectExtrasFormat,
                inspect.Manifest.IncludesConfig ? ResourceStrings.BackupInspectExtraConfig : string.Empty,
                inspect.Manifest.IncludesPluginRegistry ? ResourceStrings.BackupInspectExtraPlugins : string.Empty,
                inspect.Manifest.IncludesCloudBackupData ? ResourceStrings.BackupInspectExtraCloud : string.Empty);
            summary = $"{extrasLine}\n{summary}";
        }

        if (string.Equals(inspect.Manifest.AppName, "Tai", StringComparison.OrdinalIgnoreCase)
            || string.Equals(inspect.Manifest.AppName, "Taix", StringComparison.OrdinalIgnoreCase)
            || string.Equals(inspect.Manifest.AppVersion, "legacy-db", StringComparison.OrdinalIgnoreCase))
        {
            var legacyBanner = string.Format(
                ResourceStrings.BackupLegacySourceBadge,
                string.IsNullOrWhiteSpace(inspect.Manifest.AppName) ? "Tai / Taix" : inspect.Manifest.AppName);
            summary = $"{legacyBanner}\n\n{summary}";
        }

        var choice = await _dialogService.ShowActionDialogAsync(
            ResourceStrings.BackupInspectTitle,
            summary,
            [ResourceStrings.BackupModeMerge, ResourceStrings.BackupModeReplace, ResourceStrings.Cancel]);
        if (choice is not (0 or 1)) return;

        var mode = choice == 0 ? "merge" : "replace";
        var result = await _apiClient.ImportBackupAsync(bytes, mode, password);
        await RefreshAfterImportAsync();

        var modeLabel = mode == "merge" ? ResourceStrings.BackupModeMerge : ResourceStrings.BackupModeReplace;
        _toastService.Success(string.Format(
            ResourceStrings.BackupImportSuccess,
            modeLabel,
            result.Counts.DailyLogs,
            result.Counts.HoursLogs,
            result.Counts.WebBrowseLogs));

        if (result.RestoredCloudBackupData)
        {
            _toastService.Info(ResourceStrings.BackupImportCloudRestoredHint);
        }
    }

    private async Task OnTestWebDavAsync()
    {
        if (string.IsNullOrWhiteSpace(WebDavUrl))
        {
            _toastService.Toast(ResourceStrings.WebDavUrlRequired, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }

        WebDavBusy = true;
        try
        {
            await FlushWebDavConfigAsync();
            var res = await _apiClient.TestWebDavAsync(new WebDavTestRequest
            {
                Url = WebDavUrl.Trim(),
                Username = WebDavUsername?.Trim() ?? string.Empty,
                Password = WebDavPassword ?? string.Empty,
                RemoteFolder = string.IsNullOrWhiteSpace(WebDavRemoteFolder) ? "ShiJian" : WebDavRemoteFolder.Trim()
            });
            if (res.Ok)
            {
                _toastService.Success(string.Format(ResourceStrings.WebDavTestSuccess, res.Message));
            }
            else
            {
                _toastService.Toast(string.Format(ResourceStrings.WebDavTestFailed, res.Message), ToastType.Error, IconTypes.IncidentTriangle);
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.WebDavTestFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            WebDavBusy = false;
        }
    }

    private async Task OnSyncWebDavAsync()
    {
        if (string.IsNullOrWhiteSpace(WebDavUrl))
        {
            _toastService.Toast(ResourceStrings.WebDavUrlRequired, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }

        WebDavBusy = true;
        try
        {
            await FlushWebDavConfigAsync();
            var res = await _apiClient.SyncWebDavAsync(WebDavMergeOnSync, AppVersionHelper.GetDisplayVersion());
            _config.WebDav.LastSyncAtUtc = res.SyncedAtUtc;
            _config.WebDav.LastSyncStatus = res.Message;
            UpdateWebDavStatusText();
            if (res.MergedFiles.Count > 0)
                await RefreshAfterImportAsync();

            _toastService.Success(string.Format(ResourceStrings.WebDavSyncSuccess, res.MergedFiles.Count, res.UploadedFile));
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.WebDavSyncFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            WebDavBusy = false;
        }
    }

    private async Task OnLoadWebDavBackupsAsync()
    {
        if (string.IsNullOrWhiteSpace(WebDavUrl))
        {
            _toastService.Toast(ResourceStrings.WebDavUrlRequired, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }

        WebDavBusy = true;
        try
        {
            await FlushWebDavConfigAsync();
            var list = await _apiClient.GetWebDavBackupsAsync();
            _activeRemoteSource = "webdav";
            RemoteModalTitle = ResourceStrings.WebDavRemoteModalTitle;
            WebDavRemoteBackups = new System.Collections.ObjectModel.ObservableCollection<RemoteBackupItem>(list);
            OnPropertyChanged(nameof(HasWebDavRemoteBackups));
            WebDavRemoteModalVisible = true;
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.WebDavTestFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            WebDavBusy = false;
        }
    }

    private async Task OnRestoreWebDavBackupAsync(object? parameter, string mode)
    {
        if (parameter is not RemoteBackupItem item || string.IsNullOrWhiteSpace(item.FileName)) return;

        var isS3 = string.Equals(_activeRemoteSource, "s3", StringComparison.OrdinalIgnoreCase);
        if (isS3) S3Busy = true; else WebDavBusy = true;
        try
        {
            var result = isS3
                ? await _apiClient.RestoreS3BackupAsync(item.FileName, mode)
                : await _apiClient.RestoreWebDavBackupAsync(item.FileName, mode);
            WebDavRemoteModalVisible = false;
            await RefreshAfterImportAsync();

            var modeLabel = mode == "merge" ? ResourceStrings.BackupModeMerge : ResourceStrings.BackupModeReplace;
            _toastService.Success(string.Format(
                ResourceStrings.BackupImportSuccess,
                modeLabel,
                result.Counts.DailyLogs,
                result.Counts.HoursLogs,
                result.Counts.WebBrowseLogs));
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.BackupImportFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            if (isS3) S3Busy = false; else WebDavBusy = false;
        }
    }

    private async Task OnTestS3Async()
    {
        if (!HasRequiredS3Fields())
        {
            _toastService.Toast(ResourceStrings.S3RequiredFields, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }

        S3Busy = true;
        try
        {
            await FlushS3ConfigAsync();
            var res = await _apiClient.TestS3Async(new S3TestRequest
            {
                Endpoint = S3Endpoint.Trim(),
                Region = string.IsNullOrWhiteSpace(S3Region) ? "auto" : S3Region.Trim(),
                Bucket = S3Bucket.Trim(),
                Prefix = string.IsNullOrWhiteSpace(S3Prefix) ? "ShiJian" : S3Prefix.Trim(),
                AccessKeyId = S3AccessKeyId.Trim(),
                SecretAccessKey = S3SecretAccessKey,
                ForcePathStyle = S3ForcePathStyle
            });
            if (res.Ok)
            {
                _toastService.Success(string.Format(ResourceStrings.WebDavTestSuccess, res.Message));
            }
            else
            {
                _toastService.Toast(string.Format(ResourceStrings.WebDavTestFailed, res.Message), ToastType.Error, IconTypes.IncidentTriangle);
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.WebDavTestFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            S3Busy = false;
        }
    }

    private async Task OnSyncS3Async()
    {
        if (!HasRequiredS3Fields())
        {
            _toastService.Toast(ResourceStrings.S3RequiredFields, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }

        S3Busy = true;
        try
        {
            await FlushS3ConfigAsync();
            var res = await _apiClient.SyncS3Async(S3MergeOnSync, AppVersionHelper.GetDisplayVersion());
            _config.S3.LastSyncAtUtc = res.SyncedAtUtc;
            _config.S3.LastSyncStatus = res.Message;
            UpdateS3StatusText();
            if (res.MergedFiles.Count > 0)
                await RefreshAfterImportAsync();

            _toastService.Success(string.Format(ResourceStrings.WebDavSyncSuccess, res.MergedFiles.Count, res.UploadedFile));
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.WebDavSyncFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            S3Busy = false;
        }
    }

    private async Task OnLoadS3BackupsAsync()
    {
        if (!HasRequiredS3Fields())
        {
            _toastService.Toast(ResourceStrings.S3RequiredFields, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }

        S3Busy = true;
        try
        {
            await FlushS3ConfigAsync();
            var list = await _apiClient.GetS3BackupsAsync();
            _activeRemoteSource = "s3";
            RemoteModalTitle = ResourceStrings.S3RemoteModalTitle;
            WebDavRemoteBackups = new System.Collections.ObjectModel.ObservableCollection<RemoteBackupItem>(list);
            OnPropertyChanged(nameof(HasWebDavRemoteBackups));
            WebDavRemoteModalVisible = true;
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.WebDavTestFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            S3Busy = false;
        }
    }

    private async Task RefreshAfterImportAsync()
    {
        await _appConfig.ReloadFromServerAsync();
        _config = _appConfig.GetConfig();
        LoadWebDavFromConfig();
        LoadS3FromConfig();
        LoadMcpFromConfig();
        OnPropertyChanged(nameof(RefreshShortcut));
        OnPropertyChanged(nameof(SearchShortcut));
        OnPropertyChanged(nameof(NavigateBackShortcut));
        await LoadBrowsersAsync();
        await LoadMergeGroupsAsync();
    }

    private static string FormatByteSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }

    private Task OnCheckUpdateAsync() => _updateCheckerService.ManualCheckForUpdatesAsync();

    private void OnOpenURL(object obj)
    {
        var url = obj?.ToString();
        if (!string.IsNullOrEmpty(url))
            _processService.OpenUrl(url);
    }

    private void LoadMcpFromConfig()
    {
        _isLoadingMcp = true;
        try
        {
            _config.Mcp ??= new McpModel();
            McpEnabled = _config.Mcp.Enabled;
            McpToken = _config.Mcp.Token ?? string.Empty;
            RefreshMcpDerivedViews();
        }
        finally
        {
            _isLoadingMcp = false;
        }
    }

    private async Task OnMcpEnabledChangedAsync()
    {
        if (_isLoadingMcp) return;
        _config.Mcp ??= new McpModel();
        _config.Mcp.Enabled = McpEnabled;
        if (McpEnabled && string.IsNullOrWhiteSpace(_config.Mcp.Token))
        {
            _config.Mcp.Token = GenerateMcpToken();
            McpToken = _config.Mcp.Token;
        }
        RefreshMcpDerivedViews();
        try
        {
            await _appConfig.SaveAsync();
        }
        catch (Exception ex)
        {
            Logger.Error($"保存 MCP 开关配置失败：{ex.Message}", ex);
            _toastService.Error(ResourceStrings.OperationFailedRetry);
        }
    }

    private async Task OnRegenerateMcpTokenAsync()
    {
        _config.Mcp ??= new McpModel();
        _config.Mcp.Token = GenerateMcpToken();
        McpToken = _config.Mcp.Token;
        RefreshMcpDerivedViews();
        try
        {
            await _appConfig.SaveAsync();
            _toastService.Success(ResourceStrings.McpTokenRegeneratedToast);
        }
        catch (Exception ex)
        {
            Logger.Error($"重新生成 MCP Token 失败：{ex.Message}", ex);
            _toastService.Error(ResourceStrings.OperationFailedRetry);
        }
    }

    private async Task CopyTextAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || _clipboardService == null) return;
        await _clipboardService.SetTextAsync(text);
        _toastService.Success(ResourceStrings.McpCopiedToast);
    }

    private async Task CopyMcpTokenAsync()
    {
        if (string.IsNullOrWhiteSpace(McpToken))
        {
            _toastService.Toast(ResourceStrings.McpEnableFirstToast, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }
        await CopyTextAsync(McpToken);
    }

    private async Task CopyMcpPromptAsync()
    {
        if (!McpEnabled || string.IsNullOrWhiteSpace(McpToken))
        {
            _toastService.Toast(ResourceStrings.McpEnableFirstToast, ToastType.Error, IconTypes.IncidentTriangle);
            return;
        }
        await CopyTextAsync(McpInstallPrompt);
    }

    private async Task OnCopyMcpExamplePromptAsync(object? parameter)
    {
        var text = parameter is McpExamplePromptItem item
            ? item.Prompt
            : parameter?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return;
        await CopyTextAsync(text);
    }

    private void RefreshMcpDerivedViews()
    {
        var serverBase = ServerEndpoints.ServerUrl.TrimEnd('/');
        var httpUrl = $"{serverBase}/mcp";
        var stdioPath = ResolveStdioBinaryPath();
        var stdioCmd = $"\"{stdioPath}\" --mcp";

        McpHttpUrl = httpUrl;
        McpStdioCommand = stdioCmd;
        McpStatusText = McpEnabled
            ? ResourceStrings.McpStatusEnabled
            : ResourceStrings.McpStatusDisabled;
        OnPropertyChanged(nameof(McpTokenToggleText));
        var isEnglish = !CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            .Equals("zh", StringComparison.OrdinalIgnoreCase);
        McpInstallPrompt = BuildMcpInstallPrompt(httpUrl, stdioPath, serverBase, McpEnabled, McpToken, isEnglish);
        McpExamplePrompts = new ObservableCollection<McpExamplePromptItem>(BuildMcpExamplePrompts(isEnglish));
    }

    public static IReadOnlyList<McpExamplePromptItem> BuildMcpExamplePrompts(bool isEnglish = false)
    {
        McpExamplePromptItem Create(string key, string tag, string title, string description, string prompt) => new()
        {
            Key = key,
            Tag = tag,
            Title = title,
            Description = description,
            Prompt = prompt,
            CopyAutomationName = isEnglish ? $"Copy prompt: {title}" : $"复制提示词：{title}"
        };

        if (isEnglish)
        {
            return
            [
                Create(
                    "auto_categorize",
                    "Categorize",
                    "Auto-Create Categories & Classify Apps/Sites",
                    "Scan recorded apps and websites, propose a clean category taxonomy with matching rules, and classify them in batches.",
                    "Use ShiJian MCP to read my existing categories (list_categories), apps (list_apps), and websites (list_websites). Propose a clean, practical category structure tailored to my usage (reusing or adding categories with suitable names, colors, and directory/URL rules) and show me the planned mapping for confirmation first. Once I approve, create the categories and assign apps/websites in batches using manage_category, assign_apps_category, and assign_sites_category, then summarize the results."),
                Create(
                    "auto_merge_groups",
                    "Merge Groups",
                    "Auto-Merge Related App & Site Groups",
                    "Detect multiple processes of the same product or matching desktop and web apps, and organize them into merge groups.",
                    "Use ShiJian MCP to inspect my apps (list_apps), websites (list_websites), and existing merge groups (list_merge_groups). Identify related processes belonging to the same product (such as main app, helpers, updaters, or multiple versions) as well as desktop apps and matching web apps that can be merged together. Present the proposed groups, primary_ref, and members for my approval, then apply them via manage_merge_group."),
                Create(
                    "usage_trend_report",
                    "Trend Report",
                    "Write Recent Computer Usage Trend Report",
                    "Aggregate 7-day and 30-day data to uncover underlying shifts, structural changes, and behavioral inflection points behind the charts.",
                    "Use ShiJian MCP to fetch my screen-time data for the past 7 days and past 30 days (calling get_usage_overview with compare_previous enabled, daily get_usage_timeline, and get_category_breakdown; optionally cross-checking with get_hourly_logs or get_app_sessions when needed). Write a usage trend report that goes well beyond restating numbers: focus on uncovering deeper shifts and trends hidden beneath the surface metrics, including trend inflection points and anomalies (pinpointing dates, time windows, and categories), structural shifts in category share, turnover in primary apps and websites, changes between fragmented usage and sustained focus, workday/weekend and time-of-day rhythm shifts, and cross-validated drivers backed by multiple metrics. Clearly separate Data Facts, Comparative Findings, and Possible Causes / Hypotheses to Verify—never fabricate explanations when evidence is insufficient, and state what additional data would confirm them. Include total & daily average changes, core category share and period-over-period shifts, top apps & websites, workday vs. weekend rhythm, a dedicated Deep Trends & Insights section (3–5 key insights, each with a clear evidence chain: observation, supporting numbers/dates, period comparison, plausible cause, and concrete check or action), and 3 concrete suggestions for improving focus and routine. Finally, deliver the report as a clean, visual HTML report with charts."),
                Create(
                    "daily_focus_review",
                    "Focus Review",
                    "Deep-Dive Daily Focus & Distraction Review",
                    "Inspect app sessions and web browsing logs to uncover deep-work blocks and context-switching triggers.",
                    "Use ShiJian MCP to inspect my hourly timeline (get_usage_timeline), app sessions (get_app_sessions), and web browsing logs (get_web_browse_logs) for yesterday (or my most recent full workday). Review my focus quality by identifying my longest deep-work blocks, peak distraction windows, frequent context-switching triggers, and a concise timeline of high- and low-focus periods."),
                Create(
                    "cleanup_ignore_rules",
                    "Noise Cleanup",
                    "Clean Up Noise Processes & Ignore Rules",
                    "Spot system utilities, background popups, or noisy URLs and append confirmed entries to ignore rules.",
                    "Use ShiJian MCP to read my current filter settings (get_settings) along with recorded apps and websites (list_apps, list_websites). Identify likely noise entries such as system utilities, background popups, shell hosts, or irrelevant URLs, and present a categorized ignore list with reasons. After I confirm, add the approved items using update_settings.")
            ];
        }

        return
        [
            Create(
                "auto_categorize",
                "分类整理",
                "自动建立分类并归类应用与网站",
                "扫描现有应用与网站，规划清晰的分类体系与匹配规则，并批量完成归类。",
                "请通过时见 MCP 读取我现有的分类（list_categories）以及已记录的应用（list_apps）和网站（list_websites）。先结合我的常用软件和网站，帮我规划一套清晰实用的分类体系（可保留或补充现有分类，并为新分类配置合适的名称、颜色及目录/URL 匹配规则），列出拟新建分类与归类映射表向我确认；我确认后再调用 manage_category、assign_apps_category 和 assign_sites_category 批量完成创建与归类，并汇报整理结果。"),
            Create(
                "auto_merge_groups",
                "程序合并",
                "自动合并相关程序与网站组",
                "识别同一软件的多个进程或桌面端与网页端，整理并创建子母程序合并组。",
                "请通过时见 MCP 获取我当前的应用列表（list_apps）、网站列表（list_websites）和已有合并组（list_merge_groups）。帮我找出属于同一产品的多个相关进程（如主程序、安装器、助手、不同版本）以及可跨端合并的桌面应用与对应网页端，给出建议合并分组、主成员（primary_ref）和成员列表；经我确认后，调用 manage_merge_group 逐一创建或更新合并组。"),
            Create(
                "usage_trend_report",
                "趋势报告",
                "撰写近期电脑使用情况趋势报告",
                "汇总近 7 天与近 30 天数据，深挖数据报表背后的深层动向、结构性迁移与行为拐点，生成结构化复盘报告。",
                "请通过时见 MCP 查询我最近 7 天和最近 30 天的屏幕使用数据（调用 get_usage_overview 并开启 compare_previous 环比、get_usage_timeline 按天分桶、get_category_breakdown 查看分类占比；必要时可补充调用 get_hourly_logs 或 get_app_sessions 交叉核验）。请撰写一份近期电脑使用情况趋势报告，不要停留在把数字重新罗列：重点发掘隐藏在数据报表之下的深层动向与变化，包括但不限于——趋势拐点与异常波动（具体到日期/时段/分类）、分类占比的结构性迁移、主力应用与网站的更替、使用碎片化与连续专注的变化、工作日/周末与时段节律的迁移，以及多个指标交叉印证后站得住脚的变化动因。请明确区分「数据事实」「对比结论」与「可能原因 / 待验证假设」，证据不足时严禁编造，并指出还需要哪些数据验证。报告需包含：总时长与日均变化、核心分类占比及环比升降、高频应用与网站 Top 榜、工作日与周末节律差异、独立的「深层动向发现」章节（3–5 条关键洞察，每条给出「现象 → 证据 → 周期对比 → 可能原因 → 验证或行动建议」完整证据链），以及 3 条具体的效率与作息优化建议；最终请交付一份结构清晰、带可视化图表的 HTML 报告。"),
            Create(
                "daily_focus_review",
                "专注复盘",
                "复盘单日专注与分心时段",
                "结合应用会话片段与网页浏览流水，分析深度工作段与高频切换干扰源。",
                "请通过时见 MCP 读取我昨天（或最近一个完整工作日）的 24 小时分布（get_usage_timeline）、应用会话明细（get_app_sessions）和网页浏览记录（get_web_browse_logs）。帮我复盘当天的专注表现：找出最长的连续深度工作时段、最容易发生高频窗口切换和分心的时段及诱因，并以时间线形式总结我的效率高峰与低谷。"),
            Create(
                "cleanup_ignore_rules",
                "过滤降噪",
                "清理噪音进程与优化忽略规则",
                "排查系统组件、后台弹窗等无意义记录，按需追加到统计忽略列表。",
                "请通过时见 MCP 读取当前系统过滤配置（get_settings）以及已记录的应用和网站（list_apps、list_websites）。帮我筛选出疑似系统组件、后台弹窗、锁屏/桌面宿主或无需统计的噪音进程与 URL，按类别整理建议忽略清单并说明原因；经我确认后，调用 update_settings 将确认项追加到忽略列表。")
        ];
    }

    public static string GenerateMcpToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(24);
        var encoded = Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
        return $"sj_mcp_{encoded}";
    }

    public static string ResolveStdioBinaryPath()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        if (OperatingSystem.IsMacOS())
        {
            var bundled = Path.Combine(baseDir, "shijian-server");
            if (File.Exists(bundled)) return bundled;
            var toolsPath = "/Applications/ShiJianTools/shijian-server";
            return File.Exists(toolsPath) ? toolsPath : bundled;
        }

        return Path.Combine(baseDir, "shijian-server.exe");
    }

    public static string BuildMcpInstallPrompt(
        string httpUrl,
        string stdioBinaryPath,
        string serverBaseUrl,
        bool enabled,
        string token,
        bool isEnglish = false)
    {
        if (!enabled || string.IsNullOrWhiteSpace(token))
        {
            return ResourceStrings.McpPromptDisabledPreview;
        }

        var stdioArgsJson = $"[\"--mcp\", \"--url\", \"{serverBaseUrl}\", \"--token\", \"{token}\"]";
        var escapedPath = stdioBinaryPath.Replace("\\", "\\\\");

        if (isEnglish)
        {
            return
                $$"""
                Please install and configure the local "ShiJian" screen-time MCP server into the AI Agent / client on this computer (including your own host client, or Claude Desktop, Cursor, Antigravity, Claude Code, Codex, OpenCode, etc.).

                [Connection Parameters]
                - Server Name: shijian
                - Option A (Preferred - Streamable HTTP):
                  - URL: {{httpUrl}}
                  - Header: `Authorization: Bearer {{token}}`
                - Option B (Fallback - STDIO local process bridge):
                  - Executable: {{stdioBinaryPath}}
                  - Args: `--mcp --url {{serverBaseUrl}} --token {{token}}`

                [Priority Rules (Follow Strictly)]
                1. Prefer Option A (Streamable HTTP) first — it avoids spawning child processes and connects directly to the running ShiJian background server.
                2. Only fall back to Option B (STDIO) if the target client/agent does not support HTTP MCP (only supports `command` + `args`) or if Option A fails.
                3. When editing config files, preserve existing MCP servers and only add/update the `shijian` entry.

                [Reference Snippets]
                - HTTP client config:
                  {
                    "mcpServers": {
                      "shijian": {
                        "url": "{{httpUrl}}",
                        "headers": {
                          "Authorization": "Bearer {{token}}"
                        }
                      }
                    }
                  }
                - STDIO fallback config:
                  {
                    "mcpServers": {
                      "shijian": {
                        "command": "{{escapedPath}}",
                        "args": {{stdioArgsJson}}
                      }
                    }
                  }

                [Verification & Safety Rules]
                1. Verify the setup by calling `tools/list` or `get_usage_overview`.
                2. Strict boundary: All raw screen-time logs, app sessions, and web browse logs are strictly READ-ONLY and cannot be modified or deleted; WebDAV credentials and backup overwrite/rollback are excluded. You may read/summarize usage data and manage categories, merge groups, ignore rules, and plugin settings.
                """;
        }

        return
            $$"""
            请帮我把本地「时见（ShiJian）」屏幕使用时间工具的 MCP 服务安装并配置到当前电脑上我所使用的 AI Agent / 客户端中（包括但不限于你自身所在的客户端，或 Claude Desktop、Cursor、Antigravity、Claude Code、Codex、OpenCode 等）。

            【连接参数】
            - 服务名称：shijian
            - 方式 A（首选，Streamable HTTP）：
              - URL：{{httpUrl}}
              - Header：`Authorization: Bearer {{token}}`
            - 方式 B（回退，STDIO 本地进程桥接）：
              - 可执行文件：{{stdioBinaryPath}}
              - 启动参数：`--mcp --url {{serverBaseUrl}} --token {{token}}`

            【优先选择规则（请严格遵守）】
            1. 优先配置方式 A（Streamable HTTP），因为它零子进程开销且直接连接正在运行的时见后台服务。
            2. 仅当你所在的客户端/Agent 不支持远程或本地 HTTP MCP（只支持 `command` + `args` 的 STDIO 配置），或方式 A 实测连接失败时，才回退配置方式 B（STDIO）。
            3. 修改配置文件时请先读取原有 JSON/TOML，只合并/更新 `shijian` 这一项，不要覆盖用户已有的其他 MCP 服务器配置；若不确定当前客户端的配置文件路径，先检查常见默认路径并向我确认。

            【参考配置片段】
            - HTTP 客户端参考（支持 url + headers 的客户端）：
              {
                "mcpServers": {
                  "shijian": {
                    "url": "{{httpUrl}}",
                    "headers": {
                      "Authorization": "Bearer {{token}}"
                    }
                  }
                }
              }
            - STDIO 回退参考（仅不支持 HTTP 时使用）：
              {
                "mcpServers": {
                  "shijian": {
                    "command": "{{escapedPath}}",
                    "args": {{stdioArgsJson}}
                  }
                }
              }

            【安装后自检与使用约束】
            1. 配置完成后，请尝试调用 `tools/list` 或执行一次 `get_usage_overview` 验证连接是否畅通。
            2. 红线说明：所有原始屏幕使用记录、应用会话片段与网页浏览流水均为绝对只读，不可修改或删除；WebDAV 云同步配置与密码及备份覆盖恢复也不对外开放；你可以帮我读取总结统计数据，以及协助整理应用/网站分类、子母程序合并组、忽略规则和提醒插件配置。
            """;
    }

    public override void Dispose()
    {
        _webDavSaveDebounceCts?.Cancel();
        _webDavSaveDebounceCts?.Dispose();
        _s3SaveDebounceCts?.Cancel();
        _s3SaveDebounceCts?.Dispose();
        _appConfig.ConfigChanged -= OnConfigChanged;
        base.Dispose();
    }
}
