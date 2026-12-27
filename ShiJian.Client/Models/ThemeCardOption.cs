using Avalonia.Media;
using ShiJian.Client.Shared.Models.Config;

namespace ShiJian.Client.Models;

/// <summary>设置页外观中的可视化主题预览卡片项。</summary>
public sealed class ThemeCardOption : ModelBase
{
    private bool _isSelected;
    private string _displayName = string.Empty;
    private string _polarityLabel = string.Empty;

    public AppTheme Theme { get; init; }
    public bool IsSystemSplit { get; init; }

    public IBrush PreviewSidebarBrush { get; init; } = Brushes.Transparent;
    public IBrush PreviewCanvasBrush { get; init; } = Brushes.Transparent;
    public IBrush PreviewCardBrush { get; init; } = Brushes.Transparent;
    public IBrush PreviewBorderBrush { get; init; } = Brushes.Transparent;
    public IBrush PreviewAccentBrush { get; init; } = Brushes.Transparent;
    public IBrush PreviewTextBrush { get; init; } = Brushes.Transparent;
    public IBrush PreviewSubTextBrush { get; init; } = Brushes.Transparent;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (_displayName == value) return;
            _displayName = value;
            OnPropertyChanged();
        }
    }

    public string PolarityLabel
    {
        get => _polarityLabel;
        set
        {
            if (_polarityLabel == value) return;
            _polarityLabel = value;
            OnPropertyChanged();
        }
    }
}
