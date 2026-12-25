using System;
using System.IO;

namespace ShiJian.Client.Librarys;

public static class BrowserExtensionLocator
{
    public const string ChromeExtensionRelativePath = "browser-extension/chrome";
    public const string FirefoxSignedXpiRelativePath = "browser-extension/firefox/shijian-web-sentry.xpi";

    public static string ResolveChromeExtensionDirectory(string? baseDirectory = null)
    {
        var baseDir = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : baseDirectory;

        var packaged = Path.Combine(baseDir, "browser-extension", "chrome");
        if (Directory.Exists(packaged))
        {
            return Path.GetFullPath(packaged);
        }

        // 开发环境兜底：向上查找仓库根目录的 shijian-browser-extension/dist/chrome
        var cursor = new DirectoryInfo(baseDir);
        for (var i = 0; i < 6 && cursor != null; i++)
        {
            var devDist = Path.Combine(cursor.FullName, "shijian-browser-extension", "dist", "chrome");
            if (File.Exists(Path.Combine(devDist, "manifest.json")))
            {
                return Path.GetFullPath(devDist);
            }
            cursor = cursor.Parent;
        }

        return Path.GetFullPath(packaged);
    }

    public static bool HasChromeExtensionDirectory(string? baseDirectory = null)
    {
        var dir = ResolveChromeExtensionDirectory(baseDirectory);
        return File.Exists(Path.Combine(dir, "manifest.json"));
    }

    public static bool HasSignedFirefoxExtension(string? baseDirectory = null)
    {
        var baseDir = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : baseDirectory;
        var xpi = Path.Combine(baseDir, "browser-extension", "firefox", "shijian-web-sentry.xpi");
        return File.Exists(xpi);
    }
}
