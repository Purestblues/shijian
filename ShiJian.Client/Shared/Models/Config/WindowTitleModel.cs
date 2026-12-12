using System.Collections.Generic;

namespace ShiJian.Client.Shared.Models.Config;

public class WindowTitleModel
{
    public bool Enabled { get; set; }
    public List<string> AllowedApps { get; set; } = [];
    public List<string> SensitiveKeywords { get; set; } = [];
    public string RedactionMode { get; set; } = "mask";
    public int RetentionDays { get; set; } = 7;
}
