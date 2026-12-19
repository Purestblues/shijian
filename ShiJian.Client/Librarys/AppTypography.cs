using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;

namespace ShiJian.Client.Librarys;

/// <summary>
/// 全站字体预设与自绘图表字体中枢。
/// 修改 <see cref="ApplyPreset"/> 后会同步更新 <c>AppFontFamily</c> 资源并广播 <see cref="FontChanged"/>。
/// </summary>
public static class AppTypography
{
    public const int PresetBuiltInModern = 0;
    public const int PresetSystemDefault = 1;
    public const int PresetLocalModernFirst = 2;

    public const string BuiltInModernFamilyString =
        "fonts:ShiJian#Inter, fonts:ShiJian#Noto Sans SC, PingFang SC, Microsoft YaHei UI, sans-serif";

    public const string SystemDefaultFamilyString =
        "Segoe UI Variable Text, Segoe UI, PingFang SC, Microsoft YaHei UI, sans-serif";

    public const string LocalModernFirstFamilyString =
        "MiSans, HarmonyOS Sans SC, PingFang SC, fonts:ShiJian#Inter, fonts:ShiJian#Noto Sans SC, Microsoft YaHei UI, sans-serif";

    private static int _currentPreset = PresetBuiltInModern;
    private static FontFamily _currentFontFamily = new(BuiltInModernFamilyString);

    public static int CurrentPreset => _currentPreset;

    public static FontFamily CurrentFontFamily => _currentFontFamily;

    public static event Action? FontChanged;

    public static int NormalizePreset(int preset) =>
        preset is >= PresetBuiltInModern and <= PresetLocalModernFirst
            ? preset
            : PresetBuiltInModern;

    public static string ResolveFamilyString(int preset) => NormalizePreset(preset) switch
    {
        PresetSystemDefault => SystemDefaultFamilyString,
        PresetLocalModernFirst => LocalModernFirstFamilyString,
        _ => BuiltInModernFamilyString
    };

    public static FontFamily ResolveFontFamily(int preset) => new(ResolveFamilyString(preset));

    public static void ApplyPreset(int preset, bool notifyEvenIfSame = false)
    {
        var normalized = NormalizePreset(preset);
        var changed = _currentPreset != normalized;
        var fontFamily = ResolveFontFamily(normalized);

        _currentPreset = normalized;
        _currentFontFamily = fontFamily;

        void UpdateResource()
        {
            if (Application.Current?.Resources != null)
            {
                Application.Current.Resources["AppFontFamily"] = fontFamily;
            }
            if (changed || notifyEvenIfSame)
            {
                FontChanged?.Invoke();
            }
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            UpdateResource();
        }
        else
        {
            Dispatcher.UIThread.InvokeAsync(UpdateResource);
        }
    }
}
