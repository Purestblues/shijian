use chrono::{DateTime, Duration, NaiveDate, SecondsFormat, Utc};
use regex::RegexBuilder;
use sqlx::{Row, SqlitePool};

use crate::error::AppError;
use crate::models::activity::{WindowTitlePreviewResponse, WindowTitleSegmentModel};
use crate::services::config::ConfigService;
use crate::utils::{parse_timezone, tz_date_to_utc_range};

const MAX_TITLE_CHARS: usize = 200;
const MERGE_WINDOW_SECS: i64 = 120;

pub struct WindowTitleService;

impl WindowTitleService {
    pub fn evaluate_window_title(
        process_name: &str,
        raw_title: &str,
        enabled: bool,
        allowed_apps: &[String],
        sensitive_keywords: &[String],
        redaction_mode: &str,
    ) -> WindowTitlePreviewResponse {
        if !enabled {
            return WindowTitlePreviewResponse {
                allowed: false,
                action: "disabled".to_string(),
                matched_keywords: Vec::new(),
                result: None,
            };
        }

        let norm_proc = normalize_app_name(process_name);
        let is_allowed = !norm_proc.is_empty()
            && allowed_apps
                .iter()
                .map(|item| normalize_app_name(item))
                .any(|allowed| !allowed.is_empty() && allowed == norm_proc);

        if !is_allowed {
            return WindowTitlePreviewResponse {
                allowed: false,
                action: "blocked".to_string(),
                matched_keywords: Vec::new(),
                result: None,
            };
        }

        let sanitized = sanitize_title(raw_title);
        if sanitized.is_empty() {
            return WindowTitlePreviewResponse {
                allowed: true,
                action: "drop".to_string(),
                matched_keywords: Vec::new(),
                result: None,
            };
        }

        let mut matched_keywords = Vec::new();
        let mut redacted = sanitized.clone();

        for raw_kw in sensitive_keywords {
            let kw = raw_kw.trim();
            if kw.is_empty() {
                continue;
            }
            if let Ok(re) = RegexBuilder::new(&regex::escape(kw))
                .case_insensitive(true)
                .build()
            {
                if re.is_match(&sanitized) {
                    matched_keywords.push(kw.to_string());
                    redacted = re.replace_all(&redacted, "[REDACTED]").into_owned();
                }
            }
        }

        if matched_keywords.is_empty() {
            return WindowTitlePreviewResponse {
                allowed: true,
                action: "keep".to_string(),
                matched_keywords,
                result: Some(sanitized),
            };
        }

        if redaction_mode.trim().eq_ignore_ascii_case("drop") {
            return WindowTitlePreviewResponse {
                allowed: true,
                action: "drop".to_string(),
                matched_keywords,
                result: None,
            };
        }

        WindowTitlePreviewResponse {
            allowed: true,
            action: "mask".to_string(),
            matched_keywords,
            result: Some(redacted),
        }
    }

    pub async fn record_title_event(
        pool: &SqlitePool,
        config_service: &ConfigService,
        process_name: &str,
        raw_title: &str,
        timestamp_utc: DateTime<Utc>,
    ) -> Result<bool, AppError> {
        let config = config_service.load().await?;
        let wt = &config.window_title;
        if !wt.enabled {
            return Ok(false);
        }

        let eval = Self::evaluate_window_title(
            process_name,
            raw_title,
            wt.enabled,
            &wt.allowed_apps,
            &wt.sensitive_keywords,
            &wt.redaction_mode,
        );
        let Some(sanitized_title) = eval.result else {
            return Ok(false);
        };

        let norm_proc = normalize_app_name(process_name);
        let app_id: Option<i64> = sqlx::query_scalar(
            "SELECT ID FROM AppModels WHERE LOWER(Name) = ? OR LOWER(Name) = ? LIMIT 1",
        )
        .bind(&norm_proc)
        .bind(format!("{norm_proc}.exe"))
        .fetch_optional(pool)
        .await?;

        let Some(app_id) = app_id else {
            return Ok(false);
        };

        let ts_str = timestamp_utc.to_rfc3339_opts(SecondsFormat::Secs, true);
        let now_str = Utc::now().to_rfc3339_opts(SecondsFormat::Secs, true);

        let latest: Option<(i64, DateTime<Utc>, String)> = sqlx::query_as(
            "SELECT ID, EndTime, Title FROM WindowTitleSegments WHERE AppModelID = ? ORDER BY EndTime DESC, ID DESC LIMIT 1",
        )
        .bind(app_id)
        .fetch_optional(pool)
        .await?;

        let mut tx = pool.begin().await?;
        if let Some((prev_id, prev_end, prev_title)) = latest {
            let gap = (timestamp_utc - prev_end).num_seconds();
            if gap >= 0 && gap <= MERGE_WINDOW_SECS {
                if prev_title == sanitized_title {
                    sqlx::query("UPDATE WindowTitleSegments SET EndTime = ? WHERE ID = ?")
                        .bind(&ts_str)
                        .bind(prev_id)
                        .execute(&mut *tx)
                        .await?;
                    cleanup_expired_tx(&mut tx, wt.retention_days, timestamp_utc).await?;
                    tx.commit().await?;
                    return Ok(true);
                } else if timestamp_utc > prev_end {
                    sqlx::query("UPDATE WindowTitleSegments SET EndTime = ? WHERE ID = ?")
                        .bind(&ts_str)
                        .bind(prev_id)
                        .execute(&mut *tx)
                        .await?;
                }
            }
        }

        sqlx::query(
            "INSERT INTO WindowTitleSegments (AppModelID, StartTime, EndTime, Title, CreatedAt) VALUES (?, ?, ?, ?, ?)",
        )
        .bind(app_id)
        .bind(&ts_str)
        .bind(&ts_str)
        .bind(&sanitized_title)
        .bind(&now_str)
        .execute(&mut *tx)
        .await?;

        cleanup_expired_tx(&mut tx, wt.retention_days, timestamp_utc).await?;
        tx.commit().await?;
        Ok(true)
    }

    pub async fn get_day_titles(
        pool: &SqlitePool,
        config_service: &ConfigService,
        date: NaiveDate,
        tz_id: &str,
    ) -> Result<Vec<WindowTitleSegmentModel>, AppError> {
        let config = config_service.load().await?;
        if !config.window_title.enabled {
            return Ok(Vec::new());
        }

        let tz = parse_timezone(tz_id);
        let (utc_start, utc_end) = tz_date_to_utc_range(date, &tz);

        let rows = sqlx::query(
            r#"
            SELECT w.ID, w.AppModelID, COALESCE(a.Alias, a.Name, '') AS AppName, w.StartTime, w.EndTime, w.Title
            FROM WindowTitleSegments w
            LEFT JOIN AppModels a ON w.AppModelID = a.ID
            WHERE w.EndTime >= ? AND w.StartTime < ?
            ORDER BY w.StartTime ASC, w.ID ASC
            "#,
        )
        .bind(utc_start)
        .bind(utc_end)
        .fetch_all(pool)
        .await?;

        let mut result = Vec::with_capacity(rows.len());
        for row in rows {
            let start_time: DateTime<Utc> = row.get("StartTime");
            let end_time: DateTime<Utc> = row.get("EndTime");
            let clipped_start = start_time.max(utc_start);
            let clipped_end = end_time.min(utc_end);
            if clipped_end < clipped_start {
                continue;
            }
            result.push(WindowTitleSegmentModel {
                id: row.get("ID"),
                app_model_id: row.get("AppModelID"),
                app_name: row.get("AppName"),
                start_time: clipped_start,
                end_time: clipped_end,
                title: row.get("Title"),
            });
        }

        Ok(result)
    }

    pub async fn clear_titles(
        pool: &SqlitePool,
        start: Option<NaiveDate>,
        end: Option<NaiveDate>,
        tz_id: &str,
    ) -> Result<u64, AppError> {
        let affected = match (start, end) {
            (Some(s), Some(e)) => {
                let tz = parse_timezone(tz_id);
                let utc_start = tz_date_to_utc_range(s, &tz).0;
                let utc_end = tz_date_to_utc_range(e, &tz).1;
                sqlx::query(
                    "DELETE FROM WindowTitleSegments WHERE EndTime > ? AND StartTime < ?",
                )
                .bind(utc_start)
                .bind(utc_end)
                .execute(pool)
                .await?
                .rows_affected()
            }
            _ => sqlx::query("DELETE FROM WindowTitleSegments")
                .execute(pool)
                .await?
                .rows_affected(),
        };

        Ok(affected)
    }
}

async fn cleanup_expired_tx(
    tx: &mut sqlx::Transaction<'_, sqlx::Sqlite>,
    retention_days: i32,
    now_utc: DateTime<Utc>,
) -> Result<(), AppError> {
    let days = retention_days.clamp(1, 365) as i64;
    let cutoff = now_utc - Duration::days(days);
    sqlx::query("DELETE FROM WindowTitleSegments WHERE EndTime < ?")
        .bind(cutoff)
        .execute(&mut **tx)
        .await?;
    Ok(())
}

fn normalize_app_name(raw: &str) -> String {
    let lower = raw.trim().to_ascii_lowercase();
    lower
        .strip_suffix(".exe")
        .unwrap_or(&lower)
        .trim()
        .to_string()
}

fn sanitize_title(raw: &str) -> String {
    let mut collapsed = String::with_capacity(raw.len().min(MAX_TITLE_CHARS));
    let mut prev_space = true;
    for ch in raw.chars() {
        let normalized = if ch.is_control() || ch.is_whitespace() {
            ' '
        } else {
            ch
        };
        if normalized == ' ' {
            if !prev_space {
                collapsed.push(' ');
                prev_space = true;
            }
        } else {
            collapsed.push(normalized);
            prev_space = false;
        }
        if collapsed.chars().count() >= MAX_TITLE_CHARS {
            break;
        }
    }
    collapsed.trim().to_string()
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::migrations;
    use crate::models::config::ConfigModel;
    use sqlx::sqlite::SqliteConnectOptions;
    use std::str::FromStr;

    async fn setup_env() -> (SqlitePool, ConfigService, std::path::PathBuf) {
        let dir = std::env::temp_dir().join(format!(
            "shijian_wt_test_{}_{}",
            std::process::id(),
            Utc::now().timestamp_nanos_opt().unwrap_or(0)
        ));
        std::fs::create_dir_all(&dir).unwrap();
        let pool = SqlitePool::connect_with(
            SqliteConnectOptions::from_str("sqlite::memory:")
                .unwrap()
                .foreign_keys(true),
        )
        .await
        .unwrap();
        migrations::run(&pool, "Asia/Shanghai").await.unwrap();
        let cfg = ConfigService::new(&dir);
        (pool, cfg, dir)
    }

    #[test]
    fn evaluate_window_title_enforces_disabled_whitelist_and_redaction() {
        let disabled = WindowTitleService::evaluate_window_title(
            "code",
            "secret.rs - Visual Studio Code",
            false,
            &["code".to_string()],
            &[],
            "mask",
        );
        assert!(!disabled.allowed);
        assert_eq!(disabled.action, "disabled");
        assert!(disabled.result.is_none());

        let blocked = WindowTitleService::evaluate_window_title(
            "notepad",
            "notes.txt",
            true,
            &["code".to_string()],
            &[],
            "mask",
        );
        assert!(!blocked.allowed);
        assert_eq!(blocked.action, "blocked");

        let masked = WindowTitleService::evaluate_window_title(
            "Code.exe",
            "API_TOKEN=123 - Visual Studio Code",
            true,
            &["code".to_string()],
            &["api_token".to_string()],
            "mask",
        );
        assert!(masked.allowed);
        assert_eq!(masked.action, "mask");
        assert_eq!(
            masked.result.as_deref(),
            Some("[REDACTED]=123 - Visual Studio Code")
        );

        let dropped = WindowTitleService::evaluate_window_title(
            "code",
            "Bank Password Reset",
            true,
            &["code".to_string()],
            &["password".to_string()],
            "drop",
        );
        assert!(dropped.allowed);
        assert_eq!(dropped.action, "drop");
        assert!(dropped.result.is_none());
    }

    #[tokio::test]
    async fn record_query_disable_retention_and_clear_lifecycle() {
        let (pool, cfg_svc, dir) = setup_env().await;
        sqlx::query("INSERT INTO AppModels (Name, CategoryID) VALUES ('Code', 1)")
            .execute(&pool)
            .await
            .unwrap();

        let base = DateTime::parse_from_rfc3339("2026-12-12T04:00:00Z")
            .unwrap()
            .with_timezone(&Utc);

        // Default config has window_title.enabled = false -> nothing recorded
        let skipped = WindowTitleService::record_title_event(
            &pool,
            &cfg_svc,
            "Code",
            "main.rs - Taix",
            base,
        )
        .await
        .unwrap();
        assert!(!skipped);

        // Enable with whitelist + keyword
        let mut cfg = ConfigModel::default();
        cfg.window_title.enabled = true;
        cfg.window_title.allowed_apps = vec!["code".to_string()];
        cfg.window_title.sensitive_keywords = vec!["secret".to_string()];
        cfg.window_title.redaction_mode = "mask".to_string();
        cfg.window_title.retention_days = 7;
        cfg_svc.save(&cfg).await.unwrap();

        // Insert expired event 10 days earlier
        let expired_ts = base - Duration::days(10);
        assert!(WindowTitleService::record_title_event(
            &pool,
            &cfg_svc,
            "Code",
            "old.rs",
            expired_ts,
        )
        .await
        .unwrap());

        // Insert today's events: same title extends, new title seals and starts next segment
        assert!(WindowTitleService::record_title_event(
            &pool,
            &cfg_svc,
            "Code",
            "secret_file.rs",
            base,
        )
        .await
        .unwrap());
        assert!(WindowTitleService::record_title_event(
            &pool,
            &cfg_svc,
            "Code",
            "secret_file.rs",
            base + Duration::seconds(60),
        )
        .await
        .unwrap());
        assert!(WindowTitleService::record_title_event(
            &pool,
            &cfg_svc,
            "Code",
            "lib.rs",
            base + Duration::seconds(90),
        )
        .await
        .unwrap());

        let day = NaiveDate::from_ymd_opt(2026, 12, 12).unwrap();
        let segments = WindowTitleService::get_day_titles(&pool, &cfg_svc, day, "Asia/Shanghai")
            .await
            .unwrap();
        assert_eq!(segments.len(), 2);
        assert_eq!(segments[0].title, "[REDACTED]_file.rs");
        assert_eq!(segments[0].end_time, base + Duration::seconds(90));
        assert_eq!(segments[1].title, "lib.rs");

        // Expired segment was cleaned up automatically
        let total_rows: i64 = sqlx::query_scalar("SELECT COUNT(*) FROM WindowTitleSegments")
            .fetch_one(&pool)
            .await
            .unwrap();
        assert_eq!(total_rows, 2);

        // Disabling immediately stops returning historical titles
        cfg.window_title.enabled = false;
        cfg_svc.save(&cfg).await.unwrap();
        let after_disable =
            WindowTitleService::get_day_titles(&pool, &cfg_svc, day, "Asia/Shanghai")
                .await
                .unwrap();
        assert!(after_disable.is_empty());

        // Clear all deletes rows
        let deleted = WindowTitleService::clear_titles(&pool, None, None, "Asia/Shanghai")
            .await
            .unwrap();
        assert_eq!(deleted, 2);

        pool.close().await;
        let _ = std::fs::remove_dir_all(&dir);
    }
}
