using System;
using Avalonia.Controls;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class CategorySummaryPage : UserControl
{
    public CategorySummaryPage()
    {
        InitializeComponent();
        DataContext = ServiceLocator.GetService<CategorySummaryPageViewModel>();
    }

    private void OnCategoryColorSelected(object? sender, EventArgs e)
    {
        if (sender is ColorSelect select && DataContext is CategorySummaryPageViewModel vm)
            _ = vm.ApplyCategoryColorAsync(select.Color);
    }
}
