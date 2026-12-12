using System;
using System.Collections.Generic;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.PageState;

namespace ShiJian.Client.Models;

[GeneratePageState]
public partial class ActivityReviewPageModel : ModelBase
{
    private DateTime _selectedDate = DateTime.Today;
    private string _pageTitle = string.Empty;
    private string _pageDateSubTitle = string.Empty;
    private bool _canGoNextDay;
    private bool _isTodaySelected = true;
    private bool _hasError;
    private string _errorText = string.Empty;

    private string _heroEyebrow = string.Empty;
    private string _heroHeadline = string.Empty;
    private string _heroNarrative = string.Empty;
    private bool _hasHeroData;
    private List<ActivityCategorySliceModel> _categorySlices = [];

    private List<DailyActivityGroupModel> _dailyActivityGroups = [];
    private string _timelineSegmentCountText = string.Empty;
    private bool _isAllExpanded;
    private string _totalRawSessionsText = string.Empty;
    private bool _canUndoActivityEdit;
    private bool _hasActivityEdits;
    private string _activityEditStaleHint = string.Empty;

    private List<DailyWebSegmentModel> _dailyWebSegments = [];
    private List<DailyWebHourModel> _dailyWebHours = [];

    private List<ActivityInsightCardModel> _activityInsights = [];
    private string _activityInsightsEmptyText = string.Empty;

    private bool _isEditModalOpen;
    private string _editModalTitle = string.Empty;
    private int _editGroupIndex = -1;
    private int _editActiveTab;
    private string _editName = string.Empty;
    private List<SelectItemModel> _editCategoryOptions = [];
    private SelectItemModel? _editSelectedCategory;
    private string _editNote = string.Empty;
    private bool _canEditSplitTab;
    private List<SelectItemModel> _splitBoundaryOptions = [];
    private SelectItemModel? _selectedSplitBoundary;
    private bool _canEditMergeTab;
    private string _mergeTargetSummary = string.Empty;
    private bool _canRestoreGroup;

    private bool _isProofModalOpen;
    private ActivityInsightCardModel? _proofCard;
    private bool _isResetConfirmOpen;
    private string _resetConfirmDescription = string.Empty;

    private bool _hasActiveNow;
    private string _activeNowAppName = string.Empty;
    private string _activeNowCategoryName = string.Empty;
    private string _activeNowDetailText = string.Empty;
    private string _activeNowColorHex = "#78A0F0";
    private bool _hasCoverageBanner;
    private string _coverageBannerText = string.Empty;
    private string _emptyTimelineMessage = string.Empty;

    private bool _isAiReviewEnabled;
    private bool _isAiPreviewOpen;
    private bool _isAiGenerating;
    private string _aiPreviewProviderLabel = string.Empty;
    private string _aiPreviewPayload = string.Empty;
    private string _aiSummaryText = string.Empty;

    [PageState]
    public DateTime SelectedDate
    {
        get => _selectedDate;
        set
        {
            var normalized = value.Date > DateTime.Today ? DateTime.Today : value.Date;
            if (_selectedDate == normalized) return;
            _selectedDate = normalized;
            OnPropertyChanged();
        }
    }

    public string PageTitle
    {
        get => _pageTitle;
        set
        {
            _pageTitle = value;
            OnPropertyChanged();
        }
    }

    public string PageDateSubTitle
    {
        get => _pageDateSubTitle;
        set
        {
            _pageDateSubTitle = value;
            OnPropertyChanged();
        }
    }

    public bool CanGoNextDay
    {
        get => _canGoNextDay;
        set
        {
            _canGoNextDay = value;
            OnPropertyChanged();
        }
    }

    public bool IsTodaySelected
    {
        get => _isTodaySelected;
        set
        {
            if (_isTodaySelected == value) return;
            _isTodaySelected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsNotTodaySelected));
        }
    }

    public bool IsNotTodaySelected => !IsTodaySelected;

    public bool HasError
    {
        get => _hasError;
        set
        {
            _hasError = value;
            OnPropertyChanged();
        }
    }

    public string ErrorText
    {
        get => _errorText;
        set
        {
            _errorText = value;
            OnPropertyChanged();
        }
    }

    public string HeroEyebrow
    {
        get => _heroEyebrow;
        set
        {
            _heroEyebrow = value;
            OnPropertyChanged();
        }
    }

    public string HeroHeadline
    {
        get => _heroHeadline;
        set
        {
            _heroHeadline = value;
            OnPropertyChanged();
        }
    }

    public string HeroNarrative
    {
        get => _heroNarrative;
        set
        {
            _heroNarrative = value;
            OnPropertyChanged();
        }
    }

    public bool HasHeroData
    {
        get => _hasHeroData;
        set
        {
            _hasHeroData = value;
            OnPropertyChanged();
        }
    }

    public List<ActivityCategorySliceModel> CategorySlices
    {
        get => _categorySlices;
        set
        {
            _categorySlices = value;
            OnPropertyChanged();
        }
    }

    public List<DailyActivityGroupModel> DailyActivityGroups
    {
        get => _dailyActivityGroups;
        set
        {
            _dailyActivityGroups = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasActivityGroups));
            OnPropertyChanged(nameof(IsEmptyActivities));
        }
    }

    public bool HasActivityGroups => DailyActivityGroups.Count > 0;
    public bool IsEmptyActivities => DailyActivityGroups.Count == 0 && !HasError;

    public string TimelineSegmentCountText
    {
        get => _timelineSegmentCountText;
        set
        {
            _timelineSegmentCountText = value;
            OnPropertyChanged();
        }
    }

    public bool IsAllExpanded
    {
        get => _isAllExpanded;
        set
        {
            if (_isAllExpanded == value) return;
            _isAllExpanded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExpandAllToggleText));
        }
    }

    public string ExpandAllToggleText => IsAllExpanded
        ? ResourceStrings.ActivityReviewCollapseAll
        : ResourceStrings.ActivityReviewExpandAll;

    public string TotalRawSessionsText
    {
        get => _totalRawSessionsText;
        set
        {
            _totalRawSessionsText = value;
            OnPropertyChanged();
        }
    }

    public bool CanUndoActivityEdit
    {
        get => _canUndoActivityEdit;
        set
        {
            _canUndoActivityEdit = value;
            OnPropertyChanged();
        }
    }

    public bool HasActivityEdits
    {
        get => _hasActivityEdits;
        set
        {
            _hasActivityEdits = value;
            OnPropertyChanged();
        }
    }

    public string ActivityEditStaleHint
    {
        get => _activityEditStaleHint;
        set
        {
            _activityEditStaleHint = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasActivityEditStaleHint));
        }
    }

    public bool HasActivityEditStaleHint => !string.IsNullOrWhiteSpace(ActivityEditStaleHint);

    public List<DailyWebSegmentModel> DailyWebSegments
    {
        get => _dailyWebSegments;
        set
        {
            _dailyWebSegments = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasWebSegments));
            OnPropertyChanged(nameof(ShowWebHourlyFallback));
            OnPropertyChanged(nameof(HasWebSection));
        }
    }

    public List<DailyWebHourModel> DailyWebHours
    {
        get => _dailyWebHours;
        set
        {
            _dailyWebHours = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasWebHours));
            OnPropertyChanged(nameof(ShowWebHourlyFallback));
            OnPropertyChanged(nameof(HasWebSection));
        }
    }

    public bool HasWebSegments => DailyWebSegments.Count > 0;
    public bool HasWebHours => DailyWebHours.Count > 0;
    public bool ShowWebHourlyFallback => !HasWebSegments && HasWebHours;
    public bool HasWebSection => HasWebSegments || HasWebHours;

    public List<ActivityInsightCardModel> ActivityInsights
    {
        get => _activityInsights;
        set
        {
            _activityInsights = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasActivityInsights));
            OnPropertyChanged(nameof(IsEmptyInsights));
        }
    }

    public bool HasActivityInsights => ActivityInsights.Count > 0;
    public bool IsEmptyInsights => ActivityInsights.Count == 0;

    public string ActivityInsightsEmptyText
    {
        get => _activityInsightsEmptyText;
        set
        {
            _activityInsightsEmptyText = value;
            OnPropertyChanged();
        }
    }

    public bool IsEditModalOpen
    {
        get => _isEditModalOpen;
        set
        {
            _isEditModalOpen = value;
            OnPropertyChanged();
        }
    }

    public string EditModalTitle
    {
        get => _editModalTitle;
        set
        {
            _editModalTitle = value;
            OnPropertyChanged();
        }
    }

    public int EditGroupIndex
    {
        get => _editGroupIndex;
        set
        {
            _editGroupIndex = value;
            OnPropertyChanged();
        }
    }

    public int EditActiveTab
    {
        get => _editActiveTab;
        set
        {
            _editActiveTab = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEditTabModify));
            OnPropertyChanged(nameof(IsEditTabSplit));
            OnPropertyChanged(nameof(IsEditTabMerge));
        }
    }

    public bool IsEditTabModify => EditActiveTab == 0;
    public bool IsEditTabSplit => EditActiveTab == 1;
    public bool IsEditTabMerge => EditActiveTab == 2;

    public string EditName
    {
        get => _editName;
        set
        {
            _editName = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> EditCategoryOptions
    {
        get => _editCategoryOptions;
        set
        {
            _editCategoryOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? EditSelectedCategory
    {
        get => _editSelectedCategory;
        set
        {
            _editSelectedCategory = value;
            OnPropertyChanged();
        }
    }

    public string EditNote
    {
        get => _editNote;
        set
        {
            _editNote = value;
            OnPropertyChanged();
        }
    }

    public bool CanEditSplitTab
    {
        get => _canEditSplitTab;
        set
        {
            _canEditSplitTab = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> SplitBoundaryOptions
    {
        get => _splitBoundaryOptions;
        set
        {
            _splitBoundaryOptions = value;
            OnPropertyChanged();
        }
    }

    public SelectItemModel? SelectedSplitBoundary
    {
        get => _selectedSplitBoundary;
        set
        {
            _selectedSplitBoundary = value;
            OnPropertyChanged();
        }
    }

    public bool CanEditMergeTab
    {
        get => _canEditMergeTab;
        set
        {
            _canEditMergeTab = value;
            OnPropertyChanged();
        }
    }

    public string MergeTargetSummary
    {
        get => _mergeTargetSummary;
        set
        {
            _mergeTargetSummary = value;
            OnPropertyChanged();
        }
    }

    public bool CanRestoreGroup
    {
        get => _canRestoreGroup;
        set
        {
            _canRestoreGroup = value;
            OnPropertyChanged();
        }
    }

    public bool IsProofModalOpen
    {
        get => _isProofModalOpen;
        set
        {
            _isProofModalOpen = value;
            OnPropertyChanged();
        }
    }

    public ActivityInsightCardModel? ProofCard
    {
        get => _proofCard;
        set
        {
            _proofCard = value;
            OnPropertyChanged();
        }
    }

    public bool IsResetConfirmOpen
    {
        get => _isResetConfirmOpen;
        set
        {
            _isResetConfirmOpen = value;
            OnPropertyChanged();
        }
    }

    public string ResetConfirmDescription
    {
        get => _resetConfirmDescription;
        set
        {
            _resetConfirmDescription = value;
            OnPropertyChanged();
        }
    }

    public bool HasActiveNow
    {
        get => _hasActiveNow;
        set
        {
            _hasActiveNow = value;
            OnPropertyChanged();
        }
    }

    public string ActiveNowAppName
    {
        get => _activeNowAppName;
        set
        {
            _activeNowAppName = value;
            OnPropertyChanged();
        }
    }

    public string ActiveNowCategoryName
    {
        get => _activeNowCategoryName;
        set
        {
            _activeNowCategoryName = value;
            OnPropertyChanged();
        }
    }

    public string ActiveNowDetailText
    {
        get => _activeNowDetailText;
        set
        {
            _activeNowDetailText = value;
            OnPropertyChanged();
        }
    }

    public string ActiveNowColorHex
    {
        get => _activeNowColorHex;
        set
        {
            _activeNowColorHex = value;
            OnPropertyChanged();
        }
    }

    public bool HasCoverageBanner
    {
        get => _hasCoverageBanner;
        set
        {
            _hasCoverageBanner = value;
            OnPropertyChanged();
        }
    }

    public string CoverageBannerText
    {
        get => _coverageBannerText;
        set
        {
            _coverageBannerText = value;
            OnPropertyChanged();
        }
    }

    public string EmptyTimelineMessage
    {
        get => _emptyTimelineMessage;
        set
        {
            _emptyTimelineMessage = value;
            OnPropertyChanged();
        }
    }

    public bool IsAiReviewEnabled
    {
        get => _isAiReviewEnabled;
        set
        {
            if (_isAiReviewEnabled == value) return;
            _isAiReviewEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanShowAiTrigger));
        }
    }

    public bool CanShowAiTrigger => IsAiReviewEnabled && HasActivityGroups;

    public bool IsAiPreviewOpen
    {
        get => _isAiPreviewOpen;
        set
        {
            _isAiPreviewOpen = value;
            OnPropertyChanged();
        }
    }

    public bool IsAiGenerating
    {
        get => _isAiGenerating;
        set
        {
            if (_isAiGenerating == value) return;
            _isAiGenerating = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsNotAiGenerating));
            OnPropertyChanged(nameof(AiConfirmButtonText));
        }
    }

    public bool IsNotAiGenerating => !IsAiGenerating;

    public string AiConfirmButtonText => IsAiGenerating
        ? ResourceStrings.AiReviewSending
        : ResourceStrings.AiReviewConfirmSend;

    public string AiPreviewProviderLabel
    {
        get => _aiPreviewProviderLabel;
        set
        {
            _aiPreviewProviderLabel = value;
            OnPropertyChanged();
        }
    }

    public string AiPreviewPayload
    {
        get => _aiPreviewPayload;
        set
        {
            _aiPreviewPayload = value;
            OnPropertyChanged();
        }
    }

    public string AiSummaryText
    {
        get => _aiSummaryText;
        set
        {
            _aiSummaryText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiSummary));
        }
    }

    public bool HasAiSummary => !string.IsNullOrWhiteSpace(AiSummaryText);
}
