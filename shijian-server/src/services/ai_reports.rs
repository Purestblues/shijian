use chrono::Utc;
use sqlx::{Row, SqlitePool};

use crate::error::AppError;
use crate::models::activity::{AiInsightReportModel, SaveAiInsightReportRequest};

pub struct AiReportsService;

impl AiReportsService {
    pub async fn get_report(
        pool: &SqlitePool,
        report_key: &str,
    ) -> Result<Option<AiInsightReportModel>, AppError> {
        let key = report_key.trim();
        if key.is_empty() {
            return Err(AppError::Business("报告 key 不能为空".to_string()));
        }

        let row = sqlx::query(
            r#"
            SELECT ID, ReportKey, ReportKind, StartDate, EndDate, TimeZone,
                   SourceFingerprint, SourceActiveSeconds, EngineId, EngineName, EngineKind,
                   SchemaVersion, ContentJson, GeneratedAtUtc, UpdatedAtUtc
            FROM AiInsightReports
            WHERE ReportKey = ?
            LIMIT 1
            "#,
        )
        .bind(key)
        .fetch_optional(pool)
        .await?;

        Ok(row.map(map_row))
    }

    pub async fn list_reports(
        pool: &SqlitePool,
        report_kind: Option<&str>,
        limit: i64,
    ) -> Result<Vec<AiInsightReportModel>, AppError> {
        let capped_limit = limit.clamp(1, 100);
        let rows = match report_kind.map(str::trim).filter(|k| !k.is_empty()) {
            Some(kind) => {
                sqlx::query(
                    r#"
                    SELECT ID, ReportKey, ReportKind, StartDate, EndDate, TimeZone,
                           SourceFingerprint, SourceActiveSeconds, EngineId, EngineName, EngineKind,
                           SchemaVersion, ContentJson, GeneratedAtUtc, UpdatedAtUtc
                    FROM AiInsightReports
                    WHERE ReportKind = ?
                    ORDER BY EndDate DESC, UpdatedAtUtc DESC
                    LIMIT ?
                    "#,
                )
                .bind(kind)
                .bind(capped_limit)
                .fetch_all(pool)
                .await?
            }
            None => {
                sqlx::query(
                    r#"
                    SELECT ID, ReportKey, ReportKind, StartDate, EndDate, TimeZone,
                           SourceFingerprint, SourceActiveSeconds, EngineId, EngineName, EngineKind,
                           SchemaVersion, ContentJson, GeneratedAtUtc, UpdatedAtUtc
                    FROM AiInsightReports
                    ORDER BY EndDate DESC, UpdatedAtUtc DESC
                    LIMIT ?
                    "#,
                )
                .bind(capped_limit)
                .fetch_all(pool)
                .await?
            }
        };

        Ok(rows.into_iter().map(map_row).collect())
    }

    pub async fn upsert_report(
        pool: &SqlitePool,
        req: &SaveAiInsightReportRequest,
    ) -> Result<AiInsightReportModel, AppError> {
        let key = req.report_key.trim();
        if key.is_empty() {
            return Err(AppError::Business("报告 key 不能为空".to_string()));
        }

        let kind = req.report_kind.trim();
        if kind != "daily" && kind != "weekly" && kind != "trend" {
            return Err(AppError::Business(
                "报告类型仅支持 daily / weekly / trend".to_string(),
            ));
        }

        if req.content_json.trim().is_empty() {
            return Err(AppError::Business("报告内容 JSON 不能为空".to_string()));
        }

        let now_utc = Utc::now().to_rfc3339_opts(chrono::SecondsFormat::Secs, false);
        let schema_ver = if req.schema_version <= 0 { 1 } else { req.schema_version };

        sqlx::query(
            r#"
            INSERT INTO AiInsightReports (
                ReportKey, ReportKind, StartDate, EndDate, TimeZone,
                SourceFingerprint, SourceActiveSeconds, EngineId, EngineName, EngineKind,
                SchemaVersion, ContentJson, GeneratedAtUtc, UpdatedAtUtc
            ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
            ON CONFLICT(ReportKey) DO UPDATE SET
                ReportKind = excluded.ReportKind,
                StartDate = excluded.StartDate,
                EndDate = excluded.EndDate,
                TimeZone = excluded.TimeZone,
                SourceFingerprint = excluded.SourceFingerprint,
                SourceActiveSeconds = excluded.SourceActiveSeconds,
                EngineId = excluded.EngineId,
                EngineName = excluded.EngineName,
                EngineKind = excluded.EngineKind,
                SchemaVersion = excluded.SchemaVersion,
                ContentJson = excluded.ContentJson,
                GeneratedAtUtc = excluded.GeneratedAtUtc,
                UpdatedAtUtc = excluded.UpdatedAtUtc
            "#,
        )
        .bind(key)
        .bind(kind)
        .bind(req.start_date.trim())
        .bind(req.end_date.trim())
        .bind(req.timezone.trim())
        .bind(req.source_fingerprint.trim())
        .bind(req.source_active_seconds.max(0))
        .bind(req.engine_id.trim())
        .bind(req.engine_name.trim())
        .bind(req.engine_kind.trim())
        .bind(schema_ver)
        .bind(&req.content_json)
        .bind(&now_utc)
        .bind(&now_utc)
        .execute(pool)
        .await?;

        Self::get_report(pool, key)
            .await?
            .ok_or_else(|| AppError::Business("读取刚保存的 AI 报告失败".to_string()))
    }

    pub async fn delete_report(pool: &SqlitePool, report_key: &str) -> Result<bool, AppError> {
        let key = report_key.trim();
        if key.is_empty() {
            return Err(AppError::Business("报告 key 不能为空".to_string()));
        }

        let res = sqlx::query("DELETE FROM AiInsightReports WHERE ReportKey = ?")
            .bind(key)
            .execute(pool)
            .await?;

        Ok(res.rows_affected() > 0)
    }
}

fn map_row(row: sqlx::sqlite::SqliteRow) -> AiInsightReportModel {
    AiInsightReportModel {
        id: row.get("ID"),
        report_key: row.get("ReportKey"),
        report_kind: row.get("ReportKind"),
        start_date: row.get("StartDate"),
        end_date: row.get("EndDate"),
        timezone: row.get("TimeZone"),
        source_fingerprint: row.get("SourceFingerprint"),
        source_active_seconds: row.get("SourceActiveSeconds"),
        engine_id: row.get("EngineId"),
        engine_name: row.get("EngineName"),
        engine_kind: row.get("EngineKind"),
        schema_version: row.get::<i64, _>("SchemaVersion") as i32,
        content_json: row.get("ContentJson"),
        generated_at_utc: row.get("GeneratedAtUtc"),
        updated_at_utc: row.get("UpdatedAtUtc"),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use sqlx::sqlite::SqlitePoolOptions;

    async fn setup_pool() -> SqlitePool {
        let pool = SqlitePoolOptions::new()
            .connect("sqlite::memory:")
            .await
            .unwrap();
        crate::migrations::run(&pool, "Asia/Shanghai").await.unwrap();
        pool
    }

    #[tokio::test]
    async fn upsert_list_and_delete_ai_reports_work() {
        let pool = setup_pool().await;

        let req = SaveAiInsightReportRequest {
            report_key: "daily:2026-12-12:Asia/Shanghai".to_string(),
            report_kind: "daily".to_string(),
            start_date: "2026-12-12".to_string(),
            end_date: "2026-12-12".to_string(),
            timezone: "Asia/Shanghai".to_string(),
            source_fingerprint: "fp-1".to_string(),
            source_active_seconds: 3600,
            engine_id: "openai-1".to_string(),
            engine_name: "DeepSeek".to_string(),
            engine_kind: "openai".to_string(),
            schema_version: 1,
            content_json: r#"{"headline":"专注研发"}"#.to_string(),
        };

        let saved = AiReportsService::upsert_report(&pool, &req).await.unwrap();
        assert_eq!(saved.report_key, req.report_key);
        assert_eq!(saved.source_active_seconds, 3600);

        let updated_req = SaveAiInsightReportRequest {
            source_fingerprint: "fp-2".to_string(),
            source_active_seconds: 5400,
            ..req.clone()
        };
        let updated = AiReportsService::upsert_report(&pool, &updated_req).await.unwrap();
        assert_eq!(updated.id, saved.id);
        assert_eq!(updated.source_active_seconds, 5400);

        let list = AiReportsService::list_reports(&pool, Some("daily"), 10).await.unwrap();
        assert_eq!(list.len(), 1);
        assert_eq!(list[0].source_fingerprint, "fp-2");

        assert!(AiReportsService::delete_report(&pool, &req.report_key).await.unwrap());
        assert!(AiReportsService::get_report(&pool, &req.report_key).await.unwrap().is_none());
    }
}
