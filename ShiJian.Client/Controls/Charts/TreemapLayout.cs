using System;
using System.Collections.Generic;
using Avalonia;
using ShiJian.Client.Controls.Charts.Model;

namespace ShiJian.Client.Controls.Charts;

/// <summary>
/// Squarified Treemap 布局计算器：按数值比例 100% 铺满目标矩形，尽量让每个色块接近正方形。
/// </summary>
public static class TreemapLayout
{
    public static IReadOnlyList<TreemapRect> ComputeSquarified(IReadOnlyList<TreemapItem>? items, Rect bounds)
    {
        if (items == null || items.Count == 0 || bounds.Width <= 0 || bounds.Height <= 0)
            return [];

        var positive = new List<TreemapItem>(items.Count);
        var total = 0d;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item == null || item.Value <= 0 || double.IsNaN(item.Value) || double.IsInfinity(item.Value))
                continue;
            positive.Add(item);
            total += item.Value;
        }

        if (positive.Count == 0 || total <= 0) return [];

        positive.Sort((a, b) => b.Value.CompareTo(a.Value));

        var totalArea = bounds.Width * bounds.Height;
        var scaled = new List<(TreemapItem Item, double Area)>(positive.Count);
        foreach (var item in positive)
            scaled.Add((item, item.Value / total * totalArea));

        var result = new List<TreemapRect>(scaled.Count);
        var remaining = bounds;
        var row = new List<(TreemapItem Item, double Area)>();
        var idx = 0;

        while (idx < scaled.Count && remaining.Width > 0.01 && remaining.Height > 0.01)
        {
            var candidate = scaled[idx];
            var side = Math.Min(remaining.Width, remaining.Height);

            if (row.Count == 0)
            {
                row.Add(candidate);
                idx++;
                continue;
            }

            var currentWorst = WorstAspectRatio(row, side);
            row.Add(candidate);
            var nextWorst = WorstAspectRatio(row, side);

            if (nextWorst <= currentWorst)
            {
                idx++;
            }
            else
            {
                row.RemoveAt(row.Count - 1);
                remaining = LayoutRow(row, remaining, result);
                row.Clear();
            }
        }

        if (row.Count > 0 && remaining.Width > 0.01 && remaining.Height > 0.01)
            LayoutRow(row, remaining, result);

        return result;
    }

    private static double WorstAspectRatio(IReadOnlyList<(TreemapItem Item, double Area)> row, double side)
    {
        if (row.Count == 0 || side <= 0) return double.PositiveInfinity;

        var sum = 0d;
        var maxArea = 0d;
        var minArea = double.PositiveInfinity;

        for (var i = 0; i < row.Count; i++)
        {
            var area = row[i].Area;
            sum += area;
            if (area > maxArea) maxArea = area;
            if (area < minArea) minArea = area;
        }

        if (sum <= 0 || minArea <= 0) return double.PositiveInfinity;

        var s2 = side * side;
        var sum2 = sum * sum;
        return Math.Max(s2 * maxArea / sum2, sum2 / (s2 * minArea));
    }

    private static Rect LayoutRow(
        IReadOnlyList<(TreemapItem Item, double Area)> row,
        Rect box,
        List<TreemapRect> output)
    {
        var rowArea = 0d;
        for (var i = 0; i < row.Count; i++)
            rowArea += row[i].Area;

        if (rowArea <= 0) return box;

        var horizontalRow = box.Width < box.Height;
        if (horizontalRow)
        {
            var rowHeight = Math.Min(box.Height, rowArea / box.Width);
            if (rowHeight <= 0) return box;

            var cursorX = box.X;
            var rightEdge = box.Right;
            for (var i = 0; i < row.Count; i++)
            {
                var isLast = i == row.Count - 1;
                var w = isLast ? Math.Max(0, rightEdge - cursorX) : Math.Max(0, row[i].Area / rowHeight);
                output.Add(new TreemapRect(row[i].Item, new Rect(cursorX, box.Y, w, rowHeight)));
                cursorX += w;
            }

            return new Rect(box.X, box.Y + rowHeight, box.Width, Math.Max(0, box.Height - rowHeight));
        }
        else
        {
            var rowWidth = Math.Min(box.Width, rowArea / box.Height);
            if (rowWidth <= 0) return box;

            var cursorY = box.Y;
            var bottomEdge = box.Bottom;
            for (var i = 0; i < row.Count; i++)
            {
                var isLast = i == row.Count - 1;
                var h = isLast ? Math.Max(0, bottomEdge - cursorY) : Math.Max(0, row[i].Area / rowWidth);
                output.Add(new TreemapRect(row[i].Item, new Rect(box.X, cursorY, rowWidth, h)));
                cursorY += h;
            }

            return new Rect(box.X + rowWidth, box.Y, Math.Max(0, box.Width - rowWidth), box.Height);
        }
    }
}
