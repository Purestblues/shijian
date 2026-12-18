using Avalonia.Controls;
using Avalonia.Input;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class ChartPage : UserControl
{
    public ChartPage()
    {
        InitializeComponent();
        DataContext = ServiceLocator.GetRequiredService<ChartPageViewModel>();
    }

    private void OnClickableStatCardPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if (sender is Control { Tag: string filter } && DataContext is ChartPageViewModel vm)
            vm.OpenRankingCommand.Execute(filter);
    }
}
