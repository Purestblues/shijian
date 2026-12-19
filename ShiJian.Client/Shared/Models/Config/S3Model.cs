namespace ShiJian.Client.Shared.Models.Config;

/// <summary>S3 兼容对象存储云同步配置</summary>
public class S3Model
{
    public bool Enabled { get; set; }

    public string Endpoint { get; set; } = string.Empty;

    public string Region { get; set; } = "auto";

    public string Bucket { get; set; } = string.Empty;

    public string Prefix { get; set; } = "ShiJian";

    public string AccessKeyId { get; set; } = string.Empty;

    public string SecretAccessKey { get; set; } = string.Empty;

    public bool ForcePathStyle { get; set; } = true;

    /// <summary>同步策略：manual | startup | hourly | daily</summary>
    public string SyncMode { get; set; } = "manual";

    public bool MergeOnSync { get; set; } = true;

    public string LastSyncAtUtc { get; set; } = string.Empty;

    public string LastSyncStatus { get; set; } = string.Empty;
}
