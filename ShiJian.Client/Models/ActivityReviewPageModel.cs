using System;
using System.Collections.ObjectModel;
using ShiJian.Client.PageState;

namespace ShiJian.Client.Models;

[GeneratePageState]
public partial class ActivityReviewPageModel : ModelBase
{
    private DateTime _selectedDate = DateTime.Today;
    private string _pageTitle = string.Empty;
    private string _pageDateSubTitle = string.Empty;
    private bool _canGoNextDay;
    private bool _isNotTodaySelected;
    private bool _isLoading;
    private bool _hasError;
    private string _errorText = string.Empty;

    private bool _isAiEnabled;
    private bool _isAiAnalyzing;
    private string _aiAnalyzingText = string.Empty;
    private bool _hasAiReport;
    private string _aiEngineBadgeText = string.Empty;
    private string _aiGeneratedTimeText = string.Empty;
    private string _aiErrorText = string.Empty;

    private string _heroEyebrow = string.Empty;
    private string _heroHeadline = string.Empty;
    private string _heroNarrative = string.Empty;
    private string _heroRhythmTag = string.Empty;
    private bool _hasDayActivity;

    private ObservableCollection<AiHighlightMetricItem> _kpiHighlights = [];
    private ObservableCollection<AiInsightCardItem> _aiInsightCards = [];
    private ObservableCollection<string> _aiRecommendations = [];
    private bool _isRecommendationsExpanded = true;

    private ObservableCollection<AiHourlyBarItem> _hourlyBars = [];
    private ObservableCollection<AiSlotSummaryItem> _slotSummaries = [];
    private ObservableCollection<AiCategoryCompareItem> _categoryComparisons = [];
    private ObservableCollection<AiTopEntityItem> _topApps = [];
    private ObservableCollection<AiTopEntityItem> _topDomains = [];

    private bool _hasWeeklyPreview;
    private string _weeklyHeadline = string.Empty;
    private string _weeklySummary = string.Empty;
    private string _weeklyRangeText = string.Empty;
    private bool _isWeeklyRefreshing;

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
            if (_pageTitle == value) return;
            _pageTitle = value;
            OnPropertyChanged();
        }
    }

    public string PageDateSubTitle
    {
        get => _pageDateSubTitle;
        set
        {
            if (_pageDateSubTitle == value) return;
            _pageDateSubTitle = value;
            OnPropertyChanged();
        }
    }

    public bool CanGoNextDay
    {
        get => _canGoNextDay;
        set
        {
            if (_canGoNextDay == value) return;
            _canGoNextDay = value;
            OnPropertyChanged();
        }
    }

    public bool IsNotTodaySelected
    {
        get => _isNotTodaySelected;
        set
        {
            if (_isNotTodaySelected == value) return;
            _isNotTodaySelected = value;
            OnPropertyChanged();
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            if (_isLoading == value) return;
            _isLoading = value;
            OnPropertyChanged();
        }
    }

    public bool HasError
    {
        get => _hasError;
        set
        {
            if (_hasError == value) return;
            _hasError = value;
            OnPropertyChanged();
        }
    }

    public string ErrorText
    {
        get => _errorText;
        set
        {
            if (_errorText == value) return;
            _errorText = value;
            OnPropertyChanged();
        }
    }

    public bool IsAiEnabled
    {
        get => _isAiEnabled;
        set
        {
            if (_isAiEnabled == value) return;
            _isAiEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowAiSetupBanner));
        }
    }

    public bool ShowAiSetupBanner => !IsAiEnabled;

    public bool IsAiAnalyzing
    {
        get => _isAiAnalyzing;
        set
        {
            if (_isAiAnalyzing == value) return;
            _isAiAnalyzing = value;
            OnPropertyChanged();
        }
    }

    public string AiAnalyzingText
    {
        get => _aiAnalyzingText;
        set
        {
            if (_aiAnalyzingText == value) return;
            _aiAnalyzingText = value;
            OnPropertyChanged();
        }
    }

    public bool HasAiReport
    {
        get => _hasAiReport;
        set
        {
            if (_hasAiReport == value) return;
            _hasAiReport = value;
            OnPropertyChanged();
        }
    }

    public string AiEngineBadgeText
    {
        get => _aiEngineBadgeText;
        set
        {
            if (_aiEngineBadgeText == value) return;
            _aiEngineBadgeText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiEngineBadge));
        }
    }

    public bool HasAiEngineBadge => !string.IsNullOrWhiteSpace(_aiEngineBadgeText);

    public string AiGeneratedTimeText
    {
        get => _aiGeneratedTimeText;
        set
        {
            if (_aiGeneratedTimeText == value) return;
            _aiGeneratedTimeText = value;
            OnPropertyChanged();
        }
    }

    public string AiErrorText
    {
        get => _aiErrorText;
        set
        {
            if (_aiErrorText == value) return;
            _aiErrorText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiError));
        }
    }

    public bool HasAiError => !string.IsNullOrWhiteSpace(_aiErrorText);

    public string HeroEyebrow
    {
        get => _heroEyebrow;
        set
        {
            if (_heroEyebrow == value) return;
            _heroEyebrow = value;
            OnPropertyChanged();
        }
    }

    public string HeroHeadline
    {
        get => _heroHeadline;
        set
        {
            if (_heroHeadline == value) return;
            _heroHeadline = value;
            OnPropertyChanged();
        }
    }

    public string HeroNarrative
    {
        get => _heroNarrative;
        set
        {
            if (_heroNarrative == value) return;
            _heroNarrative = value;
            OnPropertyChanged();
        }
    }

    public string HeroRhythmTag
    {
        get => _heroRhythmTag;
        set
        {
            if (_heroRhythmTag == value) return;
            _heroRhythmTag = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasHeroRhythmTag));
        }
    }

    public bool HasHeroRhythmTag => !string.IsNullOrWhiteSpace(_heroRhythmTag);

    public bool HasDayActivity
    {
        get => _hasDayActivity;
        set
        {
            if (_hasDayActivity == value) return;
            _hasDayActivity = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<AiHighlightMetricItem> KpiHighlights
    {
        get => _kpiHighlights;
        set
        {
            _kpiHighlights = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<AiInsightCardItem> AiInsightCards
    {
        get => _aiInsightCards;
        set
        {
            _aiInsightCards = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiInsightCards));
        }
    }

    public bool HasAiInsightCards => _aiInsightCards.Count > 0;

    public ObservableCollection<string> AiRecommendations
    {
        get => _aiRecommendations;
        set
        {
            _aiRecommendations = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAiRecommendations));
        }
    }

    public bool HasAiRecommendations => _aiRecommendations.Count > 0;

    public bool IsRecommendationsExpanded
    {
        get => _isRecommendationsExpanded;
        set
        {
            if (_isRecommendationsExpanded == value) return;
            _isRecommendationsExpanded = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<AiHourlyBarItem> HourlyBars
    {
        get => _hourlyBars;
        set
        {
            _hourlyBars = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasHourlyBars));
        }
    }

    public bool HasHourlyBars => _hourlyBars.Count > 0 && HasDayActivity;

    public ObservableCollection<AiSlotSummaryItem> SlotSummaries
    {
        get => _slotSummaries;
        set
        {
            _slotSummaries = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<AiCategoryCompareItem> CategoryComparisons
    {
        get => _categoryComparisons;
        set
        {
            _categoryComparisons = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasCategoryComparisons));
        }
    }

    public bool HasCategoryComparisons => _categoryComparisons.Count > 0;

    public ObservableCollection<AiTopEntityItem> TopApps
    {
        get => _topApps;
        set
        {
            _topApps = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasTopApps));
        }
    }

    public bool HasTopApps => _topApps.Count > 0;

    public ObservableCollection<AiTopEntityItem> TopDomains
    {
        get => _topDomains;
        set
        {
            _topDomains = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasTopDomains));
        }
    }

    public bool HasTopDomains => _topDomains.Count > 0;

    public bool HasWeeklyPreview
    {
        get => _hasWeeklyPreview;
        set
        {
            if (_hasWeeklyPreview == value) return;
            _hasWeeklyPreview = value;
            OnPropertyChanged();
        }
    }

    public string WeeklyHeadline
    {
        get => _weeklyHeadline;
        set
        {
            if (_weeklyHeadline == value) return;
            _weeklyHeadline = value;
            OnPropertyChanged();
        }
    }

    public string WeeklySummary
    {
        get => _weeklySummary;
        set
        {
            if (_weeklySummary == value) return;
            _weeklySummary = value;
            OnPropertyChanged();
        }
    }

    public string WeeklyRangeText
    {
        get => _weeklyRangeText;
        set
        {
            if (_weeklyRangeText == value) return;
            _weeklyRangeText = value;
            OnPropertyChanged();
        }
    }

    public bool IsWeeklyRefreshing
    {
        get => _isWeeklyRefreshing;
        set
        {
            if (_isWeeklyRefreshing == value) return;
            _isWeeklyRefreshing = value;
            OnPropertyChanged();
        }
    }
}
