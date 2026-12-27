using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ShiJian.Client.Controls.Base;

/// <summary>
/// 时长“大数配轻单位”排印附加属性：
/// 将 <c>10h55m</c>、<c>193h55m</c>、<c>43m20s</c> 等纯时长字符串拆分为
/// 半粗主色数字 + 缩小常规字重次级墨色单位（h/m/s）+ 窄空格呼吸距，并强制启用 tabular-nums。
/// 非纯时长文本（如 <c>—</c> 或复合说明）会安全回退到普通 Text 赋值。
/// </summary>
public static partial class DurationText
{
    private static readonly Regex SegmentRegex = CreateSegmentRegex();

    private static readonly ConditionalWeakTableOrTracker AttachedTexts = new();

    public static readonly AttachedProperty<string?> ValueProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, string?>("Value", typeof(DurationText));

    public static readonly AttachedProperty<bool> IsCompactProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, bool>("IsCompact", typeof(DurationText), defaultValue: false);

    static DurationText()
    {
        ValueProperty.Changed.AddClassHandler<TextBlock>(OnValueOrCompactChanged);
        IsCompactProperty.Changed.AddClassHandler<TextBlock>(OnValueOrCompactChanged);
    }

    public static string? GetValue(TextBlock element) => element.GetValue(ValueProperty);
    public static void SetValue(TextBlock element, string? value) => element.SetValue(ValueProperty, value);

    public static bool GetIsCompact(TextBlock element) => element.GetValue(IsCompactProperty);
    public static void SetIsCompact(TextBlock element, bool value) => element.SetValue(IsCompactProperty, value);

    private static void OnValueOrCompactChanged(TextBlock tb, AvaloniaPropertyChangedEventArgs e)
    {
        AttachedTexts.Track(tb);
        ApplyFormatted(tb, GetValue(tb), GetIsCompact(tb));
    }

    /// <summary>
    /// 在指定 <see cref="TextBlock"/> 上应用分体时长排印。
    /// 若 <paramref name="raw"/> 不是纯时长字符串，则回退为普通 <see cref="TextBlock.Text"/>。
    /// </summary>
    public static bool ApplyFormatted(TextBlock tb, string? raw, bool isCompact = false)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            tb.Inlines?.Clear();
            tb.Text = string.Empty;
            return false;
        }

        if (!TryParseSegments(text, out var segments))
        {
            tb.Inlines?.Clear();
            tb.Text = text;
            return false;
        }

        tb.FontFeatures = FontFeatureCollection.Parse("tnum");

        var baseSize = tb.FontSize > 0 ? tb.FontSize : 14d;
        var unitRatio = isCompact ? 0.80d : 0.66d;
        var unitSize = Math.Max(10.5d, Math.Round(baseSize * unitRatio, 1));
        var unitBrush = ResolveMutedBrush(tb);
        var numWeight = tb.FontWeight == FontWeight.Bold ? FontWeight.Bold : FontWeight.SemiBold;

        var inlines = tb.Inlines ??= new InlineCollection();
        inlines.Clear();
        tb.Text = null;

        for (var i = 0; i < segments.Count; i++)
        {
            if (i > 0)
            {
                inlines.Add(new Run("\u200A")
                {
                    FontSize = unitSize
                });
            }

            var (digits, unit) = segments[i];
            inlines.Add(new Run(digits)
            {
                FontWeight = numWeight
            });
            inlines.Add(new Run("\u200A" + unit)
            {
                FontSize = unitSize,
                FontWeight = FontWeight.Normal,
                Foreground = unitBrush
            });
        }

        return true;
    }

    internal static bool TryParseSegments(string text, out List<(string Digits, string Unit)> segments)
    {
        segments = [];
        var matches = SegmentRegex.Matches(text);
        if (matches.Count == 0) return false;

        var pos = 0;
        foreach (Match m in matches)
        {
            var gap = text.AsSpan(pos, m.Index - pos);
            if (!gap.IsWhiteSpace()) return false;
            segments.Add((m.Groups[1].Value, m.Groups[2].Value));
            pos = m.Index + m.Length;
        }

        return text.AsSpan(pos).IsWhiteSpace() && segments.Count > 0;
    }

    private static IBrush ResolveMutedBrush(TextBlock tb)
    {
        if (tb.TryFindResource("SubTextBrush", out var res) && res is IBrush b)
            return b;
        if (Application.Current is { } app &&
            app.TryGetResource("SubTextBrush", app.ActualThemeVariant, out var appRes) &&
            appRes is IBrush ab)
            return ab;
        return new SolidColorBrush(Color.Parse("#566175"));
    }

    [GeneratedRegex(@"(\d+)([hms])", RegexOptions.CultureInvariant)]
    private static partial Regex CreateSegmentRegex();

    private sealed class ConditionalWeakTableOrTracker
    {
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, object> _tracked = new();

        public void Track(TextBlock tb)
        {
            if (_tracked.TryGetValue(tb, out _)) return;
            _tracked.Add(tb, new ThemeHook(tb));
        }
    }

    private sealed class ThemeHook
    {
        private readonly WeakReference<TextBlock> _weakTb;

        public ThemeHook(TextBlock tb)
        {
            _weakTb = new WeakReference<TextBlock>(tb);
            tb.AttachedToVisualTree += OnAttached;
            tb.DetachedFromVisualTree += OnDetached;
            if (tb.IsAttachedToVisualTree() && Application.Current != null)
            {
                Application.Current.ActualThemeVariantChanged += OnThemeChanged;
            }
        }

        private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            if (Application.Current != null)
            {
                Application.Current.ActualThemeVariantChanged -= OnThemeChanged;
                Application.Current.ActualThemeVariantChanged += OnThemeChanged;
            }
            Refresh();
        }

        private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            if (Application.Current != null)
                Application.Current.ActualThemeVariantChanged -= OnThemeChanged;
        }

        private void OnThemeChanged(object? sender, EventArgs e) =>
            Dispatcher.UIThread.Post(Refresh);

        private void Refresh()
        {
            if (_weakTb.TryGetTarget(out var tb))
            {
                var val = GetValue(tb);
                if (val != null)
                    ApplyFormatted(tb, val, GetIsCompact(tb));
            }
        }
    }
}
