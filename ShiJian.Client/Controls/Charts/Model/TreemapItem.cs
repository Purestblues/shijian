using Avalonia;

namespace ShiJian.Client.Controls.Charts.Model;

public sealed class TreemapItem
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? CategoryName { get; init; }
    public double Value { get; init; }
    public string DurationText { get; init; } = string.Empty;
    public string ShareText { get; init; } = string.Empty;
    public string Color { get; init; } = "#527CE6";
    public bool IsOther { get; init; }
    public int CategoryId { get; init; }
    public object? Data { get; init; }
}

public readonly record struct TreemapRect(TreemapItem Item, Rect Bounds);
