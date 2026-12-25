use axum::{
    body::Bytes,
    extract::{DefaultBodyLimit, Extension, Query, State},
    http::{header, HeaderMap, HeaderValue, StatusCode},
    response::{IntoResponse, Response},
    routing::{get, post},
    Json, Router,
};
use base64::{engine::general_purpose::STANDARD as BASE64, Engine as _};
use serde::Deserialize;
use sqlx::SqlitePool;
use std::sync::Arc;

use crate::error::AppError;
use crate::plugins::PluginState;
use crate::response::ApiResponse;
use crate::services::backup::{
    BackupExportOptions, BackupImportResult, BackupInspectResult, BackupPaths, BackupService,
    ImportMode, RollbackItem,
};
use crate::services::config::ConfigService;
use crate::services::s3::{S3Service, S3SyncResult, S3TestRequest, S3TestResult};
use crate::services::webdav::{
    RemoteBackupItem, WebDavService, WebDavSyncResult, WebDavTestRequest, WebDavTestResult,
};
use crate::utils;
use crate::websocket_manager::WebSentryConfig;

const MAX_BACKUP_BODY_BYTES: usize = 512 * 1024 * 1024;
const BACKUP_PASSWORD_HEADER: &str = "x-shijian-backup-password";

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ExportQuery {
    #[serde(default = "default_true")]
    include_icons: bool,
    #[serde(default)]
    app_version: String,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ExportBackupRequest {
    #[serde(default = "default_true")]
    include_icons: bool,
    #[serde(default = "default_true")]
    include_config: bool,
    #[serde(default = "default_true")]
    include_plugin_registry: bool,
    #[serde(default)]
    include_cloud_backup_data: bool,
    #[serde(default)]
    password: Option<String>,
    #[serde(default)]
    app_version: String,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ImportQuery {
    mode: Option<String>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct RollbackRequest {
    file_name: String,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct WebDavSyncRequest {
    merge_on_sync: Option<bool>,
    app_version: Option<String>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct WebDavRestoreRequest {
    file_name: String,
    mode: Option<String>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct S3SyncRequest {
    merge_on_sync: Option<bool>,
    app_version: Option<String>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct S3RestoreRequest {
    file_name: String,
    mode: Option<String>,
}

fn default_true() -> bool {
    true
}

pub fn router() -> Router<SqlitePool> {
    let upload_routes = Router::new()
        .route("/api/data/backup/inspect", post(inspect_backup))
        .route("/api/data/backup/import", post(import_backup))
        .layer(DefaultBodyLimit::max(MAX_BACKUP_BODY_BYTES));

    Router::new()
        .route("/api/data/backup/export", get(export_backup).post(export_backup_post))
        .route("/api/data/backup/rollbacks", get(list_rollbacks))
        .route("/api/data/backup/rollback", post(rollback_backup))
        .route("/api/webdav/test", post(test_webdav))
        .route("/api/webdav/sync", post(sync_webdav))
        .route("/api/webdav/backups", get(list_webdav_backups))
        .route("/api/webdav/restore", post(restore_webdav_backup))
        .route("/api/s3/test", post(test_s3))
        .route("/api/s3/sync", post(sync_s3))
        .route("/api/s3/backups", get(list_s3_backups))
        .route("/api/s3/restore", post(restore_s3_backup))
        .merge(upload_routes)
}

fn extract_backup_password(headers: &HeaderMap) -> Result<Option<String>, AppError> {
    let Some(raw) = headers.get(BACKUP_PASSWORD_HEADER) else {
        return Ok(None);
    };
    let encoded = raw
        .to_str()
        .map_err(|_| AppError::Business("备份密码请求头格式无效".to_string()))?
        .trim();
    if encoded.is_empty() {
        return Ok(None);
    }
    let decoded = BASE64
        .decode(encoded)
        .map_err(|_| AppError::Business("备份密码请求头解码失败".to_string()))?;
    let pwd = String::from_utf8(decoded)
        .map_err(|_| AppError::Business("备份密码必须为有效 UTF-8".to_string()))?;
    if pwd.is_empty() {
        Ok(None)
    } else {
        Ok(Some(pwd))
    }
}

fn build_backup_download_response(bytes: Vec<u8>) -> Response {
    let filename = format!(
        "ShiJian_backup_{}.shijian-backup",
        chrono::Local::now().format("%Y%m%d_%H%M%S")
    );
    let disposition = format!("attachment; filename=\"{}\"", filename);

    let mut resp = (StatusCode::OK, bytes).into_response();
    let headers = resp.headers_mut();
    headers.insert(
        header::CONTENT_TYPE,
        HeaderValue::from_static("application/octet-stream"),
    );
    if let Ok(val) = HeaderValue::from_str(&disposition) {
        headers.insert(header::CONTENT_DISPOSITION, val);
    }
    resp
}

async fn export_backup(
    State(pool): State<SqlitePool>,
    Extension(paths): Extension<Arc<BackupPaths>>,
    Query(query): Query<ExportQuery>,
) -> Result<Response, AppError> {
    let (bytes, _manifest) = BackupService::export_archive(
        &pool,
        &paths,
        &query.app_version,
        query.include_icons,
    )
    .await?;
    Ok(build_backup_download_response(bytes))
}

async fn export_backup_post(
    State(pool): State<SqlitePool>,
    Extension(paths): Extension<Arc<BackupPaths>>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Extension(plugin_state): Extension<Arc<PluginState>>,
    Json(req): Json<ExportBackupRequest>,
) -> Result<Response, AppError> {
    let (bytes, _manifest) = BackupService::export_archive_with_options(
        &pool,
        &paths,
        Some(config_service.as_ref()),
        Some(plugin_state.as_ref()),
        BackupExportOptions {
            app_version: req.app_version,
            include_icons: req.include_icons,
            include_config: req.include_config,
            include_plugin_registry: req.include_plugin_registry,
            include_cloud_backup_data: req.include_cloud_backup_data,
            password: req.password,
        },
    )
    .await?;
    Ok(build_backup_download_response(bytes))
}

async fn inspect_backup(
    headers: HeaderMap,
    body: Bytes,
) -> Result<Json<ApiResponse<BackupInspectResult>>, AppError> {
    if body.is_empty() {
        return Err(AppError::Business("上传的备份文件为空".to_string()));
    }
    let password = extract_backup_password(&headers)?;
    let result = BackupService::inspect_archive_with_password(&body, password.as_deref()).await?;
    Ok(Json(ApiResponse::ok(result)))
}

async fn import_backup(
    State(pool): State<SqlitePool>,
    Extension(paths): Extension<Arc<BackupPaths>>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Extension(plugin_state): Extension<Arc<PluginState>>,
    Extension(web_sentry_tx): Extension<tokio::sync::watch::Sender<WebSentryConfig>>,
    headers: HeaderMap,
    Query(query): Query<ImportQuery>,
    body: Bytes,
) -> Result<Json<ApiResponse<BackupImportResult>>, AppError> {
    if body.is_empty() {
        return Err(AppError::Business("上传的备份文件为空".to_string()));
    }
    let mode = ImportMode::parse(query.mode.as_deref())?;
    let password = extract_backup_password(&headers)?;
    let tz_id = utils::host_timezone().name().to_string();
    let result = BackupService::import_archive_with_options(
        &pool,
        &paths,
        Some(config_service.as_ref()),
        Some(plugin_state.as_ref()),
        &body,
        mode,
        &tz_id,
        password.as_deref(),
    )
    .await?;
    if result.restored_config {
        if let Ok(cfg) = config_service.get_or_load().await {
            let _ = web_sentry_tx.send(WebSentryConfig {
                enabled: cfg.general.is_web_enabled,
                port: cfg.general.web_socket_port,
            });
        }
    }
    Ok(Json(ApiResponse::ok(result)))
}

async fn list_rollbacks(
    Extension(paths): Extension<Arc<BackupPaths>>,
) -> Result<Json<ApiResponse<Vec<RollbackItem>>>, AppError> {
    let items = BackupService::list_rollbacks(&paths).await?;
    Ok(Json(ApiResponse::ok(items)))
}

async fn rollback_backup(
    State(pool): State<SqlitePool>,
    Extension(paths): Extension<Arc<BackupPaths>>,
    Json(req): Json<RollbackRequest>,
) -> Result<Json<ApiResponse<BackupImportResult>>, AppError> {
    let tz_id = utils::host_timezone().name().to_string();
    let result = BackupService::rollback_from_file(&pool, &paths, &req.file_name, &tz_id).await?;
    Ok(Json(ApiResponse::ok(result)))
}

async fn test_webdav(
    Json(req): Json<WebDavTestRequest>,
) -> Result<Json<ApiResponse<WebDavTestResult>>, AppError> {
    let res = WebDavService::test_connection(req).await?;
    Ok(Json(ApiResponse::ok(res)))
}

async fn sync_webdav(
    State(pool): State<SqlitePool>,
    Extension(paths): Extension<Arc<BackupPaths>>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    req: Option<Json<WebDavSyncRequest>>,
) -> Result<Json<ApiResponse<WebDavSyncResult>>, AppError> {
    let (merge_override, app_ver) = match req {
        Some(Json(body)) => (
            body.merge_on_sync,
            body.app_version.unwrap_or_else(|| env!("CARGO_PKG_VERSION").to_string()),
        ),
        None => (None, env!("CARGO_PKG_VERSION").to_string()),
    };
    let tz_id = utils::host_timezone().name().to_string();
    let res = WebDavService::sync_now(&pool, &paths, &config_service, &app_ver, &tz_id, merge_override).await?;
    Ok(Json(ApiResponse::ok(res)))
}

async fn list_webdav_backups(
    Extension(config_service): Extension<Arc<ConfigService>>,
) -> Result<Json<ApiResponse<Vec<RemoteBackupItem>>>, AppError> {
    let cfg = config_service.get_or_load().await?;
    let items = WebDavService::list_backups(&cfg.webdav).await?;
    Ok(Json(ApiResponse::ok(items)))
}

async fn restore_webdav_backup(
    State(pool): State<SqlitePool>,
    Extension(paths): Extension<Arc<BackupPaths>>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Json(req): Json<WebDavRestoreRequest>,
) -> Result<Json<ApiResponse<BackupImportResult>>, AppError> {
    let cfg = config_service.get_or_load().await?;
    let mode = ImportMode::parse(req.mode.as_deref())?;
    let tz_id = utils::host_timezone().name().to_string();
    let res = WebDavService::restore_remote(&pool, &paths, &cfg.webdav, &req.file_name, mode, &tz_id).await?;
    Ok(Json(ApiResponse::ok(res)))
}

async fn test_s3(
    Json(req): Json<S3TestRequest>,
) -> Result<Json<ApiResponse<S3TestResult>>, AppError> {
    let res = S3Service::test_connection(req).await?;
    Ok(Json(ApiResponse::ok(res)))
}

async fn sync_s3(
    State(pool): State<SqlitePool>,
    Extension(paths): Extension<Arc<BackupPaths>>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    req: Option<Json<S3SyncRequest>>,
) -> Result<Json<ApiResponse<S3SyncResult>>, AppError> {
    let (merge_override, app_ver) = match req {
        Some(Json(body)) => (
            body.merge_on_sync,
            body.app_version.unwrap_or_else(|| env!("CARGO_PKG_VERSION").to_string()),
        ),
        None => (None, env!("CARGO_PKG_VERSION").to_string()),
    };
    let tz_id = utils::host_timezone().name().to_string();
    let res = S3Service::sync_now(&pool, &paths, &config_service, &app_ver, &tz_id, merge_override).await?;
    Ok(Json(ApiResponse::ok(res)))
}

async fn list_s3_backups(
    Extension(config_service): Extension<Arc<ConfigService>>,
) -> Result<Json<ApiResponse<Vec<RemoteBackupItem>>>, AppError> {
    let cfg = config_service.get_or_load().await?;
    let items = S3Service::list_backups(&cfg.s3).await?;
    Ok(Json(ApiResponse::ok(items)))
}

async fn restore_s3_backup(
    State(pool): State<SqlitePool>,
    Extension(paths): Extension<Arc<BackupPaths>>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Json(req): Json<S3RestoreRequest>,
) -> Result<Json<ApiResponse<BackupImportResult>>, AppError> {
    let cfg = config_service.get_or_load().await?;
    let mode = ImportMode::parse(req.mode.as_deref())?;
    let tz_id = utils::host_timezone().name().to_string();
    let res = S3Service::restore_remote(&pool, &paths, &cfg.s3, &req.file_name, mode, &tz_id).await?;
    Ok(Json(ApiResponse::ok(res)))
}
