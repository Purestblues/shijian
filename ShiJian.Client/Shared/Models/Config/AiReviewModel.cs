using System;
using System.Collections.Generic;

namespace ShiJian.Client.Shared.Models.Config;

public class AiEngineProfileModel
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = "openai";

    public bool Enabled { get; set; } = true;

    public string Endpoint { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public string AcpCommand { get; set; } = string.Empty;

    public string AcpArgs { get; set; } = string.Empty;

    public bool IsAutoDetected { get; set; }
}

public class AiReviewModel
{
    public bool Enabled { get; set; }

    public string Provider { get; set; } = "openai";

    public string Endpoint { get; set; } = "https://api.openai.com/v1";

    public string Model { get; set; } = "gpt-4o-mini";

    public string AcpCommand { get; set; } = string.Empty;

    public string AcpArgs { get; set; } = string.Empty;

    public List<AiEngineProfileModel> Engines { get; set; } = [];

    public string PrimaryEngineId { get; set; } = string.Empty;

    public string DailyEngineId { get; set; } = string.Empty;

    public string DeepReportEngineId { get; set; } = string.Empty;

    public bool EnableFallback { get; set; } = true;

    public bool IncludeWindowTitles { get; set; }

    public bool IncludeWebTitles { get; set; }

    public List<string> SensitiveKeywords { get; set; } = [];

    public bool AutoAnalyzeDaily { get; set; } = true;

    public bool AutoAnalyzeWeekly { get; set; } = true;

    public int DailyRefreshMinMinutes { get; set; } = 30;

    /// <summary>
    /// 从 v10 单引擎字段向 v11 多引擎列表兼容迁移（仅在尚未存在任何引擎档案且确实配置过旧项时生成）。
    /// </summary>
    public void EnsureMigrated()
    {
        Engines ??= [];
        SensitiveKeywords ??= [];

        if (DailyRefreshMinMinutes is < 5 or > 720)
        {
            DailyRefreshMinMinutes = 30;
        }

        if (Engines.Count > 0)
        {
            return;
        }

        var isLegacyAcp = string.Equals(Provider?.Trim(), "acp", StringComparison.OrdinalIgnoreCase);
        if (isLegacyAcp && !string.IsNullOrWhiteSpace(AcpCommand))
        {
            Engines.Add(new AiEngineProfileModel
            {
                Id = "legacy-acp",
                Name = $"ACP ({AcpCommand.Trim()})",
                Kind = "acp",
                Enabled = true,
                AcpCommand = AcpCommand.Trim(),
                AcpArgs = AcpArgs?.Trim() ?? string.Empty
            });
            if (string.IsNullOrWhiteSpace(PrimaryEngineId))
            {
                PrimaryEngineId = "legacy-acp";
            }
            return;
        }

        var endpoint = Endpoint?.Trim() ?? string.Empty;
        var model = Model?.Trim() ?? string.Empty;
        var hasCustomOpenAi = Enabled ||
                              (!string.IsNullOrWhiteSpace(endpoint) &&
                               !string.Equals(endpoint.TrimEnd('/'), "https://api.openai.com/v1", StringComparison.OrdinalIgnoreCase)) ||
                              (!string.IsNullOrWhiteSpace(model) &&
                               !string.Equals(model, "gpt-4o-mini", StringComparison.OrdinalIgnoreCase));

        if (hasCustomOpenAi && !string.IsNullOrWhiteSpace(endpoint))
        {
            Engines.Add(new AiEngineProfileModel
            {
                Id = "legacy-openai",
                Name = string.IsNullOrWhiteSpace(model) ? "OpenAI API" : $"OpenAI ({model})",
                Kind = "openai",
                Enabled = true,
                Endpoint = endpoint,
                Model = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model
            });
            if (string.IsNullOrWhiteSpace(PrimaryEngineId))
            {
                PrimaryEngineId = "legacy-openai";
            }
        }
    }
}
