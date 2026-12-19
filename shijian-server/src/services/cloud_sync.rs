use std::collections::HashSet;
use std::sync::LazyLock;
use std::time::Duration;

use serde::Serialize;
use tokio::sync::Mutex;

use crate::error::AppError;

pub const MAX_REMOTE_SNAPSHOTS: usize = 15;
pub const REQUEST_TIMEOUT: Duration = Duration::from_secs(60);

/// WebDAV 与 S3 共用同一把全局同步锁，防止双云并发执行导出/合并操作冲突 SQLite。
pub static SYNC_LOCK: LazyLock<Mutex<()>> = LazyLock::new(|| Mutex::new(()));

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct RemoteBackupItem {
    pub file_name: String,
    pub size_bytes: u64,
    pub last_modified: String,
    pub device_name: String,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct CloudSyncResult {
    pub uploaded_file: String,
    pub merged_files: Vec<String>,
    pub skipped_files: usize,
    pub synced_at_utc: String,
    pub message: String,
}

pub fn is_sync_due(last_sync_utc: &str, interval: chrono::Duration) -> bool {
    if last_sync_utc.trim().is_empty() {
        return true;
    }
    match chrono::DateTime::parse_from_rfc3339(last_sync_utc.trim()) {
        Ok(last) => {
            chrono::Utc::now().signed_duration_since(last.with_timezone(&chrono::Utc)) >= interval
        }
        Err(_) => true,
    }
}

pub fn normalize_folder(raw: &str) -> String {
    raw.trim()
        .replace('\\', "/")
        .split('/')
        .map(str::trim)
        .filter(|s| !s.is_empty() && *s != "." && *s != "..")
        .collect::<Vec<_>>()
        .join("/")
}

pub fn sanitize_device_slug(raw: &str) -> String {
    let cleaned: String = raw
        .chars()
        .map(|c| {
            if c.is_ascii_alphanumeric() || c == '-' || c == '_' {
                c
            } else {
                '-'
            }
        })
        .collect();
    let trimmed = cleaned.trim_matches('-');
    if trimmed.is_empty() {
        "device".to_string()
    } else {
        trimmed.chars().take(24).collect()
    }
}

pub fn sanitize_remote_filename(raw: &str) -> Result<String, AppError> {
    let trimmed = raw.trim();
    if trimmed.is_empty()
        || trimmed.contains('/')
        || trimmed.contains('\\')
        || trimmed.contains("..")
    {
        return Err(AppError::Business(format!("非法的远程文件名: {}", raw)));
    }
    Ok(trimmed.to_string())
}

pub fn build_upload_filename(device_name: &str) -> String {
    let ts_slug = chrono::Utc::now().format("%Y%m%dT%H%M%SZ");
    let safe_dev = sanitize_device_slug(device_name);
    format!("shijian_{}_{}.shijian-backup", safe_dev, ts_slug)
}

/// 挑选需要合并的远程备份：每个不同设备取最新一份，最多取 5 份防止冷启动过慢。
pub fn select_merge_candidates(
    remote_items: &[RemoteBackupItem],
    local_device: &str,
    _last_sync_utc: &str,
) -> Vec<RemoteBackupItem> {
    let local_slug = sanitize_device_slug(local_device);
    let mut picked = Vec::new();
    let mut seen_devices = HashSet::new();

    for item in remote_items {
        let dev_key = if item.device_name.is_empty() {
            item.file_name.clone()
        } else {
            item.device_name.clone()
        };

        // 非本地设备优先各取最新一份
        if !item.device_name.is_empty() && item.device_name.eq_ignore_ascii_case(&local_slug) {
            continue;
        }
        if seen_devices.insert(dev_key) {
            picked.push(item.clone());
            if picked.len() >= 5 {
                break;
            }
        }
    }

    // 如果远程只有本设备自己上传过的历史备份（例如换机恢复/重装后首次同步），取最新一份做幂等合并
    if picked.is_empty() {
        if let Some(latest) = remote_items.first() {
            picked.push(latest.clone());
        }
    }

    picked
}

pub fn extract_timestamp_from_filename(file_name: &str) -> String {
    let stem = file_name.strip_suffix(".shijian-backup").unwrap_or(file_name);
    match stem.rsplit_once('_') {
        Some((_prefix, ts)) => ts.to_string(),
        None => stem.to_string(),
    }
}

pub fn extract_device_from_filename(file_name: &str) -> String {
    let stem = file_name.strip_suffix(".shijian-backup").unwrap_or(file_name);
    let Some(rest) = stem.strip_prefix("shijian_") else {
        return String::new();
    };
    match rest.rsplit_once('_') {
        Some((dev, _ts)) => dev.to_string(),
        None => String::new(),
    }
}

/// 文件名含 YYYYMMDDTHHMMSSZ，优先按嵌入时间戳降序排列（兼容多设备前缀）。
pub fn sort_remote_backups(items: &mut [RemoteBackupItem]) {
    items.sort_by(|a, b| {
        extract_timestamp_from_filename(&b.file_name)
            .cmp(&extract_timestamp_from_filename(&a.file_name))
            .then_with(|| b.file_name.cmp(&a.file_name))
    });
}
