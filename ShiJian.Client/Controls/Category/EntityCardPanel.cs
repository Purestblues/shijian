using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ShiJian.Client.Behaviors;

namespace ShiJian.Client.Controls.Category;

public sealed class EntityCardPanel : VirtualizingPanel
{
    private const double MinimumWidth = 188;
    private const double RowHeight = 156 + 2 * 4;
    private readonly SortedDictionary<int, Control> _cards = new();
    private readonly Stack<Control> _pool = new();
    private int _columns = 1;
    private double _cardWidth = MinimumWidth;
    private Rect _viewport;
    private int? _initialRows = 1;
    private bool _framePending;

    public EntityCardPanel()
    {
        EffectiveViewportChanged += OnViewportChanged;
    }

    private void OnViewportChanged(object? sender, EffectiveViewportChangedEventArgs args)
    {
        var previous = CardRange(_viewport);
        _viewport = args.EffectiveViewport;
        if (previous != CardRange(_viewport))
            InvalidateMeasure();
    }

    private (int First, int Limit) CardRange(Rect viewport)
    {
        // 按滚动距离逐张预取和回收，行进入视口前已完整备齐。
        var first = (int)Math.Floor(viewport.Top / RowHeight * _columns) - _columns;
        var limit = (int)Math.Ceiling(viewport.Bottom / RowHeight * _columns) + _columns;
        return (Math.Max(0, first), Math.Min(Items.Count, limit));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : MinimumWidth;
        _columns = Math.Max(1, (int)(width / MinimumWidth));
        _cardWidth = width > 0 ? AdaptiveWrapBehavior.ComputeItemWidth(width, MinimumWidth) : MinimumWidth;
        var rows = (Items.Count + _columns - 1) / _columns;
        var (first, limit) = CardRange(_viewport);
        if (_viewport.Height > 0 && rows > 0 && _initialRows is { } budget)
        {
            if (_viewport.Top <= 0 && budget * _columns < limit && TopLevel.GetTopLevel(this) is { } root)
            {
                limit = budget * _columns;
                if (!_framePending)
                {
                    _framePending = true;
                    root.RequestAnimationFrame(ShowNextRow);
                }
            }
            else
            {
                _initialRows = null;
            }
        }

        foreach (var index in _cards.Keys.ToArray())
        {
            if (index < first || index >= limit)
                Recycle(index);
        }

        var size = new Size(_cardWidth, RowHeight);
        for (var index = first; index < limit; index++)
            Realize(index).Measure(size);

        return new Size(width, rows * RowHeight);
    }

    private void ShowNextRow(TimeSpan timestamp)
    {
        _framePending = false;
        if (_initialRows == null) return;
        _initialRows++;
        InvalidateMeasure();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (index, card) in _cards)
            card.Arrange(CardBounds(index));
        return finalSize;
    }

    private Rect CardBounds(int index) => new(
        index % _columns * _cardWidth, index / _columns * RowHeight, _cardWidth, RowHeight);

    private Control Realize(int index)
    {
        if (_cards.TryGetValue(index, out var existing)) return existing;

        var generator = ItemContainerGenerator!;
        var item = Items[index];
        generator.NeedsContainer(item, index, out var key);
        var card = _pool.TryPop(out var recycled) ? recycled : generator.CreateContainer(item, index, key);
        _cards.Add(index, card);
        if (recycled != null) card.IsVisible = true;
        generator.PrepareItemContainer(card, item, index);
        if (recycled == null) AddInternalChild(card);
        generator.ItemContainerPrepared(card, item, index);
        return card;
    }

    private void Recycle(int index)
    {
        var card = _cards[index];
        _cards.Remove(index);
        ItemContainerGenerator!.ClearItemContainer(card);
        // 保留已套用的模板，避免滚动换行时反复拆装整棵卡片子树。
        card.IsVisible = false;
        _pool.Push(card);
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs args)
    {
        foreach (var index in _cards.Keys.ToArray())
            Recycle(index);
        while (_pool.Count > items.Count)
            RemoveInternalChild(_pool.Pop());
        InvalidateMeasure();
    }

    protected override void OnItemsControlChanged(ItemsControl? oldValue)
    {
        _cards.Clear();
        _pool.Clear();
        _viewport = default;
        _initialRows = 1;
        InvalidateMeasure();
    }

    protected override IEnumerable<Control> GetRealizedContainers() => _cards.Values;

    protected override Control? ContainerFromIndex(int index) => _cards.GetValueOrDefault(index);

    protected override int IndexFromContainer(Control container)
    {
        foreach (var (index, card) in _cards)
            if (ReferenceEquals(container, card)) return index;
        return -1;
    }

    protected override Control? ScrollIntoView(int index)
    {
        if (index < 0 || index >= Items.Count || !IsEffectivelyVisible) return null;
        var card = Realize(index);
        var bounds = CardBounds(index);
        card.Measure(bounds.Size);
        card.Arrange(bounds);
        card.BringIntoView();
        return card;
    }

    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        var current = from is Control card ? IndexFromContainer(card) : -1;
        var target = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => Items.Count - 1,
            NavigationDirection.Up => current - _columns,
            NavigationDirection.Down => current + _columns,
            NavigationDirection.Previous or NavigationDirection.Left => current - 1,
            NavigationDirection.Next or NavigationDirection.Right => current + 1,
            _ => current
        };
        if (target == current) return null;
        if (wrap && target < 0) target = Items.Count - 1;
        if (wrap && target >= Items.Count) target = 0;
        return ScrollIntoView(target);
    }
}
