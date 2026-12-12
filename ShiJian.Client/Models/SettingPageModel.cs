using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.PageState;
using ShiJian.Client.Shared.Models.Data;

namespace ShiJian.Client.Models;

[GeneratePageState]
public partial class SettingPageModel : ModelBase
{
    private bool _checkUpdateBtnVisibility = true;
    private object? _data;
    private DateTime _delDataEndMonthDate;
    private DateTime _delDataStartMonthDate;
    private DateTime _exportDataEndMonthDate;
    private DateTime _exportDataStartMonthDate;
    private ObservableCollection<string> _tabbarData = [];
    private ObservableCollection<IconTypes> _tabbarIcons = [];
    private ObservableCollection<AppMergeGroupRow> _mergeGroups = [];
    private bool _hasMergeGroups;
    private bool _mergeEditorVisible;
    private bool _isMergeEditorCreate = true;
    private string _mergeEditorName = string.Empty;
    private string _mergeEditorSearch = string.Empty;
    private string _mergeEditorError = string.Empty;
    private ObservableCollection<MergeCandidateRow> _mergeEditorCandidates = [];
    private ObservableCollection<MergeCandidateRow> _mergeEditorSelectedMembers = [];
    private List<SelectItemModel> _browserOptions = [];
    private SelectItemModel? _selectedBrowser;
    private int _tabbarSelectedIndex;
    private string _version = string.Empty;
    private bool _webDavEnabled;
    private string _webDavUrl = string.Empty;
    private string _webDavRemoteFolder = "/ShiJian";
    private string _webDavUsername = string.Empty;
    private string _webDavPassword = string.Empty;
    private List<SelectItemModel> _webDavSyncModeOptions = [];
    private SelectItemModel? _selectedWebDavSyncMode;
    private bool _webDavMergeOnSync = true;
    private string _webDavStatusText = string.Empty;
    private bool _webDavBusy;
    private bool _webDavRemoteModalVisible;
    private ObservableCollection<RemoteBackupItem> _webDavRemoteBackups = [];
    private bool _mcpEnabled;
    private string _mcpToken = string.Empty;
    private bool _mcpTokenRevealed;
    private string _mcpHttpUrl = string.Empty;
    private string _mcpStdioCommand = string.Empty;
    private string _mcpStatusText = string.Empty;
    private string _mcpInstallPrompt = string.Empty;
    private bool _windowTitleEnabled;
    private string _windowTitleAllowedApps = string.Empty;
    private string _windowTitleSensitiveKeywords = string.Empty;
    private List<SelectItemModel> _windowTitleRedactionOptions = [];
    private SelectItemModel? _selectedWindowTitleRedactionMode;
    private string _windowTitleRetentionDaysText = "7";
    private string _windowTitlePreviewProcess = "code";
    private string _windowTitlePreviewInput = string.Empty;
    private string _windowTitlePreviewResult = string.Empty;
    private bool _windowTitleBusy;

    private bool _aiReviewEnabled;
    private List<SelectItemModel> _aiReviewProviderOptions = [];
    private SelectItemModel? _selectedAiReviewProvider;
    private string _aiReviewEndpoint = "https://api.openai.com/v1";
    private string _aiReviewModel = "gpt-4o-mini";
    private string _aiReviewAcpCommand = string.Empty;
    private string _aiReviewAcpArgs = string.Empty;
    private string _aiReviewApiKeyInput = string.Empty;
    private bool _hasAiReviewSavedKey;
    private ObservableCollection<AiEngineRowModel> _aiEngines = [];
    private bool _aiEnableFallback = true;
    private List<SelectItemModel> _aiDailyEngineOptions = [];
    private SelectItemModel? _selectedAiDailyEngine;
    private List<SelectItemModel> _aiDeepReportEngineOptions = [];
    private SelectItemModel? _selectedAiDeepReportEngine;
    private bool _aiIncludeWindowTitles;
    private bool _aiIncludeWebTitles;
    private string _aiSensitiveKeywordsText = string.Empty;
    private bool _aiAutoAnalyzeDaily = true;
    private bool _aiAutoAnalyzeWeekly = true;
    private bool _aiDetectingAcp;
    private string _aiEngineScanSummary = string.Empty;
    private bool _aiEngineEditorVisible;
    private bool _isAiEngineEditorCreate = true;
    private string _aiEngineEditorName = string.Empty;
    private string _aiEngineEditorError = string.Empty;
    private bool _aiEngineEditorTesting;
    private string _aiEngineEditorTestResult = string.Empty;

    public object? Data
    {
        get => _data;
        set
        {
            _data = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<string> TabbarData
    {
        get => _tabbarData;
        set
        {
            _tabbarData = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<IconTypes> TabbarIcons
    {
        get => _tabbarIcons;
        set
        {
            _tabbarIcons = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public int TabbarSelectedIndex
    {
        get => _tabbarSelectedIndex;
        set
        {
            var normalized = Math.Clamp(value, 0, 5);
            if (_tabbarSelectedIndex == normalized) return;
            _tabbarSelectedIndex = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsTab0Selected));
            OnPropertyChanged(nameof(IsTab1Selected));
            OnPropertyChanged(nameof(IsTab2Selected));
            OnPropertyChanged(nameof(IsTab3Selected));
            OnPropertyChanged(nameof(IsTab4Selected));
            OnPropertyChanged(nameof(IsTab5Selected));
        }
    }

    public bool IsTab0Selected => _tabbarSelectedIndex == 0;
    public bool IsTab1Selected => _tabbarSelectedIndex == 1;
    public bool IsTab2Selected => _tabbarSelectedIndex == 2;
    public bool IsTab3Selected => _tabbarSelectedIndex == 3;
    public bool IsTab4Selected => _tabbarSelectedIndex == 4;
    public bool IsTab5Selected => _tabbarSelectedIndex == 5;

    /// <summary>子母程序合并的自动组（N6）</summary>
    public ObservableCollection<AppMergeGroupRow> MergeGroups
    {
        get => _mergeGroups;
        set
        {
            _mergeGroups = value;
            OnPropertyChanged();
        }
    }

    public bool HasMergeGroups
    {
        get => _hasMergeGroups;
        set
        {
            _hasMergeGroups = value;
            OnPropertyChanged();
        }
    }

    /// <summary>默认浏览器候选项（第一项是「自动推荐」）</summary>
    public List<SelectItemModel> BrowserOptions
    {
        get => _browserOptions;
        set
        {
            _browserOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? SelectedBrowser
    {
        get => _selectedBrowser;
        set
        {
            if (ReferenceEquals(_selectedBrowser, value)) return;
            _selectedBrowser = value;
            OnPropertyChanged();
        }
    }

    public string Version
    {
        get => _version;
        set
        {
            _version = value;
            OnPropertyChanged();
        }
    }

    public bool CheckUpdateBtnVisibility
    {
        get => _checkUpdateBtnVisibility;
        set
        {
            _checkUpdateBtnVisibility = value;
            OnPropertyChanged();
        }
    }

    public DateTime DelDataStartMonthDate
    {
        get => _delDataStartMonthDate;
        set
        {
            _delDataStartMonthDate = value;
            OnPropertyChanged();
        }
    }

    public DateTime DelDataEndMonthDate
    {
        get => _delDataEndMonthDate;
        set
        {
            _delDataEndMonthDate = value;
            OnPropertyChanged();
        }
    }

    public DateTime ExportDataStartMonthDate
    {
        get => _exportDataStartMonthDate;
        set
        {
            _exportDataStartMonthDate = value;
            OnPropertyChanged();
        }
    }

    public DateTime ExportDataEndMonthDate
    {
        get => _exportDataEndMonthDate;
        set
        {
            _exportDataEndMonthDate = value;
            OnPropertyChanged();
        }
    }

    public bool MergeEditorVisible
    {
        get => _mergeEditorVisible;
        set
        {
            _mergeEditorVisible = value;
            OnPropertyChanged();
        }
    }

    public bool IsMergeEditorCreate
    {
        get => _isMergeEditorCreate;
        set
        {
            _isMergeEditorCreate = value;
            OnPropertyChanged();
        }
    }

    public string MergeEditorName
    {
        get => _mergeEditorName;
        set
        {
            _mergeEditorName = value;
            OnPropertyChanged();
        }
    }

    public string MergeEditorSearch
    {
        get => _mergeEditorSearch;
        set
        {
            if (_mergeEditorSearch == value) return;
            _mergeEditorSearch = value;
            OnPropertyChanged();
        }
    }

    public string MergeEditorError
    {
        get => _mergeEditorError;
        set
        {
            _mergeEditorError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasMergeEditorError));
        }
    }

    public bool HasMergeEditorError => !string.IsNullOrWhiteSpace(_mergeEditorError);

    public ObservableCollection<MergeCandidateRow> MergeEditorCandidates
    {
        get => _mergeEditorCandidates;
        set
        {
            _mergeEditorCandidates = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<MergeCandidateRow> MergeEditorSelectedMembers
    {
        get => _mergeEditorSelectedMembers;
        set
        {
            _mergeEditorSelectedMembers = value;
            OnPropertyChanged();
        }
    }

    public bool WebDavEnabled
    {
        get => _webDavEnabled;
        set
        {
            if (_webDavEnabled == value) return;
            _webDavEnabled = value;
            OnPropertyChanged();
        }
    }

    public string WebDavUrl
    {
        get => _webDavUrl;
        set
        {
            if (_webDavUrl == value) return;
            _webDavUrl = value;
            OnPropertyChanged();
        }
    }

    public string WebDavRemoteFolder
    {
        get => _webDavRemoteFolder;
        set
        {
            if (_webDavRemoteFolder == value) return;
            _webDavRemoteFolder = value;
            OnPropertyChanged();
        }
    }

    public string WebDavUsername
    {
        get => _webDavUsername;
        set
        {
            if (_webDavUsername == value) return;
            _webDavUsername = value;
            OnPropertyChanged();
        }
    }

    public string WebDavPassword
    {
        get => _webDavPassword;
        set
        {
            if (_webDavPassword == value) return;
            _webDavPassword = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> WebDavSyncModeOptions
    {
        get => _webDavSyncModeOptions;
        set
        {
            _webDavSyncModeOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? SelectedWebDavSyncMode
    {
        get => _selectedWebDavSyncMode;
        set
        {
            if (Equals(_selectedWebDavSyncMode, value)) return;
            _selectedWebDavSyncMode = value;
            OnPropertyChanged();
        }
    }

    public bool WebDavMergeOnSync
    {
        get => _webDavMergeOnSync;
        set
        {
            if (_webDavMergeOnSync == value) return;
            _webDavMergeOnSync = value;
            OnPropertyChanged();
        }
    }

    public string WebDavStatusText
    {
        get => _webDavStatusText;
        set
        {
            if (_webDavStatusText == value) return;
            _webDavStatusText = value;
            OnPropertyChanged();
        }
    }

    public bool WebDavBusy
    {
        get => _webDavBusy;
        set
        {
            if (_webDavBusy == value) return;
            _webDavBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WebDavNotBusy));
        }
    }

    public bool WebDavNotBusy => !_webDavBusy;

    public bool WebDavRemoteModalVisible
    {
        get => _webDavRemoteModalVisible;
        set
        {
            if (_webDavRemoteModalVisible == value) return;
            _webDavRemoteModalVisible = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<RemoteBackupItem> WebDavRemoteBackups
    {
        get => _webDavRemoteBackups;
        set
        {
            _webDavRemoteBackups = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasWebDavRemoteBackups));
        }
    }

    public bool HasWebDavRemoteBackups => _webDavRemoteBackups.Count > 0;

    public bool McpEnabled
    {
        get => _mcpEnabled;
        set
        {
            if (_mcpEnabled == value) return;
            _mcpEnabled = value;
            OnPropertyChanged();
        }
    }

    public string McpToken
    {
        get => _mcpToken;
        set
        {
            var next = value ?? string.Empty;
            if (_mcpToken == next) return;
            _mcpToken = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(McpDisplayToken));
            OnPropertyChanged(nameof(HasMcpToken));
        }
    }

    public bool McpTokenRevealed
    {
        get => _mcpTokenRevealed;
        set
        {
            if (_mcpTokenRevealed == value) return;
            _mcpTokenRevealed = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(McpDisplayToken));
            OnPropertyChanged(nameof(McpTokenToggleText));
        }
    }

    public bool HasMcpToken => !string.IsNullOrWhiteSpace(_mcpToken);

    public string McpDisplayToken
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_mcpToken)) return "—";
            if (_mcpTokenRevealed) return _mcpToken;
            if (_mcpToken.Length <= 12) return new string('•', _mcpToken.Length);
            return $"{_mcpToken[..10]}••••••••••••{_mcpToken[^4..]}";
        }
    }

    public string McpTokenToggleText => _mcpTokenRevealed
        ? ResourceStrings.McpHideToken
        : ResourceStrings.McpShowToken;

    public string McpHttpUrl
    {
        get => _mcpHttpUrl;
        set
        {
            if (_mcpHttpUrl == value) return;
            _mcpHttpUrl = value;
            OnPropertyChanged();
        }
    }

    public string McpStdioCommand
    {
        get => _mcpStdioCommand;
        set
        {
            if (_mcpStdioCommand == value) return;
            _mcpStdioCommand = value;
            OnPropertyChanged();
        }
    }

    public string McpStatusText
    {
        get => _mcpStatusText;
        set
        {
            if (_mcpStatusText == value) return;
            _mcpStatusText = value;
            OnPropertyChanged();
        }
    }

    public string McpInstallPrompt
    {
        get => _mcpInstallPrompt;
        set
        {
            if (_mcpInstallPrompt == value) return;
            _mcpInstallPrompt = value;
            OnPropertyChanged();
        }
    }

    public bool WindowTitleEnabled
    {
        get => _windowTitleEnabled;
        set
        {
            if (_windowTitleEnabled == value) return;
            _windowTitleEnabled = value;
            OnPropertyChanged();
        }
    }

    public string WindowTitleAllowedApps
    {
        get => _windowTitleAllowedApps;
        set
        {
            if (_windowTitleAllowedApps == value) return;
            _windowTitleAllowedApps = value;
            OnPropertyChanged();
        }
    }

    public string WindowTitleSensitiveKeywords
    {
        get => _windowTitleSensitiveKeywords;
        set
        {
            if (_windowTitleSensitiveKeywords == value) return;
            _windowTitleSensitiveKeywords = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> WindowTitleRedactionOptions
    {
        get => _windowTitleRedactionOptions;
        set
        {
            _windowTitleRedactionOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? SelectedWindowTitleRedactionMode
    {
        get => _selectedWindowTitleRedactionMode;
        set
        {
            if (ReferenceEquals(_selectedWindowTitleRedactionMode, value)) return;
            _selectedWindowTitleRedactionMode = value;
            OnPropertyChanged();
        }
    }

    public string WindowTitleRetentionDaysText
    {
        get => _windowTitleRetentionDaysText;
        set
        {
            if (_windowTitleRetentionDaysText == value) return;
            _windowTitleRetentionDaysText = value;
            OnPropertyChanged();
        }
    }

    public string WindowTitlePreviewProcess
    {
        get => _windowTitlePreviewProcess;
        set
        {
            if (_windowTitlePreviewProcess == value) return;
            _windowTitlePreviewProcess = value;
            OnPropertyChanged();
        }
    }

    public string WindowTitlePreviewInput
    {
        get => _windowTitlePreviewInput;
        set
        {
            if (_windowTitlePreviewInput == value) return;
            _windowTitlePreviewInput = value;
            OnPropertyChanged();
        }
    }

    public string WindowTitlePreviewResult
    {
        get => _windowTitlePreviewResult;
        set
        {
            if (_windowTitlePreviewResult == value) return;
            _windowTitlePreviewResult = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasWindowTitlePreviewResult));
        }
    }

    public bool HasWindowTitlePreviewResult => !string.IsNullOrWhiteSpace(_windowTitlePreviewResult);

    public bool WindowTitleBusy
    {
        get => _windowTitleBusy;
        set
        {
            if (_windowTitleBusy == value) return;
            _windowTitleBusy = value;
            OnPropertyChanged();
        }
    }

    public bool AiReviewEnabled
    {
        get => _aiReviewEnabled;
        set
        {
            if (_aiReviewEnabled == value) return;
            _aiReviewEnabled = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> AiReviewProviderOptions
    {
        get => _aiReviewProviderOptions;
        set
        {
            _aiReviewProviderOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? SelectedAiReviewProvider
    {
        get => _selectedAiReviewProvider;
        set
        {
            if (ReferenceEquals(_selectedAiReviewProvider, value)) return;
            _selectedAiReviewProvider = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsAiReviewOpenAiSelected));
            OnPropertyChanged(nameof(IsAiReviewAcpSelected));
        }
    }

    public bool IsAiReviewOpenAiSelected => (SelectedAiReviewProvider?.Id ?? 0) == 0;
    public bool IsAiReviewAcpSelected => (SelectedAiReviewProvider?.Id ?? 0) == 1;

    public string AiReviewEndpoint
    {
        get => _aiReviewEndpoint;
        set
        {
            if (_aiReviewEndpoint == value) return;
            _aiReviewEndpoint = value;
            OnPropertyChanged();
        }
    }

    public string AiReviewModelName
    {
        get => _aiReviewModel;
        set
        {
            if (_aiReviewModel == value) return;
            _aiReviewModel = value;
            OnPropertyChanged();
        }
    }

    public string AiReviewAcpCommand
    {
        get => _aiReviewAcpCommand;
        set
        {
            if (_aiReviewAcpCommand == value) return;
            _aiReviewAcpCommand = value;
            OnPropertyChanged();
        }
    }

    public string AiReviewAcpArgs
    {
        get => _aiReviewAcpArgs;
        set
        {
            if (_aiReviewAcpArgs == value) return;
            _aiReviewAcpArgs = value;
            OnPropertyChanged();
        }
    }

    public string AiReviewApiKeyInput
    {
        get => _aiReviewApiKeyInput;
        set
        {
            if (_aiReviewApiKeyInput == value) return;
            _aiReviewApiKeyInput = value;
            OnPropertyChanged();
        }
    }

    public bool HasAiReviewSavedKey
    {
        get => _hasAiReviewSavedKey;
        set
        {
            if (_hasAiReviewSavedKey == value) return;
            _hasAiReviewSavedKey = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AiReviewKeyStatusText));
        }
    }

    public string AiReviewKeyStatusText => HasAiReviewSavedKey
        ? ResourceStrings.AiReviewApiKeySavedStatus
        : ResourceStrings.AiReviewApiKeyEmptyStatus;

    public ObservableCollection<AiEngineRowModel> AiEngines
    {
        get => _aiEngines;
        set
        {
            _aiEngines = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiEngines));
        }
    }

    public bool HasAiEngines => _aiEngines.Count > 0;

    public bool AiEnableFallback
    {
        get => _aiEnableFallback;
        set
        {
            if (_aiEnableFallback == value) return;
            _aiEnableFallback = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> AiDailyEngineOptions
    {
        get => _aiDailyEngineOptions;
        set
        {
            _aiDailyEngineOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? SelectedAiDailyEngine
    {
        get => _selectedAiDailyEngine;
        set
        {
            if (ReferenceEquals(_selectedAiDailyEngine, value)) return;
            _selectedAiDailyEngine = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> AiDeepReportEngineOptions
    {
        get => _aiDeepReportEngineOptions;
        set
        {
            _aiDeepReportEngineOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? SelectedAiDeepReportEngine
    {
        get => _selectedAiDeepReportEngine;
        set
        {
            if (ReferenceEquals(_selectedAiDeepReportEngine, value)) return;
            _selectedAiDeepReportEngine = value;
            OnPropertyChanged();
        }
    }

    public bool AiIncludeWindowTitles
    {
        get => _aiIncludeWindowTitles;
        set
        {
            if (_aiIncludeWindowTitles == value) return;
            _aiIncludeWindowTitles = value;
            OnPropertyChanged();
        }
    }

    public bool AiIncludeWebTitles
    {
        get => _aiIncludeWebTitles;
        set
        {
            if (_aiIncludeWebTitles == value) return;
            _aiIncludeWebTitles = value;
            OnPropertyChanged();
        }
    }

    public string AiSensitiveKeywordsText
    {
        get => _aiSensitiveKeywordsText;
        set
        {
            if (_aiSensitiveKeywordsText == value) return;
            _aiSensitiveKeywordsText = value;
            OnPropertyChanged();
        }
    }

    public bool AiAutoAnalyzeDaily
    {
        get => _aiAutoAnalyzeDaily;
        set
        {
            if (_aiAutoAnalyzeDaily == value) return;
            _aiAutoAnalyzeDaily = value;
            OnPropertyChanged();
        }
    }

    public bool AiAutoAnalyzeWeekly
    {
        get => _aiAutoAnalyzeWeekly;
        set
        {
            if (_aiAutoAnalyzeWeekly == value) return;
            _aiAutoAnalyzeWeekly = value;
            OnPropertyChanged();
        }
    }

    public bool AiDetectingAcp
    {
        get => _aiDetectingAcp;
        set
        {
            if (_aiDetectingAcp == value) return;
            _aiDetectingAcp = value;
            OnPropertyChanged();
        }
    }

    public string AiEngineScanSummary
    {
        get => _aiEngineScanSummary;
        set
        {
            if (_aiEngineScanSummary == value) return;
            _aiEngineScanSummary = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiEngineScanSummary));
        }
    }

    public bool HasAiEngineScanSummary => !string.IsNullOrWhiteSpace(_aiEngineScanSummary);

    public bool AiEngineEditorVisible
    {
        get => _aiEngineEditorVisible;
        set
        {
            if (_aiEngineEditorVisible == value) return;
            _aiEngineEditorVisible = value;
            OnPropertyChanged();
        }
    }

    public bool IsAiEngineEditorCreate
    {
        get => _isAiEngineEditorCreate;
        set
        {
            if (_isAiEngineEditorCreate == value) return;
            _isAiEngineEditorCreate = value;
            OnPropertyChanged();
        }
    }

    public string AiEngineEditorName
    {
        get => _aiEngineEditorName;
        set
        {
            if (_aiEngineEditorName == value) return;
            _aiEngineEditorName = value;
            OnPropertyChanged();
        }
    }

    public string AiEngineEditorError
    {
        get => _aiEngineEditorError;
        set
        {
            if (_aiEngineEditorError == value) return;
            _aiEngineEditorError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiEngineEditorError));
        }
    }

    public bool HasAiEngineEditorError => !string.IsNullOrWhiteSpace(_aiEngineEditorError);

    public bool AiEngineEditorTesting
    {
        get => _aiEngineEditorTesting;
        set
        {
            if (_aiEngineEditorTesting == value) return;
            _aiEngineEditorTesting = value;
            OnPropertyChanged();
        }
    }

    public string AiEngineEditorTestResult
    {
        get => _aiEngineEditorTestResult;
        set
        {
            if (_aiEngineEditorTestResult == value) return;
            _aiEngineEditorTestResult = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiEngineEditorTestResult));
        }
    }

    public bool HasAiEngineEditorTestResult => !string.IsNullOrWhiteSpace(_aiEngineEditorTestResult);
}

public class AiEngineRowModel : ModelBase
{
    private bool _enabled;
    private bool _isPrimary;
    private bool _isTesting;
    private string _testStatusText = string.Empty;
    private bool _testStatusIsError;

    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Kind { get; init; } = "openai";
    public string Subtitle { get; init; } = string.Empty;
    public bool IsAutoDetected { get; init; }

    public string KindBadge => string.Equals(Kind, "acp", StringComparison.OrdinalIgnoreCase) ? "ACP" : "API";
    public string PrimaryBadgeText => ResourceStrings.AiReviewPrimaryBadge;
    public string AutoDetectedBadgeText => ResourceStrings.AiReviewAutoDetectedBadge;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            OnPropertyChanged();
        }
    }

    public bool IsPrimary
    {
        get => _isPrimary;
        set
        {
            if (_isPrimary == value) return;
            _isPrimary = value;
            OnPropertyChanged();
        }
    }

    public bool IsTesting
    {
        get => _isTesting;
        set
        {
            if (_isTesting == value) return;
            _isTesting = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TestButtonText));
        }
    }

    public string TestButtonText => IsTesting
        ? ResourceStrings.AiReviewTestingButton
        : ResourceStrings.AiReviewTestButton;

    public string TestStatusText
    {
        get => _testStatusText;
        set
        {
            if (_testStatusText == value) return;
            _testStatusText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasTestStatus));
        }
    }

    public bool HasTestStatus => !string.IsNullOrWhiteSpace(_testStatusText);

    public bool TestStatusIsError
    {
        get => _testStatusIsError;
        set
        {
            if (_testStatusIsError == value) return;
            _testStatusIsError = value;
            OnPropertyChanged();
        }
    }
}
