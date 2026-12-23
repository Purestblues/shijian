using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class ChartPage : UserControl
{
    private Control? _pressedStatCard;

    public ChartPage()
    {
        InitializeComponent();
        DataContext = ServiceLocator.GetRequiredService<ChartPageViewModel>();
    }

    private void OnClickableStatCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control card && e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            _pressedStatCard = card;
        else
            _pressedStatCard = null;
    }

    private void OnClickableStatCardPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var pressed = _pressedStatCard;
        _pressedStatCard = null;
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if (!ReferenceEquals(pressed, sender)) return;
        if (sender is Control { Tag: string filter } card &&
            new Rect(card.Bounds.Size).Contains(e.GetPosition(card)) &&
            DataContext is ChartPageViewModel vm)
            vm.OpenRankingCommand.Execute(filter);
    }
}
