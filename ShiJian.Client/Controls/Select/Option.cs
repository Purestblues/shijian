using System;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ShiJian.Client.Controls.Select;

public class Option : TemplatedControl
{
    public static readonly StyledProperty<bool> IsShowIconProperty =
        AvaloniaProperty.Register<Option, bool>(nameof(IsShowIcon));

    public static readonly StyledProperty<bool> IsCheckedProperty =
        AvaloniaProperty.Register<Option, bool>(nameof(IsChecked));

    public static readonly StyledProperty<SelectItemModel> ValueProperty =
        AvaloniaProperty.Register<Option, SelectItemModel>(nameof(Value));

    public static readonly StyledProperty<bool> AutoToggleOnPressProperty =
        AvaloniaProperty.Register<Option, bool>(nameof(AutoToggleOnPress), true);

    public Option()
    {
        PointerPressed += OnPointerPressed;
    }

    public bool IsShowIcon
    {
        get => GetValue(IsShowIconProperty);
        set => SetValue(IsShowIconProperty, value);
    }

    public bool IsChecked
    {
        get => GetValue(IsCheckedProperty);
        set => SetValue(IsCheckedProperty, value);
    }

    public SelectItemModel Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool AutoToggleOnPress
    {
        get => GetValue(AutoToggleOnPressProperty);
        set => SetValue(AutoToggleOnPressProperty, value);
    }


    protected override Type StyleKeyOverride => typeof(Option);

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        PointerPressed -= OnPointerPressed;
    }

    protected virtual void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!AutoToggleOnPress) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        IsChecked = !IsChecked;
    }
}