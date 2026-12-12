using System;
using System.IO;
using System.Text.Json;
using ShiJian.Client.Shared.Models.Entity;

namespace ShiJian.Client.Librarys;

/// <summary>
/// 构造面向结构化洞察与深度图表的 AI Prompt，并提供 Markdown/Fenced JSON 容错提取。
/// </summary>
public static class AiInsightPromptBuilder
{
    public static string BuildSystemPrompt(string reportKind)
    {
        var kindLabel = string.Equals(reportKind, "weekly", StringComparison.OrdinalIgnoreCase)
            ? "周度趋势与习惯深度分析"
            : "单日行为洞察与焦点提炼";

        return $$"""
            你是严谨的个人数字行为分析师，正在生成「{{kindLabel}}」。
            严格约束：
            1. 只基于输入 JSON 中的真实统计、专注块、切换密度、基线变化与已授权标题线索作推理，严禁编造不存在的应用、网站或时长。
            2. 严禁模板式复述（例如不要写"今天主要使用了A和B，随后用了C"这种流水账）。必须指出真正的变化、专注模式、打断成本或隐含结论。
            3. 必须仅输出一个合法 JSON 对象，不要包含额外开场白或结束语。
            4. 输出 JSON 结构规范：
            {
              "schemaVersion": 1,
              "headline": "不超过22字的核心结论标题（定性而非报数）",
              "summary": "2~3句高密度研判，直接点明今天/本周的关键模式与基线对比变化",
              "rhythmTag": "深度专注|稳步推进|高频切换|碎片消耗|均衡节奏",
              "highlights": [
                { "label": "指标短标签", "value": "核心数值", "delta": "较基线变化", "tone": "positive|neutral|warning" }
              ],
              "insights": [
                {
                  "id": "insight-1",
                  "title": "不超过16字的洞察小标题",
                  "finding": "结合数据的具体发现与因果归因",
                  "evidenceType": "focus|switch|habit|category|rhythm",
                  "severity": "info|positive|attention",
                  "chart": {
                    "kind": "bar|line|comparison",
                    "unit": "m|%|次",
                    "labels": ["标签1", "标签2"],
                    "values": [120, 80]
                  }
                }
              ],
              "recommendations": [
                "不超过28字的具体可落地调整建议（最多3条）"
              ]
            }
            """;
    }

    public static string BuildUserPrompt(AiBehaviorFeaturePackModel features)
    {
        var compactJson = SerializeFeaturesCompact(features);
        return $"""
            请分析以下用户行为特征数据包，直接输出符合规范的 JSON 对象：

            ```json
            {compactJson}
            ```
            """;
    }

    public static string SerializeFeaturesCompact(AiBehaviorFeaturePackModel f)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("kind", f.ReportKind);
            w.WriteString("startDate", f.StartDate);
            w.WriteString("endDate", f.EndDate);
            w.WriteString("timezone", f.TimeZone);
            w.WriteNumber("totalActiveMinutes", f.TotalActiveSeconds / 60);
            w.WriteNumber("activeDays", f.ActiveDays);
            w.WriteNumber("avgDailyMinutes", f.AvgDailySeconds / 60);
            if (!string.IsNullOrEmpty(f.FirstActiveLocalTime))
                w.WriteString("firstActiveTime", f.FirstActiveLocalTime);
            if (!string.IsNullOrEmpty(f.LastActiveLocalTime))
                w.WriteString("lastActiveTime", f.LastActiveLocalTime);
            w.WriteNumber("focusScore", f.FocusScore);
            w.WriteNumber("deepFocusBlocks", f.DeepFocusBlockCount);
            w.WriteNumber("deepFocusMinutes", f.DeepFocusSeconds / 60);
            if (f.LongestFocusBlock != null)
            {
                w.WriteStartObject("longestFocusBlock");
                w.WriteString("start", f.LongestFocusBlock.Start);
                w.WriteString("end", f.LongestFocusBlock.End);
                w.WriteNumber("minutes", f.LongestFocusBlock.DurationSeconds / 60);
                w.WriteString("category", f.LongestFocusBlock.Category);
                w.WriteString("topApp", f.LongestFocusBlock.TopApp);
                w.WriteEndObject();
            }
            w.WriteNumber("contextSwitches", f.ContextSwitchCount);
            w.WriteNumber("switchesPerHour", f.SwitchesPerActiveHour);
            w.WriteNumber("shortBurstCount", f.ShortBurstCount);

            w.WriteStartObject("baselineComparison");
            w.WriteNumber("baselineDays", f.BaselineComparison.BaselineDays);
            w.WriteNumber("baselineAvgDailyMinutes", f.BaselineComparison.BaselineAvgDailySeconds / 60);
            w.WriteNumber("totalDeltaPercent", f.BaselineComparison.TotalDeltaPercent);
            w.WriteNumber("firstActiveShiftMinutes", f.BaselineComparison.FirstActiveShiftMinutes);
            w.WriteNumber("lastActiveShiftMinutes", f.BaselineComparison.LastActiveShiftMinutes);
            w.WriteNumber("focusScoreDelta", f.BaselineComparison.FocusScoreDelta);
            w.WriteEndObject();

            w.WriteStartArray("slots");
            foreach (var slot in f.SlotDistribution)
            {
                if (slot.ActiveSeconds <= 0) continue;
                w.WriteStartObject();
                w.WriteString("slot", slot.Slot);
                w.WriteNumber("minutes", slot.ActiveSeconds / 60);
                w.WriteString("topCategory", slot.TopCategory);
                w.WriteNumber("switches", slot.SwitchCount);
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WriteStartArray("categories");
            foreach (var cat in f.CategoryComparisons)
            {
                w.WriteStartObject();
                w.WriteString("name", cat.Name);
                w.WriteNumber("minutes", cat.ActiveSeconds / 60);
                w.WriteNumber("sharePercent", cat.SharePercent);
                w.WriteNumber("baselineAvgMinutes", cat.BaselineAvgSeconds / 60);
                w.WriteNumber("deltaPercent", cat.DeltaPercent);
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WriteStartArray("topApps");
            foreach (var app in f.TopApps)
            {
                w.WriteStartObject();
                w.WriteString("name", app.Name);
                w.WriteString("category", app.Category);
                w.WriteNumber("minutes", app.Seconds / 60);
                w.WriteNumber("sessions", app.Sessions);
                w.WriteEndObject();
            }
            w.WriteEndArray();

            if (f.TopDomains.Count > 0)
            {
                w.WriteStartArray("topDomains");
                foreach (var dom in f.TopDomains)
                {
                    w.WriteStartObject();
                    w.WriteString("name", dom.Name);
                    w.WriteString("category", dom.Category);
                    w.WriteNumber("minutes", dom.Seconds / 60);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }

            if (f.DailySeries.Count > 1)
            {
                w.WriteStartArray("dailySeries");
                foreach (var day in f.DailySeries)
                {
                    w.WriteStartObject();
                    w.WriteString("date", day.Date);
                    w.WriteNumber("minutes", day.TotalSeconds / 60);
                    w.WriteNumber("deepMinutes", day.DeepFocusSeconds / 60);
                    w.WriteNumber("switches", day.SwitchCount);
                    w.WriteString("topCategory", day.TopCategory);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }

            if (f.TitleCues.Count > 0)
            {
                w.WriteStartArray("titleCues");
                foreach (var cue in f.TitleCues)
                {
                    w.WriteStartObject();
                    w.WriteString("source", cue.SourceType);
                    w.WriteString("target", cue.AppOrDomain);
                    w.WriteString("title", cue.Title);
                    w.WriteNumber("minutes", Math.Max(1, cue.Seconds / 60));
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>
    /// 从模型原始输出（可能带 ```json ... ``` 包裹或前后解释文本）中提取合法 JSON 对象字符串。
    /// </summary>
    public static string? ExtractJsonObject(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var trimmed = raw.Trim();
        if (IsValidJsonObject(trimmed))
            return trimmed;

        var firstBrace = trimmed.IndexOf('{');
        var lastBrace = trimmed.LastIndexOf('}');
        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            var slice = trimmed[firstBrace..(lastBrace + 1)].Trim();
            if (IsValidJsonObject(slice))
                return slice;
        }

        return null;
    }

    private static bool IsValidJsonObject(string candidate)
    {
        try
        {
            using var doc = JsonDocument.Parse(candidate);
            return doc.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
