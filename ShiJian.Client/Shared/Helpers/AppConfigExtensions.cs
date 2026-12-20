using System;
using ShiJian.Client.Shared.Event;
using ShiJian.Client.Shared.Servicers.Interfaces;

namespace ShiJian.Client.Shared.Helpers;

public static class AppConfigExtensions
{
    public static IDisposable WhenChanged(this IAppConfig config, string path, Action handler)
    {
        EventHandler<ConfigChangedEventArgs> wrapper = (s, e) =>
        {
            if (e.HasChange(path))
                handler();
        };
        config.ConfigChanged += wrapper;
        return new DisposableAction(() => config.ConfigChanged -= wrapper);
    }

    public static IDisposable WhenLanguageChanged(this IAppConfig config, Action handler)
        => config.WhenChanged("General.Language", handler);

    public static IDisposable WhenAnyThemeRelatedChanged(this IAppConfig config, Action handler)
    {
        EventHandler<ConfigChangedEventArgs> wrapper = (s, e) =>
        {
            if (e.HasAnyChange("General.Theme", "General.ThemeColor", "General.WindowGradientScheme"))
                handler();
        };
        config.ConfigChanged += wrapper;
        return new DisposableAction(() => config.ConfigChanged -= wrapper);
    }

    public static IDisposable WhenShortcutsChanged(this IAppConfig config, Action handler)
    {
        EventHandler<ConfigChangedEventArgs> wrapper = (s, e) =>
        {
            if (e.HasAnyChange("Shortcut.Refresh", "Shortcut.Search", "Shortcut.NavigateBack"))
                handler();
        };
        config.ConfigChanged += wrapper;
        return new DisposableAction(() => config.ConfigChanged -= wrapper);
    }
}
