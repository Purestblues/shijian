using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ShiJian.Client.Controls.List;

public class BaseList : TemplatedControl
{
    public static readonly DirectProperty<BaseList, ObservableCollection<string>> ItemsProperty =
        AvaloniaProperty.RegisterDirect<BaseList, ObservableCollection<string>>(
            nameof(Items),
            o => o.Items,
            (o, v) => o.Items = v);

    public static readonly DirectProperty<BaseList, string?> SelectedItemProperty =
        AvaloniaProperty.RegisterDirect<BaseList, string?>(
            nameof(SelectedItem),
            o => o.SelectedItem,
            (o, v) => o.SelectedItem = v);

    private readonly List<BaseListItem> ItemsMap = new();
    private ObservableCollection<string> _items = new();

    private string? _selectedItem;

    private StackPanel? Container;
    private ScrollViewer ScrollViewer = null!;

    public BaseList()
    {
        AddCollectionChangedHandler();
    }

    public ObservableCollection<string> Items
    {
        get => _items;
        set => SetAndRaise(ItemsProperty, ref _items, value ?? new ObservableCollection<string>());
    }

    public string? SelectedItem
    {
        get => _selectedItem;
        set => SetAndRaise(SelectedItemProperty, ref _selectedItem, value);
    }

    protected override Type StyleKeyOverride => typeof(BaseList);

    /// <summary>
    /// 选择项更改后发生
    /// </summary>
    public event EventHandler? SelectedItemChanged;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsProperty)
        {
            var (oldVal, _) = change.GetOldAndNewValue<ObservableCollection<string>>();
            if (oldVal != null) oldVal.CollectionChanged -= Items_CollectionChanged;
            Render();
            AddCollectionChangedHandler();
        }
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        AddCollectionChangedHandler();
        Render();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        UnsubscribeEvents();
        Items.CollectionChanged -= Items_CollectionChanged;
    }

    public void UnsubscribeEvents()
    {
        foreach (var item in ItemsMap)
        {
            item.PointerPressed -= ItemClick;
            item.Loaded -= HandleLoaded;
        }

        ItemsMap.Clear();
        Container?.Children.Clear();
    }

    private void AddCollectionChangedHandler()
    {
        Items.CollectionChanged -= Items_CollectionChanged;
        Items.CollectionChanged += Items_CollectionChanged;
    }

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                foreach (string item in e.NewItems!) AddItem(item);
                break;
            case NotifyCollectionChangedAction.Remove:
                foreach (string item in e.OldItems!) RemoveItem(item);
                break;
            case NotifyCollectionChangedAction.Reset:
                UnsubscribeEvents();
                break;
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        Container = e.NameScope.Get<StackPanel>("Container");
        ScrollViewer = e.NameScope.Get<ScrollViewer>("ScrollViewer");
        Render();
    }

    private void Render()
    {
        if (Container == null) return;
        UnsubscribeEvents();
        foreach (var item in Items) AddItem(item);
    }

    private void AddItem(string item)
    {
        if (Container == null) return;
        var itemControl = new BaseListItem();
        itemControl.Text = item;
        itemControl.PointerPressed += ItemClick;

        if (SelectedItem == item)
        {
            itemControl.IsSelected = true;

            itemControl.Loaded += HandleLoaded;
        }

        ItemsMap.Add(itemControl);
        Container.Children.Add(itemControl);
    }

    private void HandleLoaded(object? sender, RoutedEventArgs e)
    {
        var control = sender as BaseListItem;
        if (control != null)
        {
            var pointInScrollViewer = control.TranslatePoint(new Point(0, 0), ScrollViewer);
            if (pointInScrollViewer.HasValue)
                ScrollViewer.Offset = new Vector(ScrollViewer.Offset.X, pointInScrollViewer.Value.Y);
        }
    }

    private void RemoveItem(string item)
    {
        if (Container == null) return;
        var control = ItemsMap.FirstOrDefault(m => m.Text == item);
        if (control == null) return;
        control.PointerPressed -= ItemClick;
        control.Loaded -= HandleLoaded;
        ItemsMap.Remove(control);
        Container.Children.Remove(control);
    }

    private void ItemClick(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not BaseListItem item) return;
        ClearSelectedItems();
        item.IsSelected = true;
        SelectedItem = item.Text;
        SelectedItemChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ClearSelectedItems()
    {
        foreach (var item in ItemsMap) item.IsSelected = false;
    }
}
