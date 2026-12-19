using System;
using Avalonia.Media.Fonts;

namespace ShiJian.Client.Librarys;

/// <summary>
/// 内嵌开源字体集合（Inter + Noto Sans SC 子集 + SegoeFluentIcons 图标子集）。
/// 通过 <c>fonts:ShiJian#Inter</c> / <c>fonts:ShiJian#Noto Sans SC</c> 跨平台一致解析。
/// </summary>
public sealed class ShiJianFontCollection : EmbeddedFontCollection
{
    public static readonly Uri KeyUri = new("fonts:ShiJian", UriKind.Absolute);
    public static readonly Uri SourceUri = new("avares://ShiJian/Resources/Fonts", UriKind.Absolute);

    public ShiJianFontCollection()
        : base(KeyUri, SourceUri)
    {
    }
}
