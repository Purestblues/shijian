using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using ShiJian.Client.Models;

namespace ShiJian.Client.Librarys;

/// <summary>
/// 将 AI 产出的结构化 JSON 安全解析为原生图文视图模型（零反射，NativeAOT 兼容）。
/// </summary>
public static class AiInsightDocumentParser
{
    public static ParsedAiInsightDocument? Parse(string? contentJson)
    {
        var json = AiInsightPromptBuilder.ExtractJsonObject(contentJson);
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            var headline = ReadString(root, "headline");
            var summary = ReadString(root, "summary");
            var rhythmTag = ReadString(root, "rhythmTag");

            var highlights = ParseHighlights(root);
            var insights = ParseInsights(root);
            var recommendations = ParseRecommendations(root);

            if (string.IsNullOrWhiteSpace(headline) &&
                string.IsNullOrWhiteSpace(summary) &&
                insights.Count == 0)
            {
                return null;
            }

            return new ParsedAiInsightDocument
            {
                Headline = headline,
                Summary = summary,
                RhythmTag = rhythmTag,
                Highlights = highlights,
                Insights = insights,
                Recommendations = recommendations
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<AiHighlightMetricItem> ParseHighlights(JsonElement root)
    {
        var list = new List<AiHighlightMetricItem>();
        if (!root.TryGetProperty("highlights", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var label = ReadString(item, "label");
            var value = ReadString(item, "value");
            if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(value)) continue;

            var delta = ReadString(item, "delta");
            var tone = ReadString(item, "tone").ToLowerInvariant();
            list.Add(new AiHighlightMetricItem
            {
                Label = label,
                Value = value,
                Delta = delta,
                IsPositive = tone == "positive",
                IsWarning = tone == "warning"
            });

            if (list.Count >= 4) break;
        }

        return list;
    }

    private static List<AiInsightCardItem> ParseInsights(JsonElement root)
    {
        var list = new List<AiInsightCardItem>();
        if (!root.TryGetProperty("insights", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return list;

        var idx = 0;
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            idx++;
            var title = ReadString(item, "title");
            var finding = ReadString(item, "finding");
            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(finding))
                continue;

            var evidenceType = ReadString(item, "evidenceType").ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(evidenceType))
                evidenceType = "rhythm";

            var severity = ReadString(item, "severity").ToLowerInvariant();
            if (severity != "attention" && severity != "positive")
                severity = "info";

            var (chartUnit, chartBars) = ParseChart(item);
            list.Add(new AiInsightCardItem
            {
                Id = ReadString(item, "id") is { Length: > 0 } id ? id : $"insight-{idx}",
                Title = string.IsNullOrWhiteSpace(title) ? "行为模式发现" : title,
                Finding = finding,
                EvidenceType = evidenceType,
                EvidenceBadge = MapEvidenceBadge(evidenceType),
                Severity = severity,
                ChartUnit = chartUnit,
                ChartBars = chartBars
            });

            if (list.Count >= 6) break;
        }

        return list;
    }

    private static (string Unit, List<AiChartBarItem> Bars) ParseChart(JsonElement insightEl)
    {
        if (!insightEl.TryGetProperty("chart", out var chartEl) || chartEl.ValueKind != JsonValueKind.Object)
            return (string.Empty, []);

        var unit = ReadString(chartEl, "unit");
        if (!chartEl.TryGetProperty("labels", out var labelsEl) || labelsEl.ValueKind != JsonValueKind.Array ||
            !chartEl.TryGetProperty("values", out var valuesEl) || valuesEl.ValueKind != JsonValueKind.Array)
        {
            return (unit, []);
        }

        var labels = new List<string>();
        foreach (var l in labelsEl.EnumerateArray())
            labels.Add(ReadAnyAsString(l));

        var values = new List<double>();
        foreach (var v in valuesEl.EnumerateArray())
            values.Add(ReadAnyAsDouble(v));

        var count = Math.Min(labels.Count, values.Count);
        count = Math.Min(count, 8);
        if (count == 0) return (unit, []);

        var maxVal = values.Take(count).Select(v => Math.Max(0.0, v)).DefaultIfEmpty(0.0).Max();
        var bars = new List<AiChartBarItem>(count);
        for (var i = 0; i < count; i++)
        {
            var val = Math.Max(0.0, values[i]);
            var height = maxVal > 0 ? Math.Max(8.0, (val / maxVal) * 52.0) : 8.0;
            var isPeak = maxVal > 0 && Math.Abs(val - maxVal) < 0.0001;
            var display = FormatChartValue(val, unit);
            bars.Add(new AiChartBarItem
            {
                Label = labels[i],
                Value = val,
                DisplayValue = display,
                BarHeight = Math.Round(height, 1),
                IsHighlight = isPeak
            });
        }

        return (unit, bars);
    }

    private static List<string> ParseRecommendations(JsonElement root)
    {
        var list = new List<string>();
        if (!root.TryGetProperty("recommendations", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var item in arr.EnumerateArray())
        {
            var text = ReadAnyAsString(item).Trim();
            if (!string.IsNullOrWhiteSpace(text))
                list.Add(text);
            if (list.Count >= 4) break;
        }
        return list;
    }

    private static string MapEvidenceBadge(string evidenceType) => evidenceType switch
    {
        "focus" => "专注深度",
        "switch" => "切换成本",
        "habit" => "习惯规律",
        "category" => "时间分配",
        _ => "节奏洞察"
    };

    private static string FormatChartValue(double value, string unit)
    {
        var num = Math.Abs(value - Math.Round(value)) < 0.05
            ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.#", CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(unit) ? num : $"{num}{unit}";
    }

    private static string ReadString(JsonElement obj, string propName)
    {
        if (!obj.TryGetProperty(propName, out var prop))
            return string.Empty;
        return ReadAnyAsString(prop).Trim();
    }

    private static string ReadAnyAsString(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString() ?? string.Empty,
        JsonValueKind.Number => el.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => string.Empty
    };

    private static double ReadAnyAsDouble(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var d))
            return double.IsFinite(d) ? d : 0.0;
        if (el.ValueKind == JsonValueKind.String &&
            double.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            return double.IsFinite(parsed) ? parsed : 0.0;
        return 0.0;
    }
}
