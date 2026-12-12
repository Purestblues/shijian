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
using ShiJian.Client.Shared.Models.Entity;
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
    private readonly ICredentialStore? _credentialStore;
    private readonly IAcpAgentDetector? _acpAgentDetector;
    private readonly IAiReviewService? _aiReviewService;
    private readonly INavigationDataService? _navigationDataService;

    /// <summary>与 <c>BrowserOptions</c> 一一对应的浏览器标识（第一项是空串 = 自动推荐）</summary>
    private readonly List<string> _browserReferences = [];
    private bool _isLoadingBrowsers;
    private bool _isLoadingWebDav;
    private bool _isLoadingMcp;
    private bool _isLoadingWindowTitle;
    private bool _isLoadingAiReview;
    private CancellationTokenSource? _webDavSaveDebounceCts;
    private CancellationTokenSource? _windowTitleSaveDebounceCts;
    private CancellationTokenSource? _aiReviewSaveDebounceCts;
    private readonly IToastService _toastService;
    private readonly ConfigModel _config;
    private List<MergeCandidateRow> _allMergeCandidates = [];
    private int _editingGroupId;
    private string _editingAiEngineId = string.Empty;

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
        IClipboardService? clipboardService = null,
        ICredentialStore? credentialStore = null,
        IAcpAgentDetector? acpAgentDetector = null,
        IAiReviewService? aiReviewService = null,
        INavigationDataService? navigationDataService = null)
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
        _credentialStore = credentialStore;
        _acpAgentDetector = acpAgentDetector;
        _aiReviewService = aiReviewService;
        _navigationDataService = navigationDataService;
        _config = appConfig.GetConfig();

        OpenURL = AsyncRelayCommand.Create<object>(OnOpenURL).DisposeWith(Disposables);
        DelDataCommand = AsyncRelayCommand.CreateFromTask<object>(OnDelDataAsync).DisposeWith(Disposables);
        ExportDataCommand = AsyncRelayCommand.CreateFromTask<object>(OnExportDataAsync).DisposeWith(Disposables);
        ExportCsvCommand = AsyncRelayCommand.CreateFromTask<object>(OnExportCsvAsync).DisposeWith(Disposables);
        ImportBackupCommand = AsyncRelayCommand.CreateFromTask<object>(OnImportBackupAsync).DisposeWith(Disposables);
        TestWebDavCommand = AsyncRelayCommand.CreateFromTask(OnTestWebDavAsync).DisposeWith(Disposables);
        SyncWebDavCommand = AsyncRelayCommand.CreateFromTask(OnSyncWebDavAsync).DisposeWith(Disposables);
        LoadWebDavBackupsCommand = AsyncRelayCommand.CreateFromTask(OnLoadWebDavBackupsAsync).DisposeWith(Disposables);
        RestoreWebDavMergeCommand = AsyncRelayCommand.CreateFromTask<object>(item => OnRestoreWebDavBackupAsync(item, "merge")).DisposeWith(Disposables);
        RestoreWebDavReplaceCommand = AsyncRelayCommand.CreateFromTask<object>(item => OnRestoreWebDavBackupAsync(item, "replace")).DisposeWith(Disposables);
        CloseWebDavRemoteModalCommand = AsyncRelayCommand.Create<object>(_ => { WebDavRemoteModalVisible = false; }).DisposeWith(Disposables);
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
        PreviewWindowTitleCommand = AsyncRelayCommand.CreateFromTask(OnPreviewWindowTitleAsync).DisposeWith(Disposables);
        ClearWindowTitlesCommand = AsyncRelayCommand.CreateFromTask(OnClearWindowTitlesAsync).DisposeWith(Disposables);
        SaveAiReviewApiKeyCommand = AsyncRelayCommand.Create<object>(_ => OnSaveAiReviewApiKey()).DisposeWith(Disposables);
        ClearAiReviewApiKeyCommand = AsyncRelayCommand.Create<object>(_ => OnClearAiReviewApiKey()).DisposeWith(Disposables);
        OpenAddAiEngineCommand = AsyncRelayCommand.Create<object>(_ => OnOpenAddAiEngine()).DisposeWith(Disposables);
        OpenEditAiEngineCommand = AsyncRelayCommand.Create<object>(OnOpenEditAiEngine).DisposeWith(Disposables);
        SaveAiEngineEditorCommand = AsyncRelayCommand.CreateFromTask(OnSaveAiEngineEditorAsync).DisposeWith(Disposables);
        CloseAiEngineEditorCommand = AsyncRelayCommand.Create<object>(_ => { AiEngineEditorVisible = false; }).DisposeWith(Disposables);
        TestAiEngineEditorCommand = AsyncRelayCommand.CreateFromTask(OnTestAiEngineEditorAsync).DisposeWith(Disposables);
        ScanAcpAgentsCommand = AsyncRelayCommand.CreateFromTask(OnScanAcpAgentsAsync).DisposeWith(Disposables);
        TestAiEngineRowCommand = AsyncRelayCommand.CreateFromTask<object>(OnTestAiEngineRowAsync).DisposeWith(Disposables);
        SetPrimaryAiEngineCommand = AsyncRelayCommand.CreateFromTask<object>(OnSetPrimaryAiEngineAsync).DisposeWith(Disposables);
        DeleteAiEngineCommand = AsyncRelayCommand.CreateFromTask<object>(OnDeleteAiEngineAsync).DisposeWith(Disposables);

        appConfig.ConfigChanged += OnConfigChanged;

        Initialize();

        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(McpEnabled))
            {
                _ = OnMcpEnabledChangedAsync();
            }
        };

        // 默认浏览器下拉框换项即保存（没有「保存」按钮，和其他设置项一致）
        WhenPropertyChanged(this, x => x.SelectedBrowser, _ => OnSelectedBrowserChangedAsync());
        WhenPropertyChanged(this, x => x.MergeEditorSearch, _ =>
        {
            FilterMergeCandidates();
            return Task.CompletedTask;
        });

        WhenPropertyChanged(this, x => x.WebDavEnabled, _ => OnWebDavImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavMergeOnSync, _ => OnWebDavImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.SelectedWebDavSyncMode, _ => OnWebDavImmediateSettingChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavUrl, _ => OnWebDavDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavRemoteFolder, _ => OnWebDavDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavUsername, _ => OnWebDavDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WebDavPassword, _ => OnWebDavDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WindowTitleEnabled, _ => OnWindowTitleImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.SelectedWindowTitleRedactionMode, _ => OnWindowTitleImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.WindowTitleAllowedApps, _ => OnWindowTitleDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WindowTitleSensitiveKeywords, _ => OnWindowTitleDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.WindowTitleRetentionDaysText, _ => OnWindowTitleDebouncedTextChangedAsync());
        WhenPropertyChanged(this, x => x.AiReviewEnabled, _ => OnAiReviewImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.AiEnableFallback, _ => OnAiReviewImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.AiIncludeWindowTitles, _ => OnAiReviewImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.AiIncludeWebTitles, _ => OnAiReviewImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.AiAutoAnalyzeDaily, _ => OnAiReviewImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.AiAutoAnalyzeWeekly, _ => OnAiReviewImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.SelectedAiDailyEngine, _ => OnAiReviewImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.SelectedAiDeepReportEngine, _ => OnAiReviewImmediateChangedAsync());
        WhenPropertyChanged(this, x => x.AiSensitiveKeywordsText, _ => OnAiReviewDebouncedTextChangedAsync());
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
    public ICommand PreviewWindowTitleCommand { get; }
    public ICommand ClearWindowTitlesCommand { get; }
    public ICommand SaveAiReviewApiKeyCommand { get; }
    public ICommand ClearAiReviewApiKeyCommand { get; }
    public ICommand OpenAddAiEngineCommand { get; }
    public ICommand OpenEditAiEngineCommand { get; }
    public ICommand SaveAiEngineEditorCommand { get; }
    public ICommand CloseAiEngineEditorCommand { get; }
    public ICommand TestAiEngineEditorCommand { get; }
    public ICommand ScanAcpAgentsCommand { get; }
    public ICommand TestAiEngineRowCommand { get; }
    public ICommand SetPrimaryAiEngineCommand { get; }
    public ICommand DeleteAiEngineCommand { get; }

    /// <summary>进设置页时恢复分页状态并刷新一次（应用表可能在别的页面里改过）</summary>
    public override async Task OnNavigatedToAsync()
    {
        TryRestoreState(_navigationService, _stateService);
        if (!_navigationService.IsNavigatingBack &&
            _navigationDataService?.Data is int targetTab &&
            targetTab is >= 0 and <= 5)
        {
            TabbarSelectedIndex = targetTab;
        }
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

        MergeEditorCandidates.Clear();
        foreach (var item in filtered.Take(120))
        {
            MergeEditorCandidates.Add(item);
        }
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
    public ICommand ExportCsvCommand { get; }
    public ICommand ImportBackupCommand { get; }
    public ICommand TestWebDavCommand { get; }
    public ICommand SyncWebDavCommand { get; }
    public ICommand LoadWebDavBackupsCommand { get; }
    public ICommand RestoreWebDavMergeCommand { get; }
    public ICommand RestoreWebDavReplaceCommand { get; }
    public ICommand CloseWebDavRemoteModalCommand { get; }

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
            RefreshWindowTitleRedactionOptions();
            RefreshMcpDerivedViews();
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

        if (e.HasAnyChange("Mcp.Enabled", "Mcp.Token"))
        {
            LoadMcpFromConfig();
        }

        if (e.HasAnyChange(
            "WindowTitle.Enabled",
            "WindowTitle.AllowedApps",
            "WindowTitle.SensitiveKeywords",
            "WindowTitle.RedactionMode",
            "WindowTitle.RetentionDays"))
        {
            LoadWindowTitleFromConfig();
        }

        if (e.HasAnyChange(
            "AiReview.Enabled",
            "AiReview.PrimaryEngineId",
            "AiReview.DailyEngineId",
            "AiReview.DeepReportEngineId",
            "AiReview.AutoAnalyzeDaily",
            "AiReview.AutoAnalyzeWeekly"))
        {
            LoadAiReviewFromConfig();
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
        RefreshWebDavSyncModeOptions();
        LoadWebDavFromConfig();
        LoadMcpFromConfig();
        RefreshWindowTitleRedactionOptions();
        LoadWindowTitleFromConfig();
        RefreshAiReviewProviderOptions();
        LoadAiReviewFromConfig();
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

    /// <summary>主导出动作：生成 `.shijian-backup`（SQLite VACUUM INTO + SHA-256 + manifest + 图标包）</summary>
    private async Task OnExportDataAsync(object obj)
    {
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
                appVersion: AppVersionHelper.GetDisplayVersion());
            await File.WriteAllBytesAsync(filePath, data);
            _toastService.Success(string.Format(ResourceStrings.BackupExportSuccess, Path.GetFileName(filePath)));
        }
        catch (Exception ex)
        {
            Logger.Error(ex.Message, ex);
            _toastService.Toast(string.Format(ResourceStrings.BackupExportFailed, ex.Message), ToastType.Error, IconTypes.IncidentTriangle);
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

    /// <summary>从 `.shijian-backup` 校验完整性并执行 merge / replace 导入恢复（导入前服务端自动生成本地回滚点）</summary>
    private async Task OnImportBackupAsync(object obj)
    {
        try
        {
            var filePath = await _dialogService.ShowOpenFilePickerAsync(
                ResourceStrings.BackupFileFilter,
                ["*.shijian-backup"],
                ResourceStrings.ChooseBackupFile);
            if (string.IsNullOrEmpty(filePath)) return;

            var bytes = await File.ReadAllBytesAsync(filePath);
            var inspect = await _apiClient.InspectBackupAsync(bytes);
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

            var choice = await _dialogService.ShowActionDialogAsync(
                ResourceStrings.BackupInspectTitle,
                summary,
                [ResourceStrings.BackupModeMerge, ResourceStrings.BackupModeReplace, ResourceStrings.Cancel]);
            if (choice is not (0 or 1)) return;

            var mode = choice == 0 ? "merge" : "replace";
            var result = await _apiClient.ImportBackupAsync(bytes, mode);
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

        WebDavBusy = true;
        try
        {
            var result = await _apiClient.RestoreWebDavBackupAsync(item.FileName, mode);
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
            WebDavBusy = false;
        }
    }

    private async Task RefreshAfterImportAsync()
    {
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
        _windowTitleSaveDebounceCts?.Cancel();
        _windowTitleSaveDebounceCts?.Dispose();
        _aiReviewSaveDebounceCts?.Cancel();
        _aiReviewSaveDebounceCts?.Dispose();
        _appConfig.ConfigChanged -= OnConfigChanged;
        base.Dispose();
    }

    private static readonly string[] WindowTitleRedactionModes = ["mask", "drop"];

    private void RefreshWindowTitleRedactionOptions()
    {
        var current = ResolveWindowTitleRedactionMode();
        _isLoadingWindowTitle = true;
        try
        {
            var options = new List<SelectItemModel>
            {
                new() { Id = 0, Name = ResourceStrings.WindowTitleRedactionMask },
                new() { Id = 1, Name = ResourceStrings.WindowTitleRedactionDrop }
            };
            WindowTitleRedactionOptions = options;
            var idx = Array.FindIndex(WindowTitleRedactionModes, m => string.Equals(m, current, StringComparison.OrdinalIgnoreCase));
            SelectedWindowTitleRedactionMode = options[idx < 0 ? 0 : idx];
        }
        finally
        {
            _isLoadingWindowTitle = false;
        }
    }

    private string ResolveWindowTitleRedactionMode()
    {
        if (SelectedWindowTitleRedactionMode != null
            && SelectedWindowTitleRedactionMode.Id >= 0
            && SelectedWindowTitleRedactionMode.Id < WindowTitleRedactionModes.Length)
        {
            return WindowTitleRedactionModes[SelectedWindowTitleRedactionMode.Id];
        }
        return _config.WindowTitle?.RedactionMode == "drop" ? "drop" : "mask";
    }

    private void LoadWindowTitleFromConfig()
    {
        _isLoadingWindowTitle = true;
        try
        {
            _config.WindowTitle ??= new WindowTitleModel();
            WindowTitleEnabled = _config.WindowTitle.Enabled;
            WindowTitleAllowedApps = string.Join(", ", _config.WindowTitle.AllowedApps ?? []);
            WindowTitleSensitiveKeywords = string.Join(", ", _config.WindowTitle.SensitiveKeywords ?? []);
            WindowTitleRetentionDaysText = Math.Clamp(_config.WindowTitle.RetentionDays, 1, 365).ToString(CultureInfo.InvariantCulture);

            var idx = string.Equals(_config.WindowTitle.RedactionMode, "drop", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            if (WindowTitleRedactionOptions.Count > idx)
                SelectedWindowTitleRedactionMode = WindowTitleRedactionOptions[idx];
        }
        finally
        {
            _isLoadingWindowTitle = false;
        }
    }

    private void ApplyWindowTitleFieldsToConfig()
    {
        _config.WindowTitle ??= new WindowTitleModel();
        _config.WindowTitle.Enabled = WindowTitleEnabled;
        _config.WindowTitle.AllowedApps = ParseCsvTokens(WindowTitleAllowedApps);
        _config.WindowTitle.SensitiveKeywords = ParseCsvTokens(WindowTitleSensitiveKeywords);
        _config.WindowTitle.RedactionMode = ResolveWindowTitleRedactionMode();
        if (int.TryParse(WindowTitleRetentionDaysText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days))
        {
            _config.WindowTitle.RetentionDays = Math.Clamp(days, 1, 365);
        }
    }

    private static List<string> ParseCsvTokens(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        return raw.Split([',', '，', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(item => item.Trim())
            .Where(item => !string.IsNullOrEmpty(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task OnWindowTitleImmediateChangedAsync()
    {
        if (_isLoadingWindowTitle) return;
        ApplyWindowTitleFieldsToConfig();
        try
        {
            await _appConfig.SaveAsync();
        }
        catch (Exception ex)
        {
            Logger.Warn($"保存窗口标题隐私配置失败：{ex.Message}");
        }
    }

    private async Task OnWindowTitleDebouncedTextChangedAsync()
    {
        if (_isLoadingWindowTitle) return;
        ApplyWindowTitleFieldsToConfig();

        _windowTitleSaveDebounceCts?.Cancel();
        _windowTitleSaveDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _windowTitleSaveDebounceCts = cts;
        try
        {
            await Task.Delay(450, cts.Token);
            ApplyWindowTitleFieldsToConfig();
            await _appConfig.SaveAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn($"保存窗口标题隐私配置失败：{ex.Message}");
        }
    }

    private async Task OnPreviewWindowTitleAsync()
    {
        if (WindowTitleBusy) return;
        WindowTitleBusy = true;
        try
        {
            var res = await _dataService.PreviewWindowTitleRedactionAsync(new WindowTitlePreviewRequest
            {
                ProcessName = WindowTitlePreviewProcess?.Trim() ?? string.Empty,
                Title = WindowTitlePreviewInput ?? string.Empty,
                AllowedApps = ParseCsvTokens(WindowTitleAllowedApps),
                SensitiveKeywords = ParseCsvTokens(WindowTitleSensitiveKeywords),
                RedactionMode = ResolveWindowTitleRedactionMode()
            });

            WindowTitlePreviewResult = res.Action switch
            {
                "blocked" => ResourceStrings.WindowTitlePreviewBlocked,
                "drop" => ResourceStrings.WindowTitlePreviewDropped,
                _ => string.Format(
                    CultureInfo.CurrentCulture,
                    ResourceStrings.WindowTitlePreviewResult,
                    res.Action,
                    res.Result ?? string.Empty)
            };
        }
        catch (Exception ex)
        {
            WindowTitlePreviewResult = ex.Message;
        }
        finally
        {
            WindowTitleBusy = false;
        }
    }

    private async Task OnClearWindowTitlesAsync()
    {
        if (WindowTitleBusy) return;
        WindowTitleBusy = true;
        try
        {
            var res = await _dataService.ClearWindowTitlesAsync();
            _toastService.Success(
                string.Format(CultureInfo.CurrentCulture, ResourceStrings.WindowTitleClearedToast, res.Deleted));
        }
        catch (Exception ex)
        {
            _toastService.Toast(ex.Message, ToastType.Error, IconTypes.IncidentTriangle);
        }
        finally
        {
            WindowTitleBusy = false;
        }
    }

    private static readonly string[] AiReviewProviders = ["openai", "acp"];

    private void RefreshAiReviewProviderOptions()
    {
        var current = ResolveAiReviewProvider();
        var options = new List<SelectItemModel>
        {
            new() { Id = 0, Name = ResourceStrings.AiReviewProviderOpenAi },
            new() { Id = 1, Name = ResourceStrings.AiReviewProviderAcp }
        };
        AiReviewProviderOptions = options;
        var idx = Array.FindIndex(AiReviewProviders, p => string.Equals(p, current, StringComparison.OrdinalIgnoreCase));
        SelectedAiReviewProvider = options[idx < 0 ? 0 : idx];
    }

    private string ResolveAiReviewProvider()
    {
        if (SelectedAiReviewProvider != null &&
            SelectedAiReviewProvider.Id >= 0 &&
            SelectedAiReviewProvider.Id < AiReviewProviders.Length)
        {
            return AiReviewProviders[SelectedAiReviewProvider.Id];
        }
        return "openai";
    }

    private void LoadAiReviewFromConfig()
    {
        _isLoadingAiReview = true;
        try
        {
            _config.AiReview ??= new AiReviewModel();
            _config.AiReview.EnsureMigrated();

            AiReviewEnabled = _config.AiReview.Enabled;
            AiEnableFallback = _config.AiReview.EnableFallback;
            AiIncludeWindowTitles = _config.AiReview.IncludeWindowTitles;
            AiIncludeWebTitles = _config.AiReview.IncludeWebTitles;
            AiSensitiveKeywordsText = _config.AiReview.SensitiveKeywords is { Count: > 0 }
                ? string.Join(", ", _config.AiReview.SensitiveKeywords)
                : string.Empty;
            AiAutoAnalyzeDaily = _config.AiReview.AutoAnalyzeDaily;
            AiAutoAnalyzeWeekly = _config.AiReview.AutoAnalyzeWeekly;

            RebuildAiEngineRowsAndRoutingOptions();
        }
        finally
        {
            _isLoadingAiReview = false;
        }
    }

    private void RebuildAiEngineRowsAndRoutingOptions()
    {
        var ai = _config.AiReview ??= new AiReviewModel();
        var existingStatuses = new Dictionary<string, (string Text, bool IsError)>(StringComparer.OrdinalIgnoreCase);
        foreach (var existing in AiEngines)
        {
            if (!string.IsNullOrWhiteSpace(existing.TestStatusText))
                existingStatuses[existing.Id] = (existing.TestStatusText, existing.TestStatusIsError);
        }

        var rows = new ObservableCollection<AiEngineRowModel>();
        var dailyOptions = new List<SelectItemModel>
        {
            new() { Id = 0, Name = ResourceStrings.AiReviewFollowPrimary, Data = string.Empty }
        };
        var deepOptions = new List<SelectItemModel>
        {
            new() { Id = 0, Name = ResourceStrings.AiReviewFollowPrimary, Data = string.Empty }
        };

        for (var i = 0; i < ai.Engines.Count; i++)
        {
            var eng = ai.Engines[i];
            var isPrimary = string.Equals(ai.PrimaryEngineId, eng.Id, StringComparison.OrdinalIgnoreCase) ||
                            (string.IsNullOrWhiteSpace(ai.PrimaryEngineId) && i == 0);
            var isAcp = string.Equals(eng.Kind, "acp", StringComparison.OrdinalIgnoreCase);
            var subtitle = isAcp
                ? $"{eng.AcpCommand} {eng.AcpArgs}".Trim()
                : $"{(string.IsNullOrWhiteSpace(eng.Model) ? "gpt-4o-mini" : eng.Model)} · {eng.Endpoint}".Trim();

            var row = new AiEngineRowModel
            {
                Id = eng.Id,
                Name = string.IsNullOrWhiteSpace(eng.Name) ? eng.Id : eng.Name,
                Kind = isAcp ? "acp" : "openai",
                Subtitle = subtitle,
                Enabled = eng.Enabled,
                IsPrimary = isPrimary,
                IsAutoDetected = eng.IsAutoDetected
            };
            if (existingStatuses.TryGetValue(eng.Id, out var status))
            {
                row.TestStatusText = status.Text;
                row.TestStatusIsError = status.IsError;
            }

            row.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(AiEngineRowModel.Enabled) && !_isLoadingAiReview)
                {
                    _ = OnToggleAiEngineRowEnabledAsync(row);
                }
            };
            rows.Add(row);

            var label = $"{row.Name} ({row.KindBadge})";
            dailyOptions.Add(new SelectItemModel { Id = i + 1, Name = label, Data = eng.Id });
            deepOptions.Add(new SelectItemModel { Id = i + 1, Name = label, Data = eng.Id });
        }

        AiEngines = rows;
        AiDailyEngineOptions = dailyOptions;
        AiDeepReportEngineOptions = deepOptions;

        SelectedAiDailyEngine = FindOptionByData(dailyOptions, ai.DailyEngineId) ?? dailyOptions[0];
        SelectedAiDeepReportEngine = FindOptionByData(deepOptions, ai.DeepReportEngineId) ?? deepOptions[0];
    }

    private static SelectItemModel? FindOptionByData(List<SelectItemModel> options, string? engineId)
    {
        if (string.IsNullOrWhiteSpace(engineId)) return options.Count > 0 ? options[0] : null;
        return options.Find(o => string.Equals(o.Data as string, engineId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private void ApplyAiReviewFieldsToConfig()
    {
        var ai = _config.AiReview ??= new AiReviewModel();
        ai.Enabled = AiReviewEnabled;
        ai.EnableFallback = AiEnableFallback;
        ai.IncludeWindowTitles = AiIncludeWindowTitles;
        ai.IncludeWebTitles = AiIncludeWebTitles;
        ai.SensitiveKeywords = ParseCsvTokens(AiSensitiveKeywordsText);
        ai.AutoAnalyzeDaily = AiAutoAnalyzeDaily;
        ai.AutoAnalyzeWeekly = AiAutoAnalyzeWeekly;
        ai.DailyEngineId = (SelectedAiDailyEngine?.Data as string) ?? string.Empty;
        ai.DeepReportEngineId = (SelectedAiDeepReportEngine?.Data as string) ?? string.Empty;
    }

    private async Task OnToggleAiEngineRowEnabledAsync(AiEngineRowModel row)
    {
        var ai = _config.AiReview ??= new AiReviewModel();
        var target = ai.Engines.Find(e => string.Equals(e.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        if (target == null) return;
        target.Enabled = row.Enabled;
        try
        {
            await _appConfig.SaveAsync();
        }
        catch (Exception ex)
        {
            Logger.Warn($"保存 AI 引擎启用状态失败：{ex.Message}");
        }
    }

    private async Task OnAiReviewImmediateChangedAsync()
    {
        if (_isLoadingAiReview) return;
        ApplyAiReviewFieldsToConfig();
        try
        {
            await _appConfig.SaveAsync();
        }
        catch (Exception ex)
        {
            Logger.Warn($"保存 AI 整理配置失败：{ex.Message}");
        }
    }

    private async Task OnAiReviewDebouncedTextChangedAsync()
    {
        if (_isLoadingAiReview) return;
        ApplyAiReviewFieldsToConfig();

        _aiReviewSaveDebounceCts?.Cancel();
        _aiReviewSaveDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _aiReviewSaveDebounceCts = cts;
        try
        {
            await Task.Delay(450, cts.Token);
            ApplyAiReviewFieldsToConfig();
            await _appConfig.SaveAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.Warn($"保存 AI 整理配置失败：{ex.Message}");
        }
    }

    private void OnOpenAddAiEngine()
    {
        _editingAiEngineId = string.Empty;
        IsAiEngineEditorCreate = true;
        AiEngineEditorName = string.Empty;
        AiEngineEditorError = string.Empty;
        AiEngineEditorTestResult = string.Empty;
        AiReviewEndpoint = "https://api.openai.com/v1";
        AiReviewModelName = "gpt-4o-mini";
        AiReviewAcpCommand = string.Empty;
        AiReviewAcpArgs = string.Empty;
        AiReviewApiKeyInput = string.Empty;
        HasAiReviewSavedKey = false;
        if (AiReviewProviderOptions.Count > 0)
            SelectedAiReviewProvider = AiReviewProviderOptions[0];
        AiEngineEditorVisible = true;
    }

    private void OnOpenEditAiEngine(object? param)
    {
        if (param is not AiEngineRowModel row) return;
        var ai = _config.AiReview ??= new AiReviewModel();
        var engine = ai.Engines.Find(e => string.Equals(e.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        if (engine == null) return;

        _editingAiEngineId = engine.Id;
        IsAiEngineEditorCreate = false;
        AiEngineEditorName = engine.Name;
        AiEngineEditorError = string.Empty;
        AiEngineEditorTestResult = string.Empty;
        AiReviewEndpoint = string.IsNullOrWhiteSpace(engine.Endpoint) ? "https://api.openai.com/v1" : engine.Endpoint;
        AiReviewModelName = string.IsNullOrWhiteSpace(engine.Model) ? "gpt-4o-mini" : engine.Model;
        AiReviewAcpCommand = engine.AcpCommand ?? string.Empty;
        AiReviewAcpArgs = engine.AcpArgs ?? string.Empty;
        AiReviewApiKeyInput = string.Empty;

        var isAcp = string.Equals(engine.Kind, "acp", StringComparison.OrdinalIgnoreCase);
        if (AiReviewProviderOptions.Count > 1)
            SelectedAiReviewProvider = AiReviewProviderOptions[isAcp ? 1 : 0];

        HasAiReviewSavedKey = !isAcp &&
                              _credentialStore != null &&
                              !string.IsNullOrEmpty(Servicers.Instances.OsCredentialStore.ReadEngineSecret(_credentialStore, engine.Id));
        AiEngineEditorVisible = true;
    }

    private async Task OnSaveAiEngineEditorAsync()
    {
        AiEngineEditorError = string.Empty;
        var kind = ResolveAiReviewProvider();
        var name = AiEngineEditorName?.Trim() ?? string.Empty;
        var endpoint = AiReviewEndpoint?.Trim() ?? string.Empty;
        var model = AiReviewModelName?.Trim() ?? string.Empty;
        var acpCmd = AiReviewAcpCommand?.Trim() ?? string.Empty;
        var acpArgs = AiReviewAcpArgs?.Trim() ?? string.Empty;

        if (kind == "openai")
        {
            if (string.IsNullOrWhiteSpace(endpoint) ||
                (!endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                 !endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                AiEngineEditorError = "接口地址必须以 http:// 或 https:// 开头。";
                return;
            }
            if (string.IsNullOrWhiteSpace(model))
                model = "gpt-4o-mini";
            if (string.IsNullOrWhiteSpace(name))
                name = model;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(acpCmd))
            {
                AiEngineEditorError = "请填写标准 ACP 代理的可执行命令或路径。";
                return;
            }
            if (string.IsNullOrWhiteSpace(name))
                name = $"ACP ({Path.GetFileNameWithoutExtension(acpCmd)})";
        }

        var ai = _config.AiReview ??= new AiReviewModel();
        AiEngineProfileModel target;
        if (string.IsNullOrWhiteSpace(_editingAiEngineId))
        {
            var newId = $"{kind}-{Guid.NewGuid():N}"[..(kind.Length + 9)];
            target = new AiEngineProfileModel
            {
                Id = newId,
                Enabled = true
            };
            ai.Engines.Add(target);
            if (string.IsNullOrWhiteSpace(ai.PrimaryEngineId))
                ai.PrimaryEngineId = newId;
        }
        else
        {
            target = ai.Engines.Find(e => string.Equals(e.Id, _editingAiEngineId, StringComparison.OrdinalIgnoreCase))
                     ?? new AiEngineProfileModel { Id = _editingAiEngineId, Enabled = true };
            if (!ai.Engines.Contains(target))
                ai.Engines.Add(target);
        }

        target.Name = name;
        target.Kind = kind;
        target.Endpoint = kind == "openai" ? endpoint : string.Empty;
        target.Model = kind == "openai" ? model : string.Empty;
        target.AcpCommand = kind == "acp" ? acpCmd : string.Empty;
        target.AcpArgs = kind == "acp" ? acpArgs : string.Empty;

        var apiKeyInput = AiReviewApiKeyInput?.Trim() ?? string.Empty;
        if (kind == "openai" && !string.IsNullOrEmpty(apiKeyInput) && _credentialStore != null)
        {
            _credentialStore.WriteSecret(Servicers.Instances.OsCredentialStore.GetEngineApiKeyTarget(target.Id), apiKeyInput);
            AiReviewApiKeyInput = string.Empty;
            HasAiReviewSavedKey = true;
        }

        try
        {
            await _appConfig.SaveAsync();
            _isLoadingAiReview = true;
            try
            {
                RebuildAiEngineRowsAndRoutingOptions();
            }
            finally
            {
                _isLoadingAiReview = false;
            }
            AiEngineEditorVisible = false;
            _toastService.Success("已保存 AI 引擎配置");
        }
        catch (Exception ex)
        {
            AiEngineEditorError = ex.Message;
        }
    }

    private async Task OnTestAiEngineEditorAsync()
    {
        if (_aiReviewService == null) return;
        AiEngineEditorTesting = true;
        AiEngineEditorError = string.Empty;
        AiEngineEditorTestResult = string.Empty;
        try
        {
            var kind = ResolveAiReviewProvider();
            var temp = new AiEngineProfileModel
            {
                Id = string.IsNullOrWhiteSpace(_editingAiEngineId) ? "preview-test" : _editingAiEngineId,
                Name = AiEngineEditorName?.Trim() ?? string.Empty,
                Kind = kind,
                Enabled = true,
                Endpoint = AiReviewEndpoint?.Trim() ?? string.Empty,
                Model = AiReviewModelName?.Trim() ?? string.Empty,
                AcpCommand = AiReviewAcpCommand?.Trim() ?? string.Empty,
                AcpArgs = AiReviewAcpArgs?.Trim() ?? string.Empty
            };
            var overrideKey = string.IsNullOrWhiteSpace(AiReviewApiKeyInput) ? null : AiReviewApiKeyInput.Trim();
            var result = await _aiReviewService.TestEngineAsync(temp, overrideKey);
            AiEngineEditorTestResult = result.Success
                ? $"{result.Message} · {result.LatencyMs}ms"
                : $"连接失败：{result.Message}";
        }
        finally
        {
            AiEngineEditorTesting = false;
        }
    }

    private async Task OnScanAcpAgentsAsync()
    {
        if (_acpAgentDetector == null || AiDetectingAcp) return;
        AiDetectingAcp = true;
        try
        {
            var detected = await Task.Run(() => _acpAgentDetector.DetectInstalledAgents());
            var ai = _config.AiReview ??= new AiReviewModel();
            ai.EnsureMigrated();

            var added = 0;
            foreach (var agent in detected)
            {
                var exists = ai.Engines.Exists(e =>
                    string.Equals(e.Id, agent.Id, StringComparison.OrdinalIgnoreCase) ||
                    (string.Equals(e.Kind, "acp", StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(e.AcpCommand, agent.Command, StringComparison.OrdinalIgnoreCase)));
                if (exists) continue;

                ai.Engines.Add(new AiEngineProfileModel
                {
                    Id = agent.Id,
                    Name = agent.DisplayName,
                    Kind = "acp",
                    Enabled = true,
                    AcpCommand = agent.Command,
                    AcpArgs = agent.Args,
                    IsAutoDetected = true
                });
                if (string.IsNullOrWhiteSpace(ai.PrimaryEngineId))
                    ai.PrimaryEngineId = agent.Id;
                added++;
            }

            if (added > 0)
            {
                await _appConfig.SaveAsync();
                _isLoadingAiReview = true;
                try
                {
                    RebuildAiEngineRowsAndRoutingOptions();
                }
                finally
                {
                    _isLoadingAiReview = false;
                }
            }

            AiEngineScanSummary = detected.Count == 0
                ? "未在本机 PATH 或常见目录发现标准 ACP 代理。"
                : $"发现 {detected.Count} 个标准 ACP 代理，本次新增 {added} 个。";
        }
        catch (Exception ex)
        {
            _toastService.Error($"扫描 ACP 失败：{ex.Message}");
        }
        finally
        {
            AiDetectingAcp = false;
        }
    }

    private async Task OnTestAiEngineRowAsync(object? param)
    {
        if (param is not AiEngineRowModel row || _aiReviewService == null || row.IsTesting) return;
        var engine = _config.AiReview?.Engines.Find(e => string.Equals(e.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        if (engine == null) return;

        row.IsTesting = true;
        row.TestStatusText = string.Empty;
        row.TestStatusIsError = false;
        try
        {
            var res = await _aiReviewService.TestEngineAsync(engine);
            row.TestStatusIsError = !res.Success;
            row.TestStatusText = res.Success
                ? $"{res.Message} · {res.LatencyMs}ms"
                : res.Message;
        }
        finally
        {
            row.IsTesting = false;
        }
    }

    private async Task OnSetPrimaryAiEngineAsync(object? param)
    {
        if (param is not AiEngineRowModel row) return;
        var ai = _config.AiReview ??= new AiReviewModel();
        ai.PrimaryEngineId = row.Id;
        try
        {
            await _appConfig.SaveAsync();
            _isLoadingAiReview = true;
            try
            {
                RebuildAiEngineRowsAndRoutingOptions();
            }
            finally
            {
                _isLoadingAiReview = false;
            }
        }
        catch (Exception ex)
        {
            _toastService.Error($"设置默认引擎失败：{ex.Message}");
        }
    }

    private async Task OnDeleteAiEngineAsync(object? param)
    {
        if (param is not AiEngineRowModel row) return;
        var ai = _config.AiReview ??= new AiReviewModel();
        ai.Engines.RemoveAll(e => string.Equals(e.Id, row.Id, StringComparison.OrdinalIgnoreCase));

        if (string.Equals(ai.PrimaryEngineId, row.Id, StringComparison.OrdinalIgnoreCase))
            ai.PrimaryEngineId = ai.Engines.Count > 0 ? ai.Engines[0].Id : string.Empty;
        if (string.Equals(ai.DailyEngineId, row.Id, StringComparison.OrdinalIgnoreCase))
            ai.DailyEngineId = string.Empty;
        if (string.Equals(ai.DeepReportEngineId, row.Id, StringComparison.OrdinalIgnoreCase))
            ai.DeepReportEngineId = string.Empty;

        _credentialStore?.DeleteSecret(Servicers.Instances.OsCredentialStore.GetEngineApiKeyTarget(row.Id));

        try
        {
            await _appConfig.SaveAsync();
            _isLoadingAiReview = true;
            try
            {
                RebuildAiEngineRowsAndRoutingOptions();
            }
            finally
            {
                _isLoadingAiReview = false;
            }
        }
        catch (Exception ex)
        {
            _toastService.Error($"删除 AI 引擎失败：{ex.Message}");
        }
    }

    private void OnSaveAiReviewApiKey()
    {
        if (_credentialStore == null) return;
        var key = AiReviewApiKeyInput?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(key)) return;
        if (string.IsNullOrWhiteSpace(_editingAiEngineId))
        {
            _toastService.Info("新建引擎时直接点击下方「保存」即可同时存入密钥。");
            return;
        }

        try
        {
            _credentialStore.WriteSecret(Servicers.Instances.OsCredentialStore.GetEngineApiKeyTarget(_editingAiEngineId), key);
            AiReviewApiKeyInput = string.Empty;
            HasAiReviewSavedKey = true;
            _toastService.Success(ResourceStrings.AiReviewKeySavedToast);
        }
        catch (Exception ex)
        {
            _toastService.Error(ex.Message);
        }
    }

    private void OnClearAiReviewApiKey()
    {
        if (_credentialStore == null || string.IsNullOrWhiteSpace(_editingAiEngineId)) return;
        try
        {
            _credentialStore.DeleteSecret(Servicers.Instances.OsCredentialStore.GetEngineApiKeyTarget(_editingAiEngineId));
            if (string.Equals(_editingAiEngineId, "legacy-openai", StringComparison.OrdinalIgnoreCase))
                _credentialStore.DeleteSecret(Servicers.Instances.OsCredentialStore.AiReviewApiKeyTarget);
            AiReviewApiKeyInput = string.Empty;
            HasAiReviewSavedKey = false;
            _toastService.Info(ResourceStrings.AiReviewKeyClearedToast);
        }
        catch (Exception ex)
        {
            _toastService.Error(ex.Message);
        }
    }
}
