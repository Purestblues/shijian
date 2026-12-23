using System.Collections.Generic;

namespace ShiJian.Client.Shared.Models.Data;

public class BackupCounts
{
    public long Apps { get; set; }
    public long Categories { get; set; }
    public long DailyLogs { get; set; }
    public long HoursLogs { get; set; }
    public long AppSessions { get; set; }
    public long WebSites { get; set; }
    public long WebUrls { get; set; }
    public long WebBrowseLogs { get; set; }
    public long MergeGroups { get; set; }
    public long PluginRecords { get; set; }
}

public class BackupEncryptionInfo
{
    public string Cipher { get; set; } = string.Empty;
    public string Kdf { get; set; } = string.Empty;
    public string SaltBase64 { get; set; } = string.Empty;
    public string NonceBase64 { get; set; } = string.Empty;
    public int MemoryKib { get; set; }
    public int Iterations { get; set; }
    public int Parallelism { get; set; }
}

public class BackupExportRequest
{
    public bool IncludeIcons { get; set; } = true;
    public bool IncludeConfig { get; set; } = true;
    public bool IncludePluginRegistry { get; set; } = true;
    public bool IncludeCloudBackupData { get; set; }
    public string? Password { get; set; }
    public string AppVersion { get; set; } = string.Empty;
}

public class BackupManifest
{
    public int FormatVersion { get; set; }
    public string AppName { get; set; } = string.Empty;
    public string AppVersion { get; set; } = string.Empty;
    public string CreatedAtUtc { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public int SchemaVersion { get; set; }
    public int MigrationCount { get; set; }
    public List<string> AppliedMigrations { get; set; } = [];
    public string DbFileName { get; set; } = string.Empty;
    public string DbSha256 { get; set; } = string.Empty;
    public long DbSizeBytes { get; set; }
    public bool IncludesIcons { get; set; }
    public int IconCount { get; set; }
    public bool IncludesConfig { get; set; }
    public bool IncludesPluginRegistry { get; set; }
    public bool IncludesCloudBackupData { get; set; }
    public string ConfigSha256 { get; set; } = string.Empty;
    public string PluginRegistrySha256 { get; set; } = string.Empty;
    public bool Encrypted { get; set; }
    public BackupEncryptionInfo? Encryption { get; set; }
    public string PayloadFileName { get; set; } = string.Empty;
    public string PayloadSha256 { get; set; } = string.Empty;
    public BackupCounts Counts { get; set; } = new();
}

public class BackupInspectResult
{
    public bool Valid { get; set; }
    public bool Compatible { get; set; }
    public string CompatibilityNote { get; set; } = string.Empty;
    public bool Sha256Verified { get; set; }
    public bool SqliteIntegrityOk { get; set; }
    public bool RequiresPassword { get; set; }
    public BackupManifest Manifest { get; set; } = new();
    public int CurrentSchemaVersion { get; set; }
}

public class BackupImportResult
{
    public string Mode { get; set; } = string.Empty;
    public string RollbackFile { get; set; } = string.Empty;
    public int ImportedSchemaVersion { get; set; }
    public bool MigratedFromOlder { get; set; }
    public int RestoredIcons { get; set; }
    public bool RestoredConfig { get; set; }
    public bool RestoredCloudBackupData { get; set; }
    public bool RestoredPluginRegistry { get; set; }
    public BackupCounts Counts { get; set; } = new();
}

public class RollbackItem
{
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string ModifiedAtUtc { get; set; } = string.Empty;
}

public class RollbackRequest
{
    public string FileName { get; set; } = string.Empty;
}

public class WebDavTestRequest
{
    public string Url { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string RemoteFolder { get; set; } = "ShiJian";
}

public class WebDavTestResult
{
    public bool Ok { get; set; }
    public string Message { get; set; } = string.Empty;
    public string RemoteUrl { get; set; } = string.Empty;
    public int BackupCount { get; set; }
}

public class RemoteBackupItem
{
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string LastModified { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
}

public class WebDavSyncRequest
{
    public bool? MergeOnSync { get; set; }
    public string? AppVersion { get; set; }
}

public class WebDavSyncResult
{
    public string UploadedFile { get; set; } = string.Empty;
    public List<string> MergedFiles { get; set; } = [];
    public int SkippedFiles { get; set; }
    public string SyncedAtUtc { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public class WebDavRestoreRequest
{
    public string FileName { get; set; } = string.Empty;
    public string Mode { get; set; } = "merge";
}

public class S3TestRequest
{
    public string Endpoint { get; set; } = string.Empty;
    public string Region { get; set; } = "auto";
    public string Bucket { get; set; } = string.Empty;
    public string Prefix { get; set; } = "ShiJian";
    public string AccessKeyId { get; set; } = string.Empty;
    public string SecretAccessKey { get; set; } = string.Empty;
    public bool ForcePathStyle { get; set; } = true;
}

public class S3TestResult
{
    public bool Ok { get; set; }
    public string Message { get; set; } = string.Empty;
    public string RemoteUrl { get; set; } = string.Empty;
    public int BackupCount { get; set; }
}

public class S3SyncRequest
{
    public bool? MergeOnSync { get; set; }
    public string? AppVersion { get; set; }
}

public class S3SyncResult
{
    public string UploadedFile { get; set; } = string.Empty;
    public List<string> MergedFiles { get; set; } = [];
    public int SkippedFiles { get; set; }
    public string SyncedAtUtc { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public class S3RestoreRequest
{
    public string FileName { get; set; } = string.Empty;
    public string Mode { get; set; } = "merge";
}
