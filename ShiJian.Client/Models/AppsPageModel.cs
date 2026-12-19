using System.Collections.Generic;
using System.Collections.ObjectModel;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.PageState;

namespace ShiJian.Client.Models;

[GeneratePageState]
public partial class AppsPageModel : ModelBase
{
    public AppsPageModel()
    {
        TypeMode = TypeOptions[0];
        FilterMode = FilterOptions[0];
        SortMode = SortOptions[0];
    }

    private string _searchInput = string.Empty;
    private SelectItemModel _typeMode;
    private SelectItemModel _filterMode;
    private SelectItemModel _sortMode;
    private ObservableCollection<AppsLibraryItem> _filteredItems = [];
    private ObservableCollection<AppsLibraryRow> _filteredRows = [];
    private int _columns = 2;
    private string _allRecordedTotalText = "0s";
    private string _trackedSummaryText = string.Empty;
    private string _topLifetimeText = string.Empty;
    private bool _hasTopLifetime;

    public string SearchInput
    {
        get => _searchInput;
        set
        {
            if (_searchInput == value) return;
            _searchInput = value;
            OnPropertyChanged();
        }
    }

    [PageState(LookupFrom = nameof(TypeOptions))]
    public SelectItemModel TypeMode
    {
        get => _typeMode;
        set
        {
            _typeMode = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> TypeOptions { get; } =
    [
        new() { Id = 0, Name = ResourceStrings.ChartFilterAll },
        new() { Id = 1, Name = ResourceStrings.App },
        new() { Id = 2, Name = ResourceStrings.Website }
    ];

    [PageState(LookupFrom = nameof(FilterOptions))]
    public SelectItemModel FilterMode
    {
        get => _filterMode;
        set
        {
            _filterMode = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> FilterOptions { get; } =
    [
        new() { Id = 0, Name = ResourceStrings.ChartFilterAll },
        new() { Id = 1, Name = ResourceStrings.FilterUncategorized }
    ];

    [PageState(LookupFrom = nameof(SortOptions))]
    public SelectItemModel SortMode
    {
        get => _sortMode;
        set
        {
            _sortMode = value;
            OnPropertyChanged();
        }
    }

    public List<SelectItemModel> SortOptions { get; } =
    [
        new() { Id = 0, Name = ResourceStrings.SortByRecentWeighted },
        new() { Id = 1, Name = ResourceStrings.SortByLifetimeTotal },
        new() { Id = 2, Name = ResourceStrings.SortByName }
    ];

    public ObservableCollection<AppsLibraryItem> FilteredItems
    {
        get => _filteredItems;
        set
        {
            _filteredItems = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasFilteredItems));
        }
    }

    public ObservableCollection<AppsLibraryRow> FilteredRows
    {
        get => _filteredRows;
        set
        {
            _filteredRows = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasFilteredItems));
        }
    }

    public bool HasFilteredItems => FilteredRows.Count > 0;

    public int Columns
    {
        get => _columns;
        set
        {
            if (_columns == value) return;
            _columns = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public string AllRecordedTotalText
    {
        get => _allRecordedTotalText;
        set
        {
            if (_allRecordedTotalText == value) return;
            _allRecordedTotalText = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public string TrackedSummaryText
    {
        get => _trackedSummaryText;
        set
        {
            if (_trackedSummaryText == value) return;
            _trackedSummaryText = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public string TopLifetimeText
    {
        get => _topLifetimeText;
        set
        {
            if (_topLifetimeText == value) return;
            _topLifetimeText = value;
            OnPropertyChanged();
        }
    }

    [PageState]
    public bool HasTopLifetime
    {
        get => _hasTopLifetime;
        set
        {
            if (_hasTopLifetime == value) return;
            _hasTopLifetime = value;
            OnPropertyChanged();
        }
    }
}
