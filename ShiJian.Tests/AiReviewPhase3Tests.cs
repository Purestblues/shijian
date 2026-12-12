using ShiJian.Client.Librarys;
using Xunit;

namespace ShiJian.Tests;

public sealed class AiReviewPhase3Tests
{
    [Fact]
    public void Parse_ExtractsFullStructuredDocumentWithChartsAndMetrics()
    {
        const string json = """
            分析结果如下：
            ```json
            {
              "schemaVersion": 1,
              "headline": "深耕核心研发，午后打断略增",
              "summary": "上午保持连续 95 分钟深度编程块，下午即时通讯切换频率高于近 7 日均值。",
              "rhythmTag": "深度专注",
              "highlights": [
                { "label": "专注指数", "value": "86", "delta": "+7分", "tone": "positive" },
                { "label": "切屏密度", "value": "19次/时", "delta": "偏高", "tone": "warning" }
              ],
              "insights": [
                {
                  "id": "i-1",
                  "title": "上午进入长专注区间",
                  "finding": "09:10 至 10:45 在编辑器内连续推进，未发生跨应用打断。",
                  "evidenceType": "focus",
                  "severity": "positive",
                  "chart": {
                    "kind": "bar",
                    "unit": "m",
                    "labels": ["上午", "下午", "晚间"],
                    "values": [120, 45, 30]
                  }
                }
              ],
              "recommendations": [
                "下午前两小时尝试关闭消息弹窗通知"
              ]
            }
            ```
            """;

        var parsed = AiInsightDocumentParser.Parse(json);

        Assert.NotNull(parsed);
        Assert.Equal("深耕核心研发，午后打断略增", parsed!.Headline);
        Assert.Equal("深度专注", parsed.RhythmTag);

        Assert.Equal(2, parsed.Highlights.Count);
        Assert.True(parsed.Highlights[0].IsPositive);
        Assert.True(parsed.Highlights[1].IsWarning);

        Assert.Single(parsed.Insights);
        var insight = parsed.Insights[0];
        Assert.Equal("专注深度", insight.EvidenceBadge);
        Assert.True(insight.HasChart);
        Assert.Equal(3, insight.ChartBars.Count);
        Assert.True(insight.ChartBars[0].IsHighlight);
        Assert.Equal("120m", insight.ChartBars[0].DisplayValue);
        Assert.True(insight.ChartBars[0].BarHeight > insight.ChartBars[1].BarHeight);

        Assert.Single(parsed.Recommendations);
    }

    [Fact]
    public void Parse_ReturnsNullOnInvalidOrEmptyJson()
    {
        Assert.Null(AiInsightDocumentParser.Parse(null));
        Assert.Null(AiInsightDocumentParser.Parse(""));
        Assert.Null(AiInsightDocumentParser.Parse("纯文本总结没有任何结构"));
        Assert.Null(AiInsightDocumentParser.Parse("{}"));
    }
}
