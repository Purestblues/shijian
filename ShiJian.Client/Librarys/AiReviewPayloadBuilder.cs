using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ShiJian.Client.Models;

namespace ShiJian.Client.Librarys;

/// <summary>
/// 构造发往外部 AI / 本地 ACP 的最小脱敏上下文：
/// 仅包含日期、活动时段、分类名与有效时长；严格排除用户自定义备注、窗口标题、网页标题、完整 URL 与应用路径。
/// </summary>
public static class AiReviewPayloadBuilder
{
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string BuildSanitizedPayload(
        DateTime date,
        IReadOnlyList<DailyActivityGroupModel> groups,
        IReadOnlyList<ActivityInsightCardModel>? insights = null)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("date", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

            var totalActive = groups.Sum(g => Math.Max(0, g.ActiveSeconds));
            writer.WriteNumber("totalActiveSeconds", totalActive);
            writer.WriteString("totalActiveDuration", InsightBuilder.FormatDuration(totalActive));

            writer.WriteStartArray("categories");
            foreach (var slice in groups
                         .GroupBy(g => ResolveSafeCategoryLabel(g), StringComparer.Ordinal)
                         .Select(g => new { Name = g.Key, Seconds = g.Sum(x => Math.Max(0, x.ActiveSeconds)) })
                         .OrderByDescending(x => x.Seconds))
            {
                writer.WriteStartObject();
                writer.WriteString("name", slice.Name);
                writer.WriteNumber("activeSeconds", slice.Seconds);
                writer.WriteString("duration", InsightBuilder.FormatDuration(slice.Seconds));
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("segments");
            foreach (var group in groups)
            {
                writer.WriteStartObject();
                writer.WriteString("start", group.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture));
                writer.WriteString("end", group.EndTime.ToString("HH:mm", CultureInfo.InvariantCulture));
                writer.WriteString("category", ResolveSafeCategoryLabel(group));
                writer.WriteNumber("activeSeconds", group.ActiveSeconds);
                writer.WriteString("duration", group.DurationText);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("insights");
            if (insights != null)
            {
                foreach (var card in insights)
                {
                    writer.WriteStartObject();
                    writer.WriteString("kind", card.Kind);
                    writer.WriteString("title", card.Title);
                    writer.WriteEndObject();
                }
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string BuildPrompt(string sanitizedPayload)
    {
        return $"""
            请根据以下已脱敏的每日时间记录摘要，用 2-3 句客观克制的中文总结当天的活动分布与节奏特征。
            要求：
            1. 只陈述已给出的数据事实，不要推断情绪、健康、生产力高低或因果关系；
            2. 不要编造未出现的应用、网站或任务成果；
            3. 输出简洁可读的自然段落。

            数据摘要：
            {sanitizedPayload}
            """;
    }

    private static string ResolveSafeCategoryLabel(DailyActivityGroupModel group)
    {
        if (!string.IsNullOrWhiteSpace(group.CategoryName))
            return group.CategoryName.Trim();
        return string.IsNullOrWhiteSpace(ResourceStrings.ActivityReviewUnknownCategory)
            ? "未分类"
            : ResourceStrings.ActivityReviewUnknownCategory;
    }
}
