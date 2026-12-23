using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ShiJian.Client.Controls.Select;

public class Select : TemplatedControl
{
    public static readonly StyledProperty<bool> IsShowIconProperty =
        AvaloniaProperty.Register<Select, bool>(nameof(IsShowIcon));

    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<Select, bool>(nameof(IsOpen));

    public static readonly DirectProperty<Select, List<SelectItemModel>> OptionsProperty =
        AvaloniaProperty.RegisterDirect<Select, List<SelectItemModel>>(
            nameof(Options),
            o => o.Options,
            (o, v) => o.Options = v ?? new List<SelectItemModel>());

    public static readonly StyledProperty<SelectItemModel> SelectedItemProperty =
        AvaloniaProperty.Register<Select, SelectItemModel>(nameof(SelectedItem));


    private List<SelectItemModel> _options = new();

    private StackPanel? _optionsContainer;
    private Popup? _popup;
    private Border? _popupBorder;
    private Option? _pressedOption;
    private int _highlightedIndex = -1;
    private bool _pressedTrigger;
    private long _lastLightDismissTicks;
    private bool _closingExplicitly;

    public Select()
    {
        PointerPressed += OnPointerPressed;
        PointerReleased += OnSelectPointerReleased;
        PointerCaptureLost += OnSelectPointerCaptureLost;
    }

    public bool IsShowIcon
    {
        get => GetValue(IsShowIconProperty);
        set => SetValue(IsShowIconProperty, value);
    }

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public List<SelectItemModel> Options
    {
        get => _options;
        set => SetAndRaise(OptionsProperty, ref _options, value);
    }

    public SelectItemModel SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Select);


    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Sender is not Select control) return;
        if (change.Property == OptionsProperty && change.OldValue != change.NewValue)
            control.RenderOptions();
        if (change.Property == SelectedItemProperty && change.NewValue != change.OldValue)
            control.OnSelectedItemChange();
        if (change.Property == IsOpenProperty)
        {
            if (control.IsOpen)
            {
                control.SyncHighlightedIndexToSelection();
            }
            else
            {
                control._pressedOption = null;
                control._highlightedIndex = -1;
            }
        }
    }

    public event EventHandler? OnSelectedItemChanged;

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        PointerPressed -= OnPointerPressed;
        PointerReleased -= OnSelectPointerReleased;
        PointerCaptureLost -= OnSelectPointerCaptureLost;
        DetachPopupHandlers();
        ClearOptions();
    }

    private void DetachPopupHandlers()
    {
        if (_popup != null)
        {
            _popup.Closed -= OnPopupClosed;
            _popup = null;
        }
        if (_popupBorder != null)
        {
            _popupBorder.PointerPressed -= OnPopupBorderPointerPressed;
            _popupBorder.PointerReleased -= OnPopupBorderPointerReleased;
            _popupBorder = null;
        }
    }

    private void ClearOptions()
    {
        _pressedOption = null;
        if (_optionsContainer?.Children == null) return;
        foreach (var child in _optionsContainer.Children)
        {
            if (child is Option option)
            {
                option.PointerPressed -= OnOptionPointerPressed;
                option.PointerReleased -= OnOptionPointerReleased;
                option.PointerCaptureLost -= OnOptionPointerCaptureLost;
            }
        }
        _optionsContainer.Children.Clear();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _pressedTrigger = true;

        // IsLightDismissEnabled="True" 会在同一个按压周期内先把 Popup 关掉，
        // 若不抑制刚关闭窗口期，直接 IsOpen = !IsOpen 会把刚关上的下拉框立刻又弹开。
        if (!IsOpen && _lastLightDismissTicks > 0 &&
            Environment.TickCount64 - _lastLightDismissTicks < 180)
        {
            _lastLightDismissTicks = 0;
            e.Handled = true;
            return;
        }

        Focus();
        IsOpen = !IsOpen;
        e.Handled = true;
    }

    private void OnSelectPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressedTrigger) return;
        _pressedTrigger = false;
        if (e.InitialPressMouseButton == MouseButton.Left)
            e.Handled = true;
    }

    private void OnSelectPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _pressedTrigger = false;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        DetachPopupHandlers();
        _popup = e.NameScope.Find<Popup>("PART_Popup");
        if (_popup != null)
            _popup.Closed += OnPopupClosed;
        _popupBorder = e.NameScope.Find<Border>("PART_PopupBorder");
        if (_popupBorder != null)
        {
            _popupBorder.PointerPressed += OnPopupBorderPointerPressed;
            _popupBorder.PointerReleased += OnPopupBorderPointerReleased;
        }
        ClearOptions();
        _optionsContainer = e.NameScope.Find<StackPanel>("OptionsContainer");
        RenderOptions();
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        _pressedOption = null;
        if (!_closingExplicitly)
            _lastLightDismissTicks = Environment.TickCount64;
    }

    private void OnPopupBorderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnPopupBorderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _pressedOption = null;
        e.Handled = true;
    }

    public void RenderOptions()
    {
        if (_optionsContainer == null || Options == null) return;

        ClearOptions();

        foreach (var item in Options)
        {
            var option = new Option
            {
                Value = item,
                IsShowIcon = IsShowIcon,
                AutoToggleOnPress = false,
                IsChecked = SelectedItem?.Name == item.Name
            };
            option.PointerPressed += OnOptionPointerPressed;
            option.PointerReleased += OnOptionPointerReleased;
            option.PointerCaptureLost += OnOptionPointerCaptureLost;
            _optionsContainer.Children.Add(option);
        }
    }

    private void OnOptionPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Option option) return;
        if (!e.GetCurrentPoint(option).Properties.IsLeftButtonPressed) return;
        _pressedOption = option;
        e.Handled = true;
    }

    private void OnOptionPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        e.Handled = true;
        var pressed = _pressedOption;
        _pressedOption = null;

        if (sender is not Option option) return;
        if (!ReferenceEquals(pressed, option)) return;
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if (!new Rect(option.Bounds.Size).Contains(e.GetPosition(option))) return;

        CommitSelection(option.Value);
    }

    private void OnOptionPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (ReferenceEquals(_pressedOption, sender))
            _pressedOption = null;
    }

    private void CommitSelection(SelectItemModel? value)
    {
        if (value == null) return;
        _closingExplicitly = true;
        try
        {
            SelectedItem = value;
            OnSelectedItemChange();
            OnSelectedItemChanged?.Invoke(this, EventArgs.Empty);
            IsOpen = false;
        }
        finally
        {
            _closingExplicitly = false;
        }
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;

        if (!IsOpen)
        {
            if (e.Key is Key.Enter or Key.Space or Key.Down or Key.Up)
            {
                IsOpen = true;
                SyncHighlightedIndexToSelection();
                e.Handled = true;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                MoveHighlight(1);
                e.Handled = true;
                break;
            case Key.Up:
                MoveHighlight(-1);
                e.Handled = true;
                break;
            case Key.Enter:
            case Key.Space:
                if (_options != null && _options.Count > 0)
                {
                    var index = _highlightedIndex >= 0 && _highlightedIndex < _options.Count
                        ? _highlightedIndex
                        : Math.Max(0, GetSelectedIndex());
                    CommitSelection(_options[index]);
                }
                else
                {
                    CloseExplicitly();
                }
                e.Handled = true;
                break;
            case Key.Escape:
                CloseExplicitly();
                e.Handled = true;
                break;
        }
    }

    private void CloseExplicitly()
    {
        _closingExplicitly = true;
        try
        {
            IsOpen = false;
        }
        finally
        {
            _closingExplicitly = false;
        }
        Focus();
    }

    private int GetSelectedIndex()
    {
        if (_options == null || SelectedItem == null) return -1;
        for (var i = 0; i < _options.Count; i++)
        {
            if (_options[i].Name == SelectedItem.Name) return i;
        }
        return -1;
    }

    private void SyncHighlightedIndexToSelection()
    {
        if (_options == null || _options.Count == 0)
        {
            _highlightedIndex = -1;
            return;
        }
        var selectedIdx = GetSelectedIndex();
        _highlightedIndex = selectedIdx >= 0 ? selectedIdx : 0;
        UpdateHighlightedVisual();
    }

    private void MoveHighlight(int delta)
    {
        if (_options == null || _options.Count == 0) return;
        var current = _highlightedIndex >= 0 ? _highlightedIndex : Math.Max(0, GetSelectedIndex());
        _highlightedIndex = (current + delta + _options.Count) % _options.Count;
        UpdateHighlightedVisual();
    }

    private void UpdateHighlightedVisual()
    {
        if (_optionsContainer == null) return;
        for (var i = 0; i < _optionsContainer.Children.Count; i++)
        {
            if (_optionsContainer.Children[i] is Option option)
                option.IsChecked = i == _highlightedIndex;
        }
    }

    private void OnSelectedItemChange()
    {
        if (_optionsContainer == null || SelectedItem == null) return;
        foreach (Option option in _optionsContainer.Children) option.IsChecked = SelectedItem.Name == option.Value.Name;
    }
}