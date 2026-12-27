using System.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using ShiJian.Client.Librarys;
using Xunit;

namespace ShiJian.Tests;

public class TypographyTests
{
    [AvaloniaFact]
    public void BuiltInFontFamily_ResolvesInterForDigitsAndNotoSansSCForChinese()
    {
        var fontFamily = AppTypography.ResolveFontFamily(AppTypography.PresetBuiltInModern);
        var typeface = new Typeface(fontFamily, FontStyle.Normal, FontWeight.SemiBold);

        using var layout = new TextLayout(
            "时见 1h37m · 65.6%",
            typeface,
            16,
            Brushes.White);

        Assert.True(layout.Width > 0);
        Assert.True(layout.Height > 0);

        var runs = layout.TextLines.SelectMany(l => l.TextRuns).ToList();
        Assert.NotEmpty(runs);

        // 验证英文/数字命中 Inter，中文命中 Noto Sans SC
        var hasInter = false;
        var hasNotoSc = false;
        foreach (var run in runs)
        {
            if (run is ShapedTextRun shaped)
            {
                var family = shaped.ShapedBuffer.GlyphTypeface.FamilyName;
                if (family.Contains("Inter")) hasInter = true;
                if (family.Contains("Noto Sans SC")) hasNotoSc = true;
            }
        }

        Assert.True(hasInter, $"Expected Inter for ASCII/digits, got runs: {string.Join(", ", runs.OfType<ShapedTextRun>().Select(r => r.ShapedBuffer.GlyphTypeface.FamilyName))}");
        Assert.True(hasNotoSc, $"Expected Noto Sans SC for Chinese, got runs: {string.Join(", ", runs.OfType<ShapedTextRun>().Select(r => r.ShapedBuffer.GlyphTypeface.FamilyName))}");
    }

    [AvaloniaFact]
    public void BuiltInFonts_MatchWeightsRegularMediumSemiBoldBold()
    {
        var fm = FontManager.Current;
        var inter = new FontFamily("fonts:ShiJian#Inter");
        var noto = new FontFamily("fonts:ShiJian#Noto Sans SC");

        Assert.True(fm.TryGetGlyphTypeface(new Typeface(inter, FontStyle.Normal, FontWeight.Normal), out var i400));
        Assert.True(fm.TryGetGlyphTypeface(new Typeface(inter, FontStyle.Normal, FontWeight.Medium), out var i500));
        Assert.True(fm.TryGetGlyphTypeface(new Typeface(inter, FontStyle.Normal, FontWeight.SemiBold), out var i600));
        Assert.True(fm.TryGetGlyphTypeface(new Typeface(inter, FontStyle.Normal, FontWeight.Bold), out var i700));
        Assert.Contains("Inter", i400!.FamilyName);
        Assert.Contains("Inter", i500!.FamilyName);
        Assert.Contains("Inter", i600!.FamilyName);
        Assert.Contains("Inter", i700!.FamilyName);

        Assert.True(fm.TryGetGlyphTypeface(new Typeface(noto, FontStyle.Normal, FontWeight.Normal), out var n400));
        Assert.True(fm.TryGetGlyphTypeface(new Typeface(noto, FontStyle.Normal, FontWeight.Medium), out var n500));
        Assert.True(fm.TryGetGlyphTypeface(new Typeface(noto, FontStyle.Normal, FontWeight.SemiBold), out var n600));
        Assert.Equal("Noto Sans SC", n400!.FamilyName);
        Assert.Equal("Noto Sans SC", n500!.FamilyName);
        Assert.Equal("Noto Sans SC", n600!.FamilyName);
        Assert.Equal(FontWeight.Normal, n400.Weight);
        Assert.Equal(FontWeight.Medium, n500.Weight);
        Assert.Equal(FontWeight.SemiBold, n600.Weight);
    }

    [AvaloniaFact]
    public void ApplyPreset_UpdatesResourceAndRaisesFontChanged()
    {
        var original = AppTypography.CurrentPreset;
        var raised = 0;
        void Handler() => raised++;
        AppTypography.FontChanged += Handler;
        try
        {
            AppTypography.ApplyPreset(AppTypography.PresetSystemDefault);
            Assert.Equal(AppTypography.PresetSystemDefault, AppTypography.CurrentPreset);
            Assert.Contains("Segoe UI", AppTypography.CurrentFontFamily.Name);
            Assert.True(raised >= 1);

            AppTypography.ApplyPreset(999);
            Assert.Equal(AppTypography.PresetBuiltInModern, AppTypography.CurrentPreset);
            Assert.Contains("Inter", AppTypography.CurrentFontFamily.Name);
        }
        finally
        {
            AppTypography.FontChanged -= Handler;
            AppTypography.ApplyPreset(original);
        }
    }

    [AvaloniaFact]
    public void DurationText_SplitsDurationIntoDigitsAndMutedUnits_AndFallsBackSafely()
    {
        var tb = new Avalonia.Controls.TextBlock { FontSize = 22 };
        Assert.True(ShiJian.Client.Controls.Base.DurationText.ApplyFormatted(tb, "10h55m", isCompact: false));
        Assert.NotNull(tb.Inlines);
        Assert.True(tb.Inlines!.Count >= 4);

        Assert.False(ShiJian.Client.Controls.Base.DurationText.ApplyFormatted(tb, "—", isCompact: true));
        Assert.Equal("—", tb.Text);

        // 回归：从回退文本 "—" 切换回真实时长时，必须清空 Text，避免渲染出 "—8h8m"
        Assert.True(ShiJian.Client.Controls.Base.DurationText.ApplyFormatted(tb, "8h8m", isCompact: false));
        Assert.True(string.IsNullOrEmpty(tb.Text));
        Assert.NotNull(tb.Inlines);
        Assert.True(tb.Inlines!.Count >= 4);

        Assert.False(ShiJian.Client.Controls.Base.DurationText.ApplyFormatted(tb, "活跃 7 天", isCompact: false));
        Assert.Equal("活跃 7 天", tb.Text);
    }
}
