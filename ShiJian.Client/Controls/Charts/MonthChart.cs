using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.Controls.Charts.Model;

namespace ShiJian.Client.Controls.Charts;

public class MonthChart : TemplatedControl
{
    public static readonly StyledProperty<IEnumerable<ChartsDataModel>> DataProperty =
        AvaloniaProperty.Register<MonthChart, IEnumerable<ChartsDataModel>>(nameof(Data));

    public static readonly DirectProperty<MonthChart, int> ShowLimitProperty =
        AvaloniaProperty.RegisterDirect<MonthChart, int>(
            nameof(ShowLimit), o => o.ShowLimit, (o, v) => o.ShowLimit = v);

    public static readonly DirectProperty<MonthChart, ICommand> ClickCommandProperty =
        AvaloniaProperty.RegisterDirect<MonthChart, ICommand>(
            nameof(ClickCommand), o => o.ClickCommand, (o, v) => o.ClickCommand = v);

    public static readonly DirectProperty<MonthChart, ContextMenu> ItemMenuProperty =
        AvaloniaProperty.RegisterDirect<MonthChart, ContextMenu>(
            nameof(ItemMenu), o => o.ItemMenu, (o, v) => o.ItemMenu = v);

    private int _showLimit;
    private ICommand _clickCommand;
    private ContextMenu _itemMenu;
    private Grid _monthContainer;
    private EmptyData _emptyDataView;
    private readonly List<ChartsItemTypeMonth> _clickHandledControls = [];

    public event EventHandler? OnItemClick;

    public IEnumerable<ChartsDataModel>? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public int ShowLimit
    {
        get => _showLimit;
        set => SetAndRaise(ShowLimitProperty, ref _showLimit, value);
    }

    public ICommand ClickCommand
    {
        get => _clickCommand;
        set => SetAndRaise(ClickCommandProperty, ref _clickCommand, value);
    }

    public ContextMenu ItemMenu
    {
        get => _itemMenu;
        set => SetAndRaise(ItemMenuProperty, ref _itemMenu, value);
    }

    protected override Type StyleKeyOverride => typeof(MonthChart);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _monthContainer = e.NameScope.Get<Grid>("MonthContainer");
        _emptyDataView = e.NameScope.Find<EmptyData>("EmptyDataView");
        if (Data != null)
            Render();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DataProperty)
            Render();
    }

    protected override void OnUnloaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        DetachItemHandlers();
    }

    private void DetachItemHandlers()
    {
        foreach (var control in _clickHandledControls)
            control.PointerPressed -= OnItemPointerPressed;
        _clickHandledControls.Clear();
    }

    private void Render()
    {
        if (_monthContainer == null) return;
        DetachItemHandlers();
        _monthContainer.Children.Clear();

        var list = Data?.ToList();
        if (list == null)
        {
            return;
        }
        if (list.Count == 0)
        {
            if (_emptyDataView != null) _emptyDataView.IsVisible = true;
            return;
        }
        if (_emptyDataView != null) _emptyDataView.IsVisible = false;

        var month = list[0].DateTime;
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        var maxValue = list.Max(m => m.Value);

        string[] week =
        [
            Application.Current?.Resources["Mon"] as string ?? "Mon",
            Application.Current?.Resources["Tue"] as string ?? "Tue",
            Application.Current?.Resources["Wed"] as string ?? "Wed",
            Application.Current?.Resources["Thu"] as string ?? "Thu",
            Application.Current?.Resources["Fri"] as string ?? "Fri",
            Application.Current?.Resources["Sat"] as string ?? "Sat",
            Application.Current?.Resources["Sun"] as string ?? "Sun"
        ];

        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        var dataGrid = new Grid();

        for (var i = 0; i < 7; i++)
        {
            dataGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var header = new TextBlock
            {
                Text = week[i],
                FontSize = 11,
                FontWeight = Avalonia.Media.FontWeight.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            if (Application.Current is { } app &&
                app.CheckAccess() &&
                app.TryFindResource("SubTextBrush", app.ActualThemeVariant, out var subObj) &&
                subObj is Avalonia.Media.IBrush subBrush)
            {
                header.Foreground = subBrush;
            }
            Grid.SetColumn(header, i);
            headerGrid.Children.Add(header);
        }

        for (var i = 0; i < 6; i++)
            dataGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // empty placeholders
        for (var i = 0; i < days; i++)
        {
            var date = new DateTime(month.Year, month.Month, i + 1);
            var chartsItem = new ChartsItemTypeMonth { Data = new ChartsDataModel { DateTime = date } };
            var location = CalGridLocation(date);
            Grid.SetColumn(chartsItem, location[0]);
            Grid.SetRow(chartsItem, location[1]);
            dataGrid.Children.Add(chartsItem);
        }

        // data items
        foreach (var item in list)
        {
            var chartsItem = new ChartsItemTypeMonth
            {
                Data = item,
                MaxValue = maxValue
            };
            ToolTip.SetTip(chartsItem, item.PopupText);
            chartsItem.PointerPressed += OnItemPointerPressed;
            _clickHandledControls.Add(chartsItem);

            var location = CalGridLocation(item.DateTime);
            Grid.SetColumn(chartsItem, location[0]);
            Grid.SetRow(chartsItem, location[1]);
            dataGrid.Children.Add(chartsItem);
        }

        var sp = new StackPanel();
        sp.Children.Add(headerGrid);
        sp.Children.Add(dataGrid);
        _monthContainer.Children.Add(sp);
    }

    private static int[] CalGridLocation(DateTime date)
    {
        var res = new int[2];
        var firstDayWeekNum = (int)new DateTime(date.Year, date.Month, 1).DayOfWeek;
        if (firstDayWeekNum == 0) firstDayWeekNum = 7;

        int col;
        if (firstDayWeekNum == 1)
            col = date.Day - 1;
        else
            col = date.Day + firstDayWeekNum - 2;

        var row = 0;
        if (col > 6)
        {
            row = col / 7;
            var dayWeekNum = (int)new DateTime(date.Year, date.Month, date.Day).DayOfWeek;
            if (dayWeekNum == 0) dayWeekNum = 7;
            col = dayWeekNum - 1;
        }

        res[0] = col;
        res[1] = row;
        return res;
    }

    private void OnItemPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var el = sender as Control;
        if (el == null) return;
        var clickData = (el as ChartsItemTypeMonth)?.Data;
        if (clickData == null) return;

        if (e.GetCurrentPoint(el).Properties.IsLeftButtonPressed)
        {
            OnItemClick?.Invoke(clickData, EventArgs.Empty);
            ClickCommand?.Execute(clickData);
        }
        if (e.GetCurrentPoint(el).Properties.IsRightButtonPressed && ItemMenu != null)
            ItemMenu.Tag = clickData;
    }
}
