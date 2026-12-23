using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ShiJian.Client.Controls;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.Librarys;
using ShiJian.Client.Models;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class AppsPage : TPage
{
    private AppsPageViewModel? _vm;
    private ContextMenu? _cardMenu;
    private Control? _pressedCard;

    public AppsPage()
    {
        InitializeComponent();
        _vm = ServiceLocator.GetRequiredService<AppsPageViewModel>();
        DataContext = _vm;
        _vm.FilterResetRequested += OnFilterResetRequested;

        SizeChanged += OnPageSizeChanged;
    }

    private void OnFilterResetRequested()
    {
        if (AppsListBox?.FindDescendantOfType<ScrollViewer>() is not { } sv) return;
        SmoothScroll.CancelAnimation(sv);
        sv.Offset = Vector.Zero;
    }

    private void OnPageSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (_vm == null) return;
        _vm.Columns = Bounds.Width >= 860 ? 2 : 1;
    }

    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control card && e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            _pressedCard = card;
        else
            _pressedCard = null;
    }

    private void OnCardPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var pressed = _pressedCard;
        _pressedCard = null;
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if (!ReferenceEquals(pressed, sender)) return;
        if (_vm == null || sender is not Control { DataContext: AppsLibraryItem item } card) return;
        if (!new Rect(card.Bounds.Size).Contains(e.GetPosition(card))) return;
        if (_vm.OpenDetailCommand.CanExecute(item))
        {
            _vm.OpenDetailCommand.Execute(item);
        }
    }

    private void OnCardContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        if (_vm == null || sender is not Control control || control.DataContext is not AppsLibraryItem item)
            return;

        _cardMenu?.Close();
        var menu = new ContextMenu();

        var viewItem = new MenuItem { Header = ResourceStrings.View };
        viewItem.Click += (_, _) =>
        {
            if (_vm.OpenDetailCommand.CanExecute(item))
                _vm.OpenDetailCommand.Execute(item);
        };
        menu.Items.Add(viewItem);

        if (_vm.Categories.Count > 0)
        {
            var catRoot = new MenuItem { Header = ResourceStrings.SetCategory };
            foreach (var cat in _vm.Categories)
            {
                var catName = cat.Name ?? ResourceStrings.SystemCategoryUncategorized;
                var catOption = new MenuItem
                {
                    Header = CategoryIndicator.CreateMenuHeader(catName, cat.IconFile, cat.Color),
                    ToggleType = MenuItemToggleType.Radio,
                    IsChecked = cat.ID == item.CategoryId
                };
                AutomationProperties.SetName(catOption, catName);
                var captured = cat;
                catOption.Click += (_, _) => _ = _vm.AssignCategoryAsync(item, captured);
                catRoot.Items.Add(catOption);
            }
            menu.Items.Add(catRoot);
        }

        _cardMenu = menu;
        menu.Open(control);
    }

    protected override void OnUnloaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        if (_vm != null)
            _vm.FilterResetRequested -= OnFilterResetRequested;
        _cardMenu?.Close();
        _cardMenu = null;
        SizeChanged -= OnPageSizeChanged;
    }
}
