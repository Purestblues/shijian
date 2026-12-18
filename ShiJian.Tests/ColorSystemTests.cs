using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media;
using ShiJian.Client.Controls.Base;
using ShiJian.Client.Librarys;
using ShiJian.Client.Librarys.Image;
using ShiJian.Client.Servicers.Instances;
using ShiJian.Client.Shared.Models.Entity;
using ShiJian.Client.ViewModels;
using Xunit;

namespace ShiJian.Tests;

public class ColorSystemTests
{
    private static byte[] MakeSolidPixelBuffer(int width, int height, byte r, byte g, byte b, byte a, bool isBgra = true, bool premul = false)
    {
        var stride = width * 4;
        var buf = new byte[stride * height];
        var pr = premul && a < 255 ? (byte)Math.Round(r * a / 255.0) : r;
        var pg = premul && a < 255 ? (byte)Math.Round(g * a / 255.0) : g;
        var pb = premul && a < 255 ? (byte)Math.Round(b * a / 255.0) : b;

        for (var i = 0; i < buf.Length; i += 4)
        {
            buf[i] = isBgra ? pb : pr;
            buf[i + 1] = pg;
            buf[i + 2] = isBgra ? pr : pb;
            buf[i + 3] = a;
        }
        return buf;
    }

    [Fact]
    public void IconColorExtractor_ExtractsBrandDominantColorAcrossPixelFormats()
    {
        // WeChat 绿 #07C160
        var bgra = MakeSolidPixelBuffer(32, 32, 7, 193, 96, 255, isBgra: true, premul: false);
        var rgba = MakeSolidPixelBuffer(32, 32, 7, 193, 96, 255, isBgra: false, premul: false);
        var premulBgra = MakeSolidPixelBuffer(32, 32, 7, 193, 96, 180, isBgra: true, premul: true);

        var hexBgra = IconColorExtractor.ExtractDominantHex(bgra, 32, 32, 128, isBgra: true, premul: false);
        var hexRgba = IconColorExtractor.ExtractDominantHex(rgba, 32, 32, 128, isBgra: false, premul: false);
        var hexPremul = IconColorExtractor.ExtractDominantHex(premulBgra, 32, 32, 128, isBgra: true, premul: true);

        Assert.Equal("#07C160", hexBgra);
        Assert.Equal("#07C160", hexRgba);
        Assert.Equal("#07C160", hexPremul);
    }

    [Fact]
    public void IconColorExtractor_ReturnsNullForMonochromeAndTransparentIcons()
    {
        var white = MakeSolidPixelBuffer(24, 24, 250, 250, 250, 255);
        var black = MakeSolidPixelBuffer(24, 24, 15, 15, 15, 255);
        var gray = MakeSolidPixelBuffer(24, 24, 128, 128, 128, 255);
        var transparent = MakeSolidPixelBuffer(24, 24, 200, 40, 40, 20);

        Assert.Null(IconColorExtractor.ExtractDominantHex(white, 24, 24, 96, isBgra: true, premul: false));
        Assert.Null(IconColorExtractor.ExtractDominantHex(black, 24, 24, 96, isBgra: true, premul: false));
        Assert.Null(IconColorExtractor.ExtractDominantHex(gray, 24, 24, 96, isBgra: true, premul: false));
        Assert.Null(IconColorExtractor.ExtractDominantHex(transparent, 24, 24, 96, isBgra: true, premul: false));
    }

    [Fact]
    public async Task EntityColorStore_PersistsOverridesAndRaisesEvents()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"shijian-color-store-{Guid.NewGuid():N}.json");
        try
        {
            var store = new EntityColorStore(tempFile);
            string? changedKey = null;
            string? changedVal = null;
            store.ColorChanged += (k, v) => { changedKey = k; changedVal = v; };

            await store.SetOverrideAsync("app:42", "#d97706");
            Assert.Equal("#D97706", store.GetOverride("app:42"));
            Assert.Equal("app:42", changedKey);
            Assert.Equal("#D97706", changedVal);

            // 重新从磁盘加载，验证持久化生效
            var reloaded = new EntityColorStore(tempFile);
            Assert.Equal("#D97706", reloaded.GetOverride("APP:42"));

            await reloaded.ClearOverrideAsync("app:42");
            Assert.Null(reloaded.GetOverride("app:42"));

            var reloadedAfterClear = new EntityColorStore(tempFile);
            Assert.Null(reloadedAfterClear.GetOverride("app:42"));
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    [Fact]
    public void EntityColorResolver_FollowsOverrideThenIconThenFallbackWithWcagContrast()
    {
        const string iconKey = "test-icons/sample-app.png";
        try
        {
            Imager.ClearDominantColorCache();
            Imager.SetDominantColorForTest(iconKey, "#07C160");

            // 1. 仅有图标主色：优先命中 IconExtracted
            var iconResolved = EntityColorResolver.ResolveEntityColorDetailed("app:10", "Sample", iconKey, isDark: false);
            Assert.Equal(EntityColorSource.IconExtracted, iconResolved.Source);
            Assert.Equal("#07C160", iconResolved.RawHex);

            // 2. 存在手动覆盖：覆盖优先级最高
            var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["app:10"] = "#FFFFEE"
            };
            var overrideResolved = EntityColorResolver.ResolveEntityColorDetailed("app:10", "Sample", iconKey, isDark: false, explicitOverrides: overrides);
            Assert.Equal(EntityColorSource.ManualOverride, overrideResolved.Source);
            var calibratedLight = Color.Parse(overrideResolved.Hex);
            Assert.True(ChartColorHelper.ContrastRatio(calibratedLight, Color.Parse("#ECEFF4")) >= ChartColorHelper.TargetContrast - 0.05);

            // 3. 无图标主色：走确定性 FNV-1a 回退色板且同名同色
            var fb1 = EntityColorResolver.ResolveEntityColorDetailed("app:999", "Unknown", "missing.png", isDark: true);
            var fb2 = EntityColorResolver.ResolveEntityColorDetailed("app:999", "Unknown", "missing.png", isDark: true);
            Assert.Equal(EntityColorSource.StableFallback, fb1.Source);
            Assert.Equal(fb1.Hex, fb2.Hex);
            Assert.True(ChartColorHelper.ContrastRatio(Color.Parse(fb1.Hex), Color.Parse("#181A20")) >= ChartColorHelper.TargetContrast - 0.05);
        }
        finally
        {
            Imager.ClearDominantColorCache();
        }
    }

    [Fact]
    public void Stage1_And_Stage2_BreakdownAndRankingMetadataArePopulated()
    {
        Assert.True(CategoryIconCatalog.IsSvgIcon("svg:code"));
        Assert.Equal(CategoryIconCatalog.UncategorizedIconKey, CategoryIconCatalog.ResolveKey("avares://Taix/Resources/Icons/tai.ico"));
        Assert.False(CategoryIconCatalog.IsSvgIcon("C:/custom/icon.png"));
        Assert.False(CategoryIconCatalog.IsSvgIcon(null));

        var visualMap = new Dictionary<int, ChartDataMapper.CategoryVisualInfo>
        {
            [1] = new("开发", "svg:code", "#527CE6", false)
        };
        var curHours = new EntityHoursModel
        {
            BucketCount = 1,
            Rows =
            [
                new EntityHoursRow
                {
                    Key = "app:1",
                    Kind = "app",
                    Name = "VS Code",
                    CategoryId = 1,
                    CategoryName = "开发",
                    Values = [1800]
                }
            ]
        };

        var breakdown = ChartPageViewModel.BuildCategoryBreakdown(curHours, null, visualMap, "未分类", "昨日", "新增");
        Assert.Single(breakdown);
        Assert.Equal("svg:code", breakdown[0].Icon);

        var curList = new EntityListModel
        {
            Rows =
            [
                new EntityModel
                {
                    Key = "app:1",
                    Kind = "app",
                    Name = "VS Code",
                    Seconds = 1800,
                    CategoryId = 1,
                    CategoryName = "开发",
                    CategoryColor = "#527CE6"
                }
            ]
        };

        var ranking = ChartPageViewModel.BuildRankingRows(curList, null, 0, 8, "新增", isDark: false);
        Assert.Single(ranking);
        Assert.StartsWith("#", ranking[0].BarColor);
        Assert.True(Color.TryParse(ranking[0].BarColor, out _));
        Assert.True((bool)CategoryTagBadge.UseTintedIconProperty.GetMetadata(typeof(CategoryTagBadge)).DefaultValue!);
    }
}
