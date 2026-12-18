using System;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace ShiJian.Client.Controls.Converters;

/// <summary>
/// 将可选 Hex 字符串转换为 SolidColorBrush；空或无效时返回 UnsetValue，
/// 使控件保留继承的 Foreground（不影响普通图片或默认文本颜色）。
/// </summary>
public class OptionalHexToBrushConverter : IValueConverter
{
    public static readonly OptionalHexToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string hex && !string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var color))
            return new SolidColorBrush(color);

        return AvaloniaProperty.UnsetValue;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
