using System;
using System.IO;

namespace ShiJian.Client.Shared.Librarys;

/// <summary>
/// 文件操作帮助类
/// </summary>
public class FileHelper
{
    public static string GetIconsDirectory()
    {
#if MACOS
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, "Library", "Application Support", "ShiJian");
#else
        return AppContext.BaseDirectory;
#endif
    }
}