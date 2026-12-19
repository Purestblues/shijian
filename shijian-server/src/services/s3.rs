use std::sync::Arc;
use std::time::Duration;

use attohttpc::{header, Method, RequestBuilder};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use sqlx::SqlitePool;
use tracing::{info, warn};

use crate::error::AppError;
use crate::models::config::S3Model;
use crate::services::backup::{BackupImportResult, BackupPaths, BackupService, ImportMode};
use crate::services::cloud_sync::{
    build_upload_filename, extract_device_from_filename, is_sync_due, normalize_folder,
    sanitize_remote_filename, select_merge_candidates, sort_remote_backups, MAX_REMOTE_SNAPSHOTS,
    REQUEST_TIMEOUT, SYNC_LOCK,
};
pub use crate::services::cloud_sync::{CloudSyncResult as S3SyncResult, RemoteBackupItem};
use crate::services::config::ConfigService;

const MAX_LIST_PAGES: usize = 20;

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct S3TestRequest {
    pub endpoint: String,
    #[serde(default)]
    pub region: String,
    pub bucket: String,
    #[serde(default)]
    pub prefix: String,
    pub access_key_id: String,
    pub secret_access_key: String,
    #[serde(default = "default_true")]
    pub force_path_style: bool,
}

fn default_true() -> bool {
    true
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct S3TestResult {
    pub ok: bool,
    pub message: String,
    pub remote_url: String,
    pub backup_count: usize,
}

#[derive(Debug, Clone)]
struct S3Creds {
    scheme: String,
    host: String,
    base_path: String,
    region: String,
    bucket: String,
    prefix: String,
    access_key_id: String,
    secret_access_key: String,
    force_path_style: bool,
}

impl S3Creds {
    fn from_model(cfg: &S3Model) -> Result<Self, AppError> {
        Self::new(
            &cfg.endpoint,
            &cfg.region,
            &cfg.bucket,
            &cfg.prefix,
            &cfg.access_key_id,
            &cfg.secret_access_key,
            cfg.force_path_style,
        )
    }

    fn new(
        endpoint: &str,
        region: &str,
        bucket: &str,
        prefix: &str,
        access_key_id: &str,
        secret_access_key: &str,
        force_path_style: bool,
    ) -> Result<Self, AppError> {
        let trimmed_endpoint = endpoint.trim().trim_end_matches('/');
        let (scheme, rest) = if let Some(r) = trimmed_endpoint.strip_prefix("https://") {
            ("https", r)
        } else if let Some(r) = trimmed_endpoint.strip_prefix("http://") {
            ("http", r)
        } else {
            return Err(AppError::Business(
                "S3 Endpoint 必须以 http:// 或 https:// 开头".to_string(),
            ));
        };

        // 剥离可能的 query/fragment
        let rest_no_query = rest.split(['?', '#']).next().unwrap_or(rest);
        let (raw_authority, raw_path) = match rest_no_query.find('/') {
            Some(idx) => (&rest_no_query[..idx], &rest_no_query[idx..]),
            None => (rest_no_query, ""),
        };

        if raw_authority.is_empty() || raw_authority.contains(char::is_whitespace) {
            return Err(AppError::Business("S3 Endpoint 主机地址无效".to_string()));
        }

        let clean_authority = normalize_authority(scheme, raw_authority);
        let clean_base_path = normalize_folder(raw_path);
        let base_path = if clean_base_path.is_empty() {
            String::new()
        } else {
            format!("/{}", aws_uri_encode(&clean_base_path, false))
        };

        let bucket_clean = bucket.trim().to_string();
        if bucket_clean.is_empty()
            || bucket_clean.contains('/')
            || bucket_clean.contains('\\')
            || bucket_clean.contains(char::is_whitespace)
        {
            return Err(AppError::Business("S3 Bucket 名称无效".to_string()));
        }

        let ak = access_key_id.trim().to_string();
        if ak.is_empty() {
            return Err(AppError::Business("请填写 S3 Access Key ID".to_string()));
        }
        if secret_access_key.is_empty() {
            return Err(AppError::Business(
                "请填写 S3 Secret Access Key".to_string(),
            ));
        }

        let region_clean = {
            let r = region.trim();
            if r.is_empty() {
                "auto".to_string()
            } else {
                r.to_string()
            }
        };

        let host = if force_path_style {
            clean_authority
        } else {
            format!("{}.{}", bucket_clean.to_ascii_lowercase(), clean_authority)
        };

        Ok(Self {
            scheme: scheme.to_string(),
            host,
            base_path,
            region: region_clean,
            bucket: bucket_clean,
            prefix: normalize_folder(prefix),
            access_key_id: ak,
            secret_access_key: secret_access_key.to_string(),
            force_path_style,
        })
    }

    fn list_prefix(&self) -> String {
        if self.prefix.is_empty() {
            String::new()
        } else {
            format!("{}/", self.prefix)
        }
    }

    fn object_key(&self, file_name: &str) -> Result<String, AppError> {
        let safe = sanitize_remote_filename(file_name)?;
        if self.prefix.is_empty() {
            Ok(safe)
        } else {
            Ok(format!("{}/{}", self.prefix, safe))
        }
    }

    fn bucket_canonical_uri(&self) -> String {
        if self.force_path_style {
            format!("{}/{}", self.base_path, aws_uri_encode(&self.bucket, true))
        } else if self.base_path.is_empty() {
            "/".to_string()
        } else {
            format!("{}/", self.base_path)
        }
    }

    fn object_canonical_uri(&self, key: &str) -> String {
        let encoded_key = aws_uri_encode(key, false);
        if self.force_path_style {
            format!(
                "{}/{}/{}",
                self.base_path,
                aws_uri_encode(&self.bucket, true),
                encoded_key
            )
        } else {
            format!("{}/{}", self.base_path, encoded_key)
        }
    }

    fn display_target_url(&self) -> String {
        let uri = self.bucket_canonical_uri();
        let trimmed_uri = uri.trim_end_matches('/');
        if self.prefix.is_empty() {
            format!("{}://{}{}/", self.scheme, self.host, trimmed_uri)
        } else {
            format!(
                "{}://{}{}/{}/",
                self.scheme, self.host, trimmed_uri, self.prefix
            )
        }
    }

    fn send_signed(
        &self,
        method: Method,
        canonical_uri: &str,
        query_params: &[(&str, &str)],
        body: &[u8],
        content_type: Option<&str>,
    ) -> Result<attohttpc::Response, AppError> {
        let now = chrono::Utc::now();
        let amz_date = now.format("%Y%m%dT%H%M%SZ").to_string();
        let date_stamp = now.format("%Y%m%d").to_string();

        let (canonical_query, url) =
            build_query_and_url(&self.scheme, &self.host, canonical_uri, query_params);
        let payload_hash = sha256_hex(body);
        let auth_header = sign_v4(
            method.as_str(),
            canonical_uri,
            &canonical_query,
            &self.host,
            &payload_hash,
            &amz_date,
            &date_stamp,
            &self.region,
            &self.access_key_id,
            &self.secret_access_key,
        );

        let mut req = RequestBuilder::new(method, &url)
            .timeout(REQUEST_TIMEOUT)
            .header("x-amz-content-sha256", payload_hash.as_str())
            .header("x-amz-date", amz_date.as_str())
            .header(header::AUTHORIZATION, auth_header.as_str());

        if let Some(ct) = content_type {
            req = req.header(header::CONTENT_TYPE, ct);
        }

        let result = if body.is_empty() {
            req.send()
        } else {
            req.bytes(body).send()
        };

        result.map_err(|e| AppError::Business(format!("连接 S3 服务失败: {}", e)))
    }
}

pub struct S3Service;

impl S3Service {
    pub async fn test_connection(req: S3TestRequest) -> Result<S3TestResult, AppError> {
        let creds = S3Creds::new(
            &req.endpoint,
            &req.region,
            &req.bucket,
            &req.prefix,
            &req.access_key_id,
            &req.secret_access_key,
            req.force_path_style,
        )?;
        let remote_url = creds.display_target_url();
        let creds_clone = creds.clone();

        let items = tokio::task::spawn_blocking(move || list_objects_v2(&creds_clone))
            .await
            .map_err(|e| AppError::Internal(format!("S3 任务执行失败: {}", e)))??;

        let count = items.len();
        Ok(S3TestResult {
            ok: true,
            message: format!("连接成功，云端共有 {} 个备份快照", count),
            remote_url,
            backup_count: count,
        })
    }

    pub async fn list_backups(cfg: &S3Model) -> Result<Vec<RemoteBackupItem>, AppError> {
        let creds = S3Creds::from_model(cfg)?;
        tokio::task::spawn_blocking(move || list_objects_v2(&creds))
            .await
            .map_err(|e| AppError::Internal(format!("S3 列表请求失败: {}", e)))?
    }

    pub async fn sync_now(
        pool: &SqlitePool,
        paths: &BackupPaths,
        config_service: &Arc<ConfigService>,
        app_version: &str,
        tz_id: &str,
        override_merge: Option<bool>,
    ) -> Result<S3SyncResult, AppError> {
        let _guard = SYNC_LOCK.lock().await;

        let cfg = config_service.get_or_load().await?;
        let creds = S3Creds::from_model(&cfg.s3)?;
        let merge_enabled = override_merge.unwrap_or(cfg.s3.merge_on_sync);
        let last_sync_utc = cfg.s3.last_sync_at_utc.clone();

        // 1. 拉取远程列表并按需合并其他端最新快照
        let creds_list = creds.clone();
        let remote_items = tokio::task::spawn_blocking(move || list_objects_v2(&creds_list))
            .await
            .map_err(|e| AppError::Internal(format!("S3 拉取列表失败: {}", e)))??;

        let mut merged_files = Vec::new();
        let mut skipped_files = 0usize;

        if merge_enabled && !remote_items.is_empty() {
            let candidates =
                select_merge_candidates(&remote_items, &paths.device_name, &last_sync_utc);
            skipped_files = remote_items.len().saturating_sub(candidates.len());

            for item in candidates {
                let c_dl = creds.clone();
                let fname = item.file_name.clone();
                let archive_bytes = tokio::task::spawn_blocking(move || get_object(&c_dl, &fname))
                    .await
                    .map_err(|e| AppError::Internal(format!("S3 下载失败: {}", e)))??;

                match BackupService::inspect_archive(&archive_bytes).await {
                    Ok(inspected) if inspected.compatible => {
                        BackupService::import_archive(
                            pool,
                            paths,
                            &archive_bytes,
                            ImportMode::Merge,
                            tz_id,
                        )
                        .await?;
                        merged_files.push(item.file_name);
                    }
                    Ok(inspected) => {
                        warn!(
                            file = %item.file_name,
                            note = %inspected.compatibility_note,
                            "跳过不兼容的 S3 远程备份"
                        );
                        skipped_files += 1;
                    }
                    Err(e) => {
                        warn!(file = %item.file_name, error = %e, "跳过校验失败的 S3 远程备份");
                        skipped_files += 1;
                    }
                }
            }
        }

        // 2. 生成当前设备一致性快照并上传
        let (archive_bytes, _) =
            BackupService::export_archive(pool, paths, app_version, true).await?;
        let upload_name = build_upload_filename(&paths.device_name);

        let creds_up = creds.clone();
        let upload_name_clone = upload_name.clone();
        tokio::task::spawn_blocking(move || -> Result<(), AppError> {
            put_object(&creds_up, &upload_name_clone, &archive_bytes)?;
            prune_remote_backups(&creds_up, MAX_REMOTE_SNAPSHOTS);
            Ok(())
        })
        .await
        .map_err(|e| AppError::Internal(format!("S3 上传失败: {}", e)))??;

        let synced_at_utc = chrono::Utc::now().to_rfc3339_opts(chrono::SecondsFormat::Secs, true);
        let summary_msg = if merged_files.is_empty() {
            format!("同步完成，已上传 {}", upload_name)
        } else {
            format!(
                "已合并 {} 份云端快照并上传 {}",
                merged_files.len(),
                upload_name
            )
        };

        // 3. 回写最近同步状态到配置
        if let Ok(latest_cfg) = config_service.get_or_load().await {
            let mut next = (*latest_cfg).clone();
            next.s3.last_sync_at_utc = synced_at_utc.clone();
            next.s3.last_sync_status = summary_msg.clone();
            if let Err(e) = config_service.save(&next).await {
                warn!("保存 S3 同步状态失败: {}", e);
            }
        }

        info!(
            uploaded = %upload_name,
            merged = merged_files.len(),
            "S3 云同步完成"
        );

        Ok(S3SyncResult {
            uploaded_file: upload_name,
            merged_files,
            skipped_files,
            synced_at_utc,
            message: summary_msg,
        })
    }

    pub async fn restore_remote(
        pool: &SqlitePool,
        paths: &BackupPaths,
        cfg: &S3Model,
        file_name: &str,
        mode: ImportMode,
        tz_id: &str,
    ) -> Result<BackupImportResult, AppError> {
        let _guard = SYNC_LOCK.lock().await;
        let creds = S3Creds::from_model(cfg)?;
        let fname = file_name.to_string();

        let archive_bytes = tokio::task::spawn_blocking(move || get_object(&creds, &fname))
            .await
            .map_err(|e| AppError::Internal(format!("下载 S3 云端备份失败: {}", e)))??;

        BackupService::import_archive(pool, paths, &archive_bytes, mode, tz_id).await
    }

    /// 后台定时 S3 同步任务（随服务端常驻运行，支持 startup / hourly / daily）。
    pub async fn run_sync_task(
        pool: SqlitePool,
        paths: BackupPaths,
        config_service: Arc<ConfigService>,
        tz_id: String,
    ) {
        // 启动后稍等主库与插件稳定再判定启动同步
        tokio::time::sleep(Duration::from_secs(20)).await;
        let mut startup_done = false;

        loop {
            if let Ok(cfg) = config_service.get_or_load().await {
                let s3 = &cfg.s3;
                let mode = s3.sync_mode.trim().to_ascii_lowercase();
                let ready = s3.enabled
                    && !s3.endpoint.trim().is_empty()
                    && !s3.bucket.trim().is_empty()
                    && !s3.access_key_id.trim().is_empty()
                    && !s3.secret_access_key.is_empty()
                    && mode != "manual";

                if ready {
                    let due = match mode.as_str() {
                        "startup" => !startup_done,
                        "hourly" => is_sync_due(&s3.last_sync_at_utc, chrono::Duration::hours(1)),
                        "daily" => is_sync_due(&s3.last_sync_at_utc, chrono::Duration::days(1)),
                        _ => false,
                    };

                    if due {
                        startup_done = true;
                        match Self::sync_now(
                            &pool,
                            &paths,
                            &config_service,
                            env!("CARGO_PKG_VERSION"),
                            &tz_id,
                            None,
                        )
                        .await
                        {
                            Ok(res) => info!("定时 S3 同步成功: {}", res.message),
                            Err(e) => {
                                warn!("定时 S3 同步失败: {}", e);
                                let mut next = (*cfg).clone();
                                next.s3.last_sync_status = format!("同步失败: {}", e);
                                let _ = config_service.save(&next).await;
                            }
                        }
                    } else if mode == "startup" {
                        startup_done = true;
                    }
                }
            }

            tokio::time::sleep(Duration::from_secs(300)).await;
        }
    }
}

fn normalize_authority(scheme: &str, authority: &str) -> String {
    let lower = authority.to_ascii_lowercase();
    if scheme == "https" {
        if let Some(stripped) = lower.strip_suffix(":443") {
            return stripped.to_string();
        }
    } else if scheme == "http" {
        if let Some(stripped) = lower.strip_suffix(":80") {
            return stripped.to_string();
        }
    }
    lower
}

fn list_objects_v2(creds: &S3Creds) -> Result<Vec<RemoteBackupItem>, AppError> {
    let bucket_uri = creds.bucket_canonical_uri();
    let list_prefix = creds.list_prefix();
    let mut continuation_token: Option<String> = None;
    let mut items = Vec::new();

    for _ in 0..MAX_LIST_PAGES {
        let mut params: Vec<(&str, &str)> = vec![("list-type", "2")];
        if !list_prefix.is_empty() {
            params.push(("prefix", list_prefix.as_str()));
        }
        if let Some(ref token) = continuation_token {
            params.push(("continuation-token", token.as_str()));
        }

        let resp = creds.send_signed(Method::GET, &bucket_uri, &params, &[], None)?;
        let code = resp.status().as_u16();
        let body = resp
            .text()
            .map_err(|e| AppError::Business(format!("读取 S3 响应体失败: {}", e)))?;

        if !(200..300).contains(&code) {
            return Err(parse_s3_error(code, &body, "读取 S3 对象列表失败"));
        }

        let (page_items, next_token) = parse_list_objects_v2_xml(&body, &list_prefix)?;
        items.extend(page_items);

        match next_token {
            Some(token) if !token.is_empty() => continuation_token = Some(token),
            _ => break,
        }
    }

    sort_remote_backups(&mut items);
    Ok(items)
}

fn get_object(creds: &S3Creds, file_name: &str) -> Result<Vec<u8>, AppError> {
    let key = creds.object_key(file_name)?;
    let uri = creds.object_canonical_uri(&key);
    let resp = creds.send_signed(Method::GET, &uri, &[], &[], None)?;
    let code = resp.status().as_u16();
    let bytes = resp
        .bytes()
        .map_err(|e| AppError::Business(format!("读取 S3 文件 {} 内容失败: {}", file_name, e)))?;

    if !(200..300).contains(&code) {
        let body_text = String::from_utf8_lossy(&bytes);
        return Err(parse_s3_error(
            code,
            &body_text,
            &format!("下载 {} 失败", file_name),
        ));
    }
    Ok(bytes)
}

fn put_object(creds: &S3Creds, file_name: &str, bytes: &[u8]) -> Result<(), AppError> {
    let key = creds.object_key(file_name)?;
    let uri = creds.object_canonical_uri(&key);
    let resp = creds.send_signed(
        Method::PUT,
        &uri,
        &[],
        bytes,
        Some("application/octet-stream"),
    )?;
    let code = resp.status().as_u16();
    if !(200..300).contains(&code) {
        let body_text = resp.text().unwrap_or_default();
        return Err(parse_s3_error(
            code,
            &body_text,
            &format!("上传 {} 失败", file_name),
        ));
    }
    Ok(())
}

fn delete_object(creds: &S3Creds, file_name: &str) -> Result<(), AppError> {
    let key = creds.object_key(file_name)?;
    let uri = creds.object_canonical_uri(&key);
    let resp = creds.send_signed(Method::DELETE, &uri, &[], &[], None)?;
    let code = resp.status().as_u16();
    if !(200..300).contains(&code) && code != 404 {
        let body_text = resp.text().unwrap_or_default();
        return Err(parse_s3_error(
            code,
            &body_text,
            &format!("删除 {} 失败", file_name),
        ));
    }
    Ok(())
}

fn prune_remote_backups(creds: &S3Creds, keep: usize) {
    let Ok(items) = list_objects_v2(creds) else {
        return;
    };
    if items.len() <= keep {
        return;
    }
    for item in items.into_iter().skip(keep) {
        if let Err(e) = delete_object(creds, &item.file_name) {
            warn!(file = %item.file_name, error = %e, "清理旧 S3 备份快照失败");
        }
    }
}

fn parse_list_objects_v2_xml(
    xml: &str,
    list_prefix: &str,
) -> Result<(Vec<RemoteBackupItem>, Option<String>), AppError> {
    let doc = roxmltree::Document::parse(xml)
        .map_err(|e| AppError::Business(format!("解析 S3 ListObjectsV2 XML 失败: {}", e)))?;

    let mut items = Vec::new();
    for node in doc
        .descendants()
        .filter(|n| n.is_element() && n.tag_name().name().eq_ignore_ascii_case("Contents"))
    {
        let key = node
            .children()
            .find(|n| n.is_element() && n.tag_name().name().eq_ignore_ascii_case("Key"))
            .and_then(|n| n.text())
            .unwrap_or("")
            .trim();

        // 仅收录当前前缀下的直接备份文件，跳过子目录
        let file_name = if list_prefix.is_empty() {
            key
        } else {
            match key.strip_prefix(list_prefix) {
                Some(rest) => rest,
                None => continue,
            }
        };
        if file_name.is_empty()
            || file_name.contains('/')
            || !file_name.ends_with(".shijian-backup")
        {
            continue;
        }

        let size_bytes = node
            .children()
            .find(|n| n.is_element() && n.tag_name().name().eq_ignore_ascii_case("Size"))
            .and_then(|n| n.text())
            .and_then(|t| t.trim().parse::<u64>().ok())
            .unwrap_or(0);

        let last_modified = node
            .children()
            .find(|n| n.is_element() && n.tag_name().name().eq_ignore_ascii_case("LastModified"))
            .and_then(|n| n.text())
            .unwrap_or("")
            .trim()
            .to_string();

        items.push(RemoteBackupItem {
            file_name: file_name.to_string(),
            size_bytes,
            last_modified,
            device_name: extract_device_from_filename(file_name),
        });
    }

    let is_truncated = doc
        .descendants()
        .find(|n| n.is_element() && n.tag_name().name().eq_ignore_ascii_case("IsTruncated"))
        .and_then(|n| n.text())
        .map(|t| t.trim().eq_ignore_ascii_case("true"))
        .unwrap_or(false);

    let next_token = if is_truncated {
        doc.descendants()
            .find(|n| {
                n.is_element()
                    && n.tag_name()
                        .name()
                        .eq_ignore_ascii_case("NextContinuationToken")
            })
            .and_then(|n| n.text())
            .map(|t| t.trim().to_string())
            .filter(|t| !t.is_empty())
    } else {
        None
    };

    Ok((items, next_token))
}

fn parse_s3_error(status: u16, body: &str, context: &str) -> AppError {
    let (code, message) = extract_s3_xml_error(body);
    let hint = match code.as_str() {
        "InvalidAccessKeyId" => Some("Access Key ID 无效，请核对密钥"),
        "SignatureDoesNotMatch" => {
            Some("签名不匹配，请检查 Secret Access Key、Region 与 Path-Style 设置")
        }
        "AccessDenied" => Some("访问被拒绝（403），请确认密钥具备该 Bucket 的读写与列举权限"),
        "NoSuchBucket" => Some("Bucket 不存在，请检查 Bucket 名称、Region 或 Endpoint"),
        "NoSuchKey" => Some("云端对象不存在（404）"),
        "PermanentRedirect" | "AuthorizationHeaderMalformed" => {
            Some("Region 或寻址风格不匹配，请尝试调整 Region 或切换 Path-Style 开关")
        }
        _ => None,
    };

    if let Some(h) = hint {
        return AppError::Business(format!("{}: {}（HTTP {} / {}）", context, h, status, code));
    }

    if !code.is_empty() && !message.is_empty() {
        return AppError::Business(format!(
            "{}: HTTP {} ({}) {}",
            context, status, code, message
        ));
    }

    match status {
        401 | 403 => AppError::Business(format!(
            "{}: 认证或权限失败（HTTP {}），请检查 Access Key / Secret Key 与权限策略",
            context, status
        )),
        404 => AppError::Business(format!(
            "{}: Bucket 或对象不存在（404 Not Found）",
            context
        )),
        other => AppError::Business(format!("{}: 服务器返回 HTTP {}", context, other)),
    }
}

fn extract_s3_xml_error(body: &str) -> (String, String) {
    let Ok(doc) = roxmltree::Document::parse(body) else {
        return (String::new(), String::new());
    };
    let code = doc
        .descendants()
        .find(|n| n.is_element() && n.tag_name().name().eq_ignore_ascii_case("Code"))
        .and_then(|n| n.text())
        .unwrap_or("")
        .trim()
        .to_string();
    let msg = doc
        .descendants()
        .find(|n| n.is_element() && n.tag_name().name().eq_ignore_ascii_case("Message"))
        .and_then(|n| n.text())
        .unwrap_or("")
        .trim()
        .to_string();
    (code, msg)
}

fn build_query_and_url(
    scheme: &str,
    host: &str,
    canonical_uri: &str,
    query_params: &[(&str, &str)],
) -> (String, String) {
    if query_params.is_empty() {
        return (String::new(), format!("{}://{}{}", scheme, host, canonical_uri));
    }

    let mut encoded: Vec<(String, String)> = query_params
        .iter()
        .map(|(k, v)| (aws_uri_encode(k, true), aws_uri_encode(v, true)))
        .collect();
    encoded.sort();

    let canonical_query = encoded
        .into_iter()
        .map(|(k, v)| format!("{}={}", k, v))
        .collect::<Vec<_>>()
        .join("&");

    let url = format!("{}://{}{}?{}", scheme, host, canonical_uri, canonical_query);
    (canonical_query, url)
}

#[allow(clippy::too_many_arguments)]
fn sign_v4(
    method: &str,
    canonical_uri: &str,
    canonical_query: &str,
    host: &str,
    payload_hash: &str,
    amz_date: &str,
    date_stamp: &str,
    region: &str,
    access_key_id: &str,
    secret_access_key: &str,
) -> String {
    let signed_headers = "host;x-amz-content-sha256;x-amz-date";
    let canonical_headers = format!(
        "host:{}\nx-amz-content-sha256:{}\nx-amz-date:{}\n",
        host, payload_hash, amz_date
    );
    let canonical_request = format!(
        "{}\n{}\n{}\n{}\n{}\n{}",
        method, canonical_uri, canonical_query, canonical_headers, signed_headers, payload_hash
    );

    let credential_scope = format!("{}/{}/s3/aws4_request", date_stamp, region);
    let string_to_sign = format!(
        "AWS4-HMAC-SHA256\n{}\n{}\n{}",
        amz_date,
        credential_scope,
        sha256_hex(canonical_request.as_bytes())
    );

    let signing_key = derive_signing_key(secret_access_key, date_stamp, region, "s3");
    let signature = to_hex_lower(&hmac_sha256(&signing_key, string_to_sign.as_bytes()));

    format!(
        "AWS4-HMAC-SHA256 Credential={}/{}, SignedHeaders={}, Signature={}",
        access_key_id, credential_scope, signed_headers, signature
    )
}

fn derive_signing_key(secret_key: &str, date_stamp: &str, region: &str, service: &str) -> [u8; 32] {
    let mut k_secret = Vec::with_capacity(4 + secret_key.len());
    k_secret.extend_from_slice(b"AWS4");
    k_secret.extend_from_slice(secret_key.as_bytes());
    let k_date = hmac_sha256(&k_secret, date_stamp.as_bytes());
    let k_region = hmac_sha256(&k_date, region.as_bytes());
    let k_service = hmac_sha256(&k_region, service.as_bytes());
    hmac_sha256(&k_service, b"aws4_request")
}

/// 标准 RFC 2104 HMAC-SHA256，复用已有 `sha2` crate，不引入额外依赖。
fn hmac_sha256(key: &[u8], data: &[u8]) -> [u8; 32] {
    const BLOCK_SIZE: usize = 64;
    let mut key_block = [0u8; BLOCK_SIZE];
    if key.len() > BLOCK_SIZE {
        let hashed = Sha256::digest(key);
        key_block[..32].copy_from_slice(&hashed);
    } else {
        key_block[..key.len()].copy_from_slice(key);
    }

    let mut ipad = [0x36u8; BLOCK_SIZE];
    let mut opad = [0x5cu8; BLOCK_SIZE];
    for i in 0..BLOCK_SIZE {
        ipad[i] ^= key_block[i];
        opad[i] ^= key_block[i];
    }

    let mut inner = Sha256::new();
    inner.update(ipad);
    inner.update(data);
    let inner_hash = inner.finalize();

    let mut outer = Sha256::new();
    outer.update(opad);
    outer.update(inner_hash);
    outer.finalize().into()
}

fn sha256_hex(data: &[u8]) -> String {
    let digest = Sha256::digest(data);
    to_hex_lower(&digest)
}

fn to_hex_lower(bytes: &[u8]) -> String {
    const HEX: &[u8; 16] = b"0123456789abcdef";
    let mut out = String::with_capacity(bytes.len() * 2);
    for &b in bytes {
        out.push(HEX[(b >> 4) as usize] as char);
        out.push(HEX[(b & 0x0f) as usize] as char);
    }
    out
}

/// AWS SigV4 严格 URI 编码：保留未保留字符 `A-Z a-z 0-9 - _ . ~`（以及可选 `/`），其余字节大写 `%XX`。
fn aws_uri_encode(input: &str, encode_slash: bool) -> String {
    let mut out = String::with_capacity(input.len());
    for byte in input.bytes() {
        let is_unreserved = byte.is_ascii_alphanumeric()
            || matches!(byte, b'-' | b'_' | b'.' | b'~')
            || (!encode_slash && byte == b'/');
        if is_unreserved {
            out.push(byte as char);
        } else {
            out.push('%');
            const HEX: &[u8; 16] = b"0123456789ABCDEF";
            out.push(HEX[(byte >> 4) as usize] as char);
            out.push(HEX[(byte & 0x0f) as usize] as char);
        }
    }
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn hmac_sha256_matches_rfc4231_case2() {
        let mac = hmac_sha256(b"Jefe", b"what do ya want for nothing?");
        assert_eq!(
            to_hex_lower(&mac),
            "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843"
        );
    }

    #[test]
    fn hmac_sha256_handles_long_key_and_empty_sha256() {
        assert_eq!(
            sha256_hex(b""),
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
        );
        // key > 64 bytes exercises pre-hashing branch
        let long_key = vec![0xaa_u8; 131];
        let mac = hmac_sha256(&long_key, b"Test Using Larger Than Block-Size Key - Hash Key First");
        assert_eq!(
            to_hex_lower(&mac),
            "60e431591ee0b67f0d8a26aacbf5b77f8e0bc6213728c5140546040f0ee37f54"
        );
    }

    #[test]
    fn sigv4_authorization_header_and_query_sorting() {
        let (canonical_query, url) = build_query_and_url(
            "https",
            "example.r2.cloudflarestorage.com",
            "/my-bucket",
            &[("prefix", "ShiJian/"), ("list-type", "2")],
        );
        assert_eq!(canonical_query, "list-type=2&prefix=ShiJian%2F");
        assert_eq!(
            url,
            "https://example.r2.cloudflarestorage.com/my-bucket?list-type=2&prefix=ShiJian%2F"
        );

        let payload_hash = sha256_hex(b"");
        let auth = sign_v4(
            "GET",
            "/my-bucket",
            &canonical_query,
            "example.r2.cloudflarestorage.com",
            &payload_hash,
            "20261219T060000Z",
            "20261219",
            "auto",
            "AK_TEST",
            "SK_TEST",
        );

        assert!(auth.starts_with("AWS4-HMAC-SHA256 Credential=AK_TEST/20261219/auto/s3/aws4_request, "));
        assert!(auth.contains("SignedHeaders=host;x-amz-content-sha256;x-amz-date, "));
        let sig_hex = auth.rsplit("Signature=").next().unwrap();
        assert_eq!(sig_hex.len(), 64);
        assert!(!auth.contains("SK_TEST"));

        // 确认签名与手动 4 步 HMAC 派生完全一致
        let canonical_request = format!(
            "GET\n/my-bucket\nlist-type=2&prefix=ShiJian%2F\nhost:example.r2.cloudflarestorage.com\nx-amz-content-sha256:{0}\nx-amz-date:20261219T060000Z\n\nhost;x-amz-content-sha256;x-amz-date\n{0}",
            payload_hash
        );
        let sts = format!(
            "AWS4-HMAC-SHA256\n20261219T060000Z\n20261219/auto/s3/aws4_request\n{}",
            sha256_hex(canonical_request.as_bytes())
        );
        let key = derive_signing_key("SK_TEST", "20261219", "auto", "s3");
        let expected_sig = to_hex_lower(&hmac_sha256(&key, sts.as_bytes()));
        assert_eq!(sig_hex, expected_sig);
    }

    #[test]
    fn path_style_and_virtual_hosted_urls() {
        let path_style = S3Creds::new(
            "http://127.0.0.1:9000/",
            "",
            "shijian-bucket",
            "/ShiJian/backups/",
            "ak",
            "sk",
            true,
        )
        .unwrap();
        assert_eq!(path_style.region, "auto");
        assert_eq!(path_style.host, "127.0.0.1:9000");
        assert_eq!(path_style.bucket_canonical_uri(), "/shijian-bucket");
        assert_eq!(
            path_style.object_canonical_uri("ShiJian/backups/a b.shijian-backup"),
            "/shijian-bucket/ShiJian/backups/a%20b.shijian-backup"
        );
        assert_eq!(
            path_style.display_target_url(),
            "http://127.0.0.1:9000/shijian-bucket/ShiJian/backups/"
        );

        let vhost = S3Creds::new(
            "https://oss-cn-hangzhou.aliyuncs.com:443",
            "oss-cn-hangzhou",
            "MyBucket",
            "ShiJian",
            "ak",
            "sk",
            false,
        )
        .unwrap();
        assert_eq!(vhost.host, "mybucket.oss-cn-hangzhou.aliyuncs.com");
        assert_eq!(vhost.bucket_canonical_uri(), "/");
        assert_eq!(
            vhost.object_canonical_uri("ShiJian/snap.shijian-backup"),
            "/ShiJian/snap.shijian-backup"
        );
        assert_eq!(
            vhost.display_target_url(),
            "https://mybucket.oss-cn-hangzhou.aliyuncs.com/ShiJian/"
        );
    }

    #[test]
    fn parse_list_objects_v2_filters_subdirs_and_handles_pagination() {
        let xml = r#"<?xml version="1.0" encoding="UTF-8"?>
        <ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/">
          <Name>test-bucket</Name>
          <Prefix>ShiJian/</Prefix>
          <IsTruncated>true</IsTruncated>
          <NextContinuationToken>tok-page-2</NextContinuationToken>
          <Contents>
            <Key>ShiJian/sub/nested.shijian-backup</Key>
            <Size>123</Size>
            <LastModified>2026-12-19T01:00:00.000Z</LastModified>
          </Contents>
          <Contents>
            <Key>ShiJian/readme.txt</Key>
            <Size>10</Size>
            <LastModified>2026-12-19T01:00:00.000Z</LastModified>
          </Contents>
          <Contents>
            <Key>ShiJian/shijian_work-pc_20261218T100000Z.shijian-backup</Key>
            <Size>1024</Size>
            <LastModified>2026-12-18T10:00:00.000Z</LastModified>
          </Contents>
          <Contents>
            <Key>ShiJian/shijian_home-pc_20261219T020000Z.shijian-backup</Key>
            <Size>2048</Size>
            <LastModified>2026-12-19T02:00:00.000Z</LastModified>
          </Contents>
        </ListBucketResult>"#;

        let (mut items, next_token) = parse_list_objects_v2_xml(xml, "ShiJian/").unwrap();
        sort_remote_backups(&mut items);

        assert_eq!(next_token.as_deref(), Some("tok-page-2"));
        assert_eq!(items.len(), 2);
        assert_eq!(items[0].file_name, "shijian_home-pc_20261219T020000Z.shijian-backup");
        assert_eq!(items[0].device_name, "home-pc");
        assert_eq!(items[0].size_bytes, 2048);
        assert_eq!(items[1].device_name, "work-pc");
    }

    #[test]
    fn parse_s3_error_maps_common_codes_without_leaking_secrets() {
        let body = r#"<Error><Code>SignatureDoesNotMatch</Code><Message>bad sig</Message></Error>"#;
        let err = parse_s3_error(403, body, "测试连接失败");
        let msg = err.to_string();
        assert!(msg.contains("签名不匹配"));
        assert!(msg.contains("SignatureDoesNotMatch"));
        assert!(msg.contains("Path-Style"));

        let no_bucket = r#"<Error><Code>NoSuchBucket</Code><Message>missing</Message></Error>"#;
        assert!(parse_s3_error(404, no_bucket, "列举失败")
            .to_string()
            .contains("Bucket 不存在"));
    }
}
