using System;
using Avalonia.Controls;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class DetailPage : UserControl
{
    public DetailPage()
    {
        InitializeComponent();
        DataContext = ServiceLocator.GetService<DetailPageViewModel>();
    }

    private void OnEntityColorSelected(object? sender, EventArgs e)
    {
        if (sender is ColorSelect select && DataContext is DetailPageViewModel vm)
            _ = vm.ApplyCustomEntityColorAsync(select.Color);
    }
}