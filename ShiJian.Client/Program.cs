using System;
using Avalonia;
using ShiJian.Client.Librarys;

namespace ShiJian.Client;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    internal static Win32PlatformOptions CreateWin32PlatformOptions() => new()
    {
        // 必须优先使用支持每像素透明的合成模式（WinUIComposition / DirectComposition）。
        // LowLatencyDxgiSwapChain 不支持透明通道，会导致独立 Popup HWND（下拉菜单、右键菜单、ToolTip 等）
        // 的阴影留白与圆角外区域渲染成纯黑框。
        CompositionMode =
        [
            Win32CompositionMode.WinUIComposition,
            Win32CompositionMode.DirectComposition,
            Win32CompositionMode.RedirectionSurface
        ]
    };

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(CreateWin32PlatformOptions())
            .ConfigureFonts(fontManager =>
            {
                fontManager.AddFontCollection(new ShiJianFontCollection());
            })
            // macOS 弹层默认是独立 NSPanel，选完下拉窗口会挪动且悬浮全部失效；
            // 改成在窗口内渲染弹层绕开。此选项只有 macOS 后端会读，Windows 不受影响
            .With(new AvaloniaNativePlatformOptions { OverlayPopups = true });

#if DEBUG
        // AvaloniaUI.DiagnosticsSupport 2.2.3 的样式里用了嵌套选择器（^），
        // 与 Avalonia 12.1.1 一起会抛 "Nesting selector ... cannot determine parent selector"，
        // 启动即弹错误框、主界面空白。默认不挂，需要时用环境变量 SHIJIAN_DEVTOOLS=1 打开。
        if (Environment.GetEnvironmentVariable("SHIJIAN_DEVTOOLS") == "1")
        {
            builder.WithDeveloperTools();
        }
#endif
        return builder;
    }
}
