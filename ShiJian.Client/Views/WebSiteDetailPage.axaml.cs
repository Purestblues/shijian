using System;
using Avalonia.Controls;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class WebSiteDetailPage : UserControl
{
    public WebSiteDetailPage()
    {
        InitializeComponent();
        DataContext = ServiceLocator.GetRequiredService<WebSiteDetailPageViewModel>();
    }

    private void OnEntityColorSelected(object? sender, EventArgs e)
    {
        if (sender is ColorSelect select && DataContext is WebSiteDetailPageViewModel vm)
            _ = vm.ApplyCustomEntityColorAsync(select.Color);
    }
}