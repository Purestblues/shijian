namespace ShiJian.Client.Models;

/// <summary>
/// 「应用」页按行虚拟化包装模型：每行承载 1 张（窄窗）或 2 张（宽窗）档案卡片。
/// </summary>
public sealed class AppsLibraryRow
{
    public required AppsLibraryItem Left { get; init; }

    public AppsLibraryItem? Right { get; init; }

    public bool IsTwoColumn { get; init; }

    public bool HasRight => Right != null;

    public int LeftColumnSpan => IsTwoColumn ? 1 : 2;
}
