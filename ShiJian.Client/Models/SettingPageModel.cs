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
    private string _remoteModalTitle = string.Empty;
    private ObservableCollection<RemoteBackupItem> _webDavRemoteBackups = [];
    private bool _s3Enabled;
    private string _s3Endpoint = string.Empty;
    private string _s3Region = "auto";
    private string _s3Bucket = string.Empty;
    private string _s3Prefix = "ShiJian";
    private string _s3AccessKeyId = string.Empty;
    private string _s3SecretAccessKey = string.Empty;
    private bool _s3ForcePathStyle = true;
    private List<SelectItemModel> _s3SyncModeOptions = [];
    private SelectItemModel? _selectedS3SyncMode;
    private bool _s3MergeOnSync = true;
    private string _s3StatusText = string.Empty;
    private bool _s3Busy;
    private bool _mcpEnabled;
    private string _mcpToken = string.Empty;
    private bool _mcpTokenRevealed;
    private string _mcpHttpUrl = string.Empty;
    private string _mcpStdioCommand = string.Empty;
    private string _mcpStatusText = string.Empty;
    private string _mcpInstallPrompt = string.Empty;
    private ObservableCollection<McpExamplePromptItem> _mcpExamplePrompts = [];
    private bool _backupExportModalVisible;
    private bool _backupExportIncludeCloudData;
    private string _backupExportPassword = string.Empty;
    private string _backupExportConfirmPassword = string.Empty;
    private bool _backupExportShowPassword;
    private string _backupExportPasswordStrengthText = string.Empty;
    private string _backupExportError = string.Empty;
    private bool _canConfirmBackupExport = true;
    private bool _backupExportBusy;
    private bool _backupImportPasswordModalVisible;
    private string _backupImportPassword = string.Empty;
    private bool _backupImportShowPassword;
    private string _backupImportPasswordError = string.Empty;
    private bool _backupImportPasswordBusy;
    private string _backupImportFileName = string.Empty;
    private string _webSocketPortText = "8908";
    private string _webSocketPortError = string.Empty;
    private string _browserExtensionPath = string.Empty;
    private bool _browserExtensionExists;
    private bool _firefoxExtensionSigned;
    private ObservableCollection<ThemeCardOption> _themeCards = [];
    private bool _isThemeAccentLocked;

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

    public string RemoteModalTitle
    {
        get => _remoteModalTitle;
        set
        {
            if (_remoteModalTitle == value) return;
            _remoteModalTitle = value;
            OnPropertyChanged();
        }
    }

    public bool S3Enabled
    {
        get => _s3Enabled;
        set
        {
            if (_s3Enabled == value) return;
            _s3Enabled = value;
            OnPropertyChanged();
        }
    }

    public string S3Endpoint
    {
        get => _s3Endpoint;
        set
        {
            if (_s3Endpoint == value) return;
            _s3Endpoint = value;
            OnPropertyChanged();
        }
    }

    public string S3Region
    {
        get => _s3Region;
        set
        {
            if (_s3Region == value) return;
            _s3Region = value;
            OnPropertyChanged();
        }
    }

    public string S3Bucket
    {
        get => _s3Bucket;
        set
        {
            if (_s3Bucket == value) return;
            _s3Bucket = value;
            OnPropertyChanged();
        }
    }

    public string S3Prefix
    {
        get => _s3Prefix;
        set
        {
            if (_s3Prefix == value) return;
            _s3Prefix = value;
            OnPropertyChanged();
        }
    }

    public string S3AccessKeyId
    {
        get => _s3AccessKeyId;
        set
        {
            if (_s3AccessKeyId == value) return;
            _s3AccessKeyId = value;
            OnPropertyChanged();
        }
    }

    public string S3SecretAccessKey
    {
        get => _s3SecretAccessKey;
        set
        {
            if (_s3SecretAccessKey == value) return;
            _s3SecretAccessKey = value;
            OnPropertyChanged();
        }
    }

    public bool S3ForcePathStyle
    {
        get => _s3ForcePathStyle;
        set
        {
            if (_s3ForcePathStyle == value) return;
            _s3ForcePathStyle = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> S3SyncModeOptions
    {
        get => _s3SyncModeOptions;
        set
        {
            _s3SyncModeOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? SelectedS3SyncMode
    {
        get => _selectedS3SyncMode;
        set
        {
            if (Equals(_selectedS3SyncMode, value)) return;
            _selectedS3SyncMode = value;
            OnPropertyChanged();
        }
    }

    public bool S3MergeOnSync
    {
        get => _s3MergeOnSync;
        set
        {
            if (_s3MergeOnSync == value) return;
            _s3MergeOnSync = value;
            OnPropertyChanged();
        }
    }

    public string S3StatusText
    {
        get => _s3StatusText;
        set
        {
            if (_s3StatusText == value) return;
            _s3StatusText = value;
            OnPropertyChanged();
        }
    }

    public bool S3Busy
    {
        get => _s3Busy;
        set
        {
            if (_s3Busy == value) return;
            _s3Busy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(S3NotBusy));
        }
    }

    public bool S3NotBusy => !_s3Busy;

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

    public ObservableCollection<McpExamplePromptItem> McpExamplePrompts
    {
        get => _mcpExamplePrompts;
        set
        {
            if (_mcpExamplePrompts == value) return;
            _mcpExamplePrompts = value;
            OnPropertyChanged();
        }
    }

    public bool BackupExportModalVisible
    {
        get => _backupExportModalVisible;
        set
        {
            if (_backupExportModalVisible == value) return;
            _backupExportModalVisible = value;
            OnPropertyChanged();
        }
    }

    public bool BackupExportIncludeCloudData
    {
        get => _backupExportIncludeCloudData;
        set
        {
            if (_backupExportIncludeCloudData == value) return;
            _backupExportIncludeCloudData = value;
            OnPropertyChanged();
        }
    }

    public string BackupExportPassword
    {
        get => _backupExportPassword;
        set
        {
            var next = value ?? string.Empty;
            if (_backupExportPassword == next) return;
            _backupExportPassword = next;
            OnPropertyChanged();
        }
    }

    public string BackupExportConfirmPassword
    {
        get => _backupExportConfirmPassword;
        set
        {
            var next = value ?? string.Empty;
            if (_backupExportConfirmPassword == next) return;
            _backupExportConfirmPassword = next;
            OnPropertyChanged();
        }
    }

    public bool BackupExportShowPassword
    {
        get => _backupExportShowPassword;
        set
        {
            if (_backupExportShowPassword == value) return;
            _backupExportShowPassword = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BackupExportPasswordChar));
            OnPropertyChanged(nameof(BackupExportPasswordToggleText));
        }
    }

    public char BackupExportPasswordChar => _backupExportShowPassword ? '\0' : '*';

    public string BackupExportPasswordToggleText => _backupExportShowPassword
        ? ResourceStrings.BackupHidePassword
        : ResourceStrings.BackupShowPassword;

    public string BackupExportPasswordStrengthText
    {
        get => _backupExportPasswordStrengthText;
        set
        {
            if (_backupExportPasswordStrengthText == value) return;
            _backupExportPasswordStrengthText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasBackupExportPasswordStrength));
        }
    }

    public bool HasBackupExportPasswordStrength => !string.IsNullOrWhiteSpace(_backupExportPasswordStrengthText);

    public string BackupExportError
    {
        get => _backupExportError;
        set
        {
            if (_backupExportError == value) return;
            _backupExportError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasBackupExportError));
        }
    }

    public bool HasBackupExportError => !string.IsNullOrWhiteSpace(_backupExportError);

    public bool CanConfirmBackupExport
    {
        get => _canConfirmBackupExport;
        set
        {
            if (_canConfirmBackupExport == value) return;
            _canConfirmBackupExport = value;
            OnPropertyChanged();
        }
    }

    public bool BackupExportBusy
    {
        get => _backupExportBusy;
        set
        {
            if (_backupExportBusy == value) return;
            _backupExportBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BackupExportNotBusy));
        }
    }

    public bool BackupExportNotBusy => !_backupExportBusy;

    public bool BackupImportPasswordModalVisible
    {
        get => _backupImportPasswordModalVisible;
        set
        {
            if (_backupImportPasswordModalVisible == value) return;
            _backupImportPasswordModalVisible = value;
            OnPropertyChanged();
        }
    }

    public string BackupImportPassword
    {
        get => _backupImportPassword;
        set
        {
            var next = value ?? string.Empty;
            if (_backupImportPassword == next) return;
            _backupImportPassword = next;
            OnPropertyChanged();
        }
    }

    public bool BackupImportShowPassword
    {
        get => _backupImportShowPassword;
        set
        {
            if (_backupImportShowPassword == value) return;
            _backupImportShowPassword = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BackupImportPasswordChar));
            OnPropertyChanged(nameof(BackupImportPasswordToggleText));
        }
    }

    public char BackupImportPasswordChar => _backupImportShowPassword ? '\0' : '*';

    public string BackupImportPasswordToggleText => _backupImportShowPassword
        ? ResourceStrings.BackupHidePassword
        : ResourceStrings.BackupShowPassword;

    public string BackupImportPasswordError
    {
        get => _backupImportPasswordError;
        set
        {
            if (_backupImportPasswordError == value) return;
            _backupImportPasswordError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasBackupImportPasswordError));
        }
    }

    public bool HasBackupImportPasswordError => !string.IsNullOrWhiteSpace(_backupImportPasswordError);

    public bool BackupImportPasswordBusy
    {
        get => _backupImportPasswordBusy;
        set
        {
            if (_backupImportPasswordBusy == value) return;
            _backupImportPasswordBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BackupImportPasswordNotBusy));
        }
    }

    public bool BackupImportPasswordNotBusy => !_backupImportPasswordBusy;

    public string BackupImportFileName
    {
        get => _backupImportFileName;
        set
        {
            if (_backupImportFileName == value) return;
            _backupImportFileName = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BackupImportPasswordDescText));
        }
    }

    public string BackupImportPasswordDescText =>
        string.Format(ResourceStrings.BackupImportPasswordDesc, _backupImportFileName);

    public string WebSocketPortText
    {
        get => _webSocketPortText;
        set
        {
            if (_webSocketPortText == value) return;
            _webSocketPortText = value;
            OnPropertyChanged();
        }
    }

    public string WebSocketPortError
    {
        get => _webSocketPortError;
        set
        {
            if (_webSocketPortError == value) return;
            _webSocketPortError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasWebSocketPortError));
        }
    }

    public bool HasWebSocketPortError => !string.IsNullOrWhiteSpace(_webSocketPortError);

    public string BrowserExtensionPath
    {
        get => _browserExtensionPath;
        set
        {
            if (_browserExtensionPath == value) return;
            _browserExtensionPath = value;
            OnPropertyChanged();
        }
    }

    public bool BrowserExtensionExists
    {
        get => _browserExtensionExists;
        set
        {
            if (_browserExtensionExists == value) return;
            _browserExtensionExists = value;
            OnPropertyChanged();
        }
    }

    public bool FirefoxExtensionSigned
    {
        get => _firefoxExtensionSigned;
        set
        {
            if (_firefoxExtensionSigned == value) return;
            _firefoxExtensionSigned = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<ThemeCardOption> ThemeCards
    {
        get => _themeCards;
        set
        {
            _themeCards = value;
            OnPropertyChanged();
        }
    }

    public bool IsThemeAccentLocked
    {
        get => _isThemeAccentLocked;
        set
        {
            if (_isThemeAccentLocked == value) return;
            _isThemeAccentLocked = value;
            OnPropertyChanged();
        }
    }
}
