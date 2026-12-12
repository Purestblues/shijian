using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ShiJian.Client.Models;
using ShiJian.Client.Servicers;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class ActivityReviewPage : UserControl
{
    private const double NarrowColumnBreakpoint = 780;
    private const double CompactHeroBreakpoint = 680;
    private INotifyPropertyChanged? _observedVm;
    private bool _isNarrowLayout;

    public ActivityReviewPage()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            RebuildHeroBand();
            ApplyResponsiveLayout(Bounds.Width);
        };
        SizeChanged += (_, e) => ApplyResponsiveLayout(e.NewSize.Width);
        Unloaded += (_, _) => DetachObserver();
        if (!Design.IsDesignMode)
        {
            DataContext = ServiceLocator.GetRequiredService<ActivityReviewViewModel>();
        }
    }

    private void ApplyResponsiveLayout(double width)
    {
        if (width <= 0 || MainColumnsGrid is null || TimelineColumnPanel is null || InsightsColumnPanel is null)
            return;

        if (HeroIllustrationBorder != null)
            HeroIllustrationBorder.IsVisible = width >= CompactHeroBreakpoint;

        var isNarrow = width < NarrowColumnBreakpoint;
        if (isNarrow == _isNarrowLayout && MainColumnsGrid.ColumnDefinitions.Count > 0)
            return;
        _isNarrowLayout = isNarrow;

        if (isNarrow)
        {
            MainColumnsGrid.ColumnDefinitions = ColumnDefinitions.Parse("*");
            Grid.SetColumn(TimelineColumnPanel, 0);
            Grid.SetRow(TimelineColumnPanel, 0);
            Grid.SetColumn(InsightsColumnPanel, 0);
            Grid.SetRow(InsightsColumnPanel, 1);
            InsightsColumnPanel.Margin = new Thickness(0, 16, 0, 0);
        }
        else
        {
            MainColumnsGrid.ColumnDefinitions = ColumnDefinitions.Parse("*,20,330");
            Grid.SetColumn(TimelineColumnPanel, 0);
            Grid.SetRow(TimelineColumnPanel, 0);
            Grid.SetColumn(InsightsColumnPanel, 2);
            Grid.SetRow(InsightsColumnPanel, 0);
            InsightsColumnPanel.Margin = new Thickness(0);
        }
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        DetachObserver();
        if (DataContext is INotifyPropertyChanged npc)
        {
            _observedVm = npc;
            _observedVm.PropertyChanged += OnViewModelPropertyChanged;
        }
        RebuildHeroBand();
    }

    private void DetachObserver()
    {
        if (_observedVm != null)
        {
            _observedVm.PropertyChanged -= OnViewModelPropertyChanged;
            _observedVm = null;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ActivityReviewPageModel.CategorySlices))
            RebuildHeroBand();
    }

    private void RebuildHeroBand()
    {
        if (HeroBandGrid is null) return;
        HeroBandGrid.Children.Clear();
        HeroBandGrid.ColumnDefinitions.Clear();

        if (DataContext is not ActivityReviewViewModel vm) return;
        var slices = vm.CategorySlices;
        if (slices == null || slices.Count == 0) return;

        for (var i = 0; i < slices.Count; i++)
        {
            var slice = slices[i];
            var weight = Math.Max(1, slice.Seconds);
            HeroBandGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(weight, GridUnitType.Star)));

            IBrush brush = Color.TryParse(slice.ColorHex, out var color)
                ? new SolidColorBrush(color)
                : Brushes.SteelBlue;

            var segment = new Border
            {
                Background = brush,
                Margin = i < slices.Count - 1 ? new Thickness(0, 0, 2, 0) : new Thickness(0)
            };
            ToolTip.SetTip(segment, $"{slice.Name} · {slice.DurationText}");
            Grid.SetColumn(segment, i);
            HeroBandGrid.Children.Add(segment);
        }
    }

    private void OnActivityGroupPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual source && source.FindAncestorOfType<Button>(true) != null)
            return;

        if (sender is Control { Tag: DailyActivityGroupModel group })
            group.IsExpanded = !group.IsExpanded;
    }

    private void OnActivityAppPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: DailyActivityAppModel app })
            app.IsExpanded = !app.IsExpanded;
    }

    private void OnWebHourPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: DailyWebHourModel hour })
            hour.IsExpanded = !hour.IsExpanded;
    }

    private void OnProofDayPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: ActivityInsightEvidenceDayModel day } &&
            DataContext is ActivityReviewViewModel vm &&
            vm.JumpToEvidenceDateCommand.CanExecute(day))
        {
            vm.JumpToEvidenceDateCommand.Execute(day);
        }
    }
}
