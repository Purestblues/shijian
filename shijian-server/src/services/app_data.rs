use chrono::{DateTime, NaiveDate, Utc};
use sqlx::SqlitePool;
use std::collections::HashMap;
use tracing::{debug, info, warn};

use crate::error::AppError;
use crate::models::app::{AppJoinCols, AppModel, APP_JOIN_COLS_SQL};
use crate::models::entity::EntityLifetimeStatsModel;
use crate::models::request::{CreateAppRequest, UpdateAppRequest};
use crate::services::category::CategoryService;
use crate::utils::parse_timezone;

/// 根据按本地日期聚合后的每日秒数映射，汇总生涯指标。
pub(crate) fn aggregate_lifetime_stats(
    day_totals: &HashMap<NaiveDate, i64>,
    fallback_total_seconds: i64,
) -> EntityLifetimeStatsModel {
    let mut active_days = 0_i64;
    let mut log_total = 0_i64;
    let mut longest_day_seconds = 0_i64;
    let mut longest_day: Option<NaiveDate> = None;
    let mut first_day: Option<NaiveDate> = None;
    let mut last_day: Option<NaiveDate> = None;

    for (&date, &secs) in day_totals {
        if secs <= 0 {
            continue;
        }
        active_days += 1;
        log_total += secs;
        if secs > longest_day_seconds
            || (secs == longest_day_seconds && longest_day.map_or(true, |d| date > d))
        {
            longest_day_seconds = secs;
            longest_day = Some(date);
        }
        if first_day.map_or(true, |d| date < d) {
            first_day = Some(date);
        }
        if last_day.map_or(true, |d| date > d) {
            last_day = Some(date);
        }
    }

    EntityLifetimeStatsModel {
        total_seconds: log_total.max(fallback_total_seconds.max(0)),
        active_days,
        longest_day_seconds,
        longest_day_date: longest_day.map(|d| d.format("%Y-%m-%d").to_string()),
        first_used_date: first_day.map(|d| d.format("%Y-%m-%d").to_string()),
        last_used_date: last_day.map(|d| d.format("%Y-%m-%d").to_string()),
    }
}

pub struct AppDataService;

impl AppDataService {
    pub async fn get_all_apps(pool: &SqlitePool) -> Result<Vec<AppModel>, AppError> {
        debug!("get_all_apps");
        let sql = format!(
            "SELECT {cols} FROM AppModels a \
             LEFT JOIN CategoryModels c ON a.CategoryID = c.ID \
             ORDER BY a.ID",
            cols = APP_JOIN_COLS_SQL
        );
        let rows: Vec<AppJoinCols> = sqlx::query_as(&sql).fetch_all(pool).await?;

        Ok(rows
            .iter()
            .filter_map(AppJoinCols::to_app_model)
            .collect())
    }

    pub async fn get_app(pool: &SqlitePool, id: i64) -> Result<Option<AppModel>, AppError> {
        debug!("get_app: id={}", id);
        let sql = format!(
            "SELECT {cols} FROM AppModels a \
             LEFT JOIN CategoryModels c ON a.CategoryID = c.ID \
             WHERE a.ID = ?",
            cols = APP_JOIN_COLS_SQL
        );
        let row: Option<AppJoinCols> = sqlx::query_as(&sql)
            .bind(id)
            .fetch_optional(pool)
            .await?;

        Ok(row.and_then(|r| r.to_app_model()))
    }

    pub async fn get_app_by_name(
        pool: &SqlitePool,
        name: &str,
    ) -> Result<Option<AppModel>, AppError> {
        debug!("get_app_by_name: name={}", name);
        let sql = format!(
            "SELECT {cols} FROM AppModels a \
             LEFT JOIN CategoryModels c ON a.CategoryID = c.ID \
             WHERE a.Name = ?",
            cols = APP_JOIN_COLS_SQL
        );
        let row: Option<AppJoinCols> = sqlx::query_as(&sql)
            .bind(name)
            .fetch_optional(pool)
            .await?;

        Ok(row.and_then(|r| r.to_app_model()))
    }

    pub async fn create_app(
        pool: &SqlitePool,
        req: CreateAppRequest,
    ) -> Result<AppModel, AppError> {
        info!("create_app: name={}", req.name);
        let mut category_id = req.category_id;
        if category_id > 0 {
            let cat_exists: Option<(i64,)> = sqlx::query_as("SELECT ID FROM CategoryModels WHERE ID = ?")
                .bind(category_id)
                .fetch_optional(pool)
                .await?;
            if cat_exists.is_none() {
                warn!("create_app: category_id={} not found, fallback to system category", category_id);
                category_id = 0;
            }
        }
        let category_id = if category_id > 0 {
            category_id
        } else {
            match CategoryService::match_category_for_app(
                pool,
                &req.name,
                req.description.as_deref(),
                req.file.as_deref(),
                None,
            )
            .await
            {
                Some(id) => id,
                None => CategoryService::get_system_category_id(pool).await?,
            }
        };
        let id = sqlx::query(
            r#"
            INSERT INTO AppModels (Name, Description, File, IconFile, CategoryID, TotalTime)
            VALUES (?, ?, ?, ?, ?, 0)
            "#,
        )
        .bind(&req.name)
        .bind(&req.description)
        .bind(&req.file)
        .bind(&req.icon_file)
        .bind(category_id)
        .execute(pool)
        .await?
        .last_insert_rowid();

        Self::get_app(pool, id).await?.ok_or_else(|| {
            AppError::Internal("Failed to create app".to_string())
        })
    }

    pub async fn update_app(
        pool: &SqlitePool,
        id: i64,
        req: UpdateAppRequest,
    ) -> Result<(), AppError> {
        info!("update_app: id={}", id);
        let mut category_id = req.category_id;
        if category_id > 0 {
            let cat_exists: Option<(i64,)> = sqlx::query_as("SELECT ID FROM CategoryModels WHERE ID = ?")
                .bind(category_id)
                .fetch_optional(pool)
                .await?;
            if cat_exists.is_none() {
                warn!("update_app: category_id={} not found, fallback to system category", category_id);
                category_id = 0;
            }
        }
        let category_id = if category_id > 0 {
            category_id
        } else {
            CategoryService::get_system_category_id(pool).await?
        };
        let result = sqlx::query(
            r#"
            UPDATE AppModels
            SET Name = ?, Alias = ?, Description = ?, File = ?, IconFile = ?, CategoryID = ?
            WHERE ID = ?
            "#,
        )
        .bind(&req.name)
        .bind(&req.alias)
        .bind(&req.description)
        .bind(&req.file)
        .bind(&req.icon_file)
        .bind(category_id)
        .bind(id)
        .execute(pool)
        .await?;

        if result.rows_affected() == 0 {
            return Err(AppError::Business("应用不存在".to_string()));
        }

        Ok(())
    }

    pub async fn get_apps_by_category(
        pool: &SqlitePool,
        category_id: i64,
    ) -> Result<Vec<AppModel>, AppError> {
        debug!("get_apps_by_category: category_id={}", category_id);
        let sql = format!(
            "SELECT {cols} FROM AppModels a \
             LEFT JOIN CategoryModels c ON a.CategoryID = c.ID \
             WHERE a.CategoryID = ?",
            cols = APP_JOIN_COLS_SQL
        );
        let rows: Vec<AppJoinCols> = sqlx::query_as(&sql)
            .bind(category_id)
            .fetch_all(pool)
            .await?;

        Ok(rows
            .iter()
            .filter_map(AppJoinCols::to_app_model)
            .collect())
    }

    pub async fn get_app_lifetime_stats(
        pool: &SqlitePool,
        app_id: i64,
        timezone: &str,
    ) -> Result<EntityLifetimeStatsModel, AppError> {
        debug!("get_app_lifetime_stats: app_id={} tz={}", app_id, timezone);
        let stored_total: Option<i64> =
            sqlx::query_scalar("SELECT TotalTime FROM AppModels WHERE ID = ?")
                .bind(app_id)
                .fetch_optional(pool)
                .await?;
        let Some(app_total_time) = stored_total else {
            return Ok(EntityLifetimeStatsModel::default());
        };

        let tz = parse_timezone(timezone);
        let hour_rows: Vec<(DateTime<Utc>, i64)> = sqlx::query_as(
            "SELECT DataTime, Time FROM HoursLogModels WHERE AppModelID = ? AND Time > 0",
        )
        .bind(app_id)
        .fetch_all(pool)
        .await?;

        let mut day_totals: HashMap<NaiveDate, i64> = HashMap::new();
        for (utc_dt, secs) in hour_rows {
            let local_date = utc_dt.with_timezone(&tz).date_naive();
            *day_totals.entry(local_date).or_insert(0) += secs;
        }

        // 历史仅迁移日日志而无小时明细时回退 DailyLogModels
        if day_totals.is_empty() {
            let daily_rows: Vec<(NaiveDate, i64)> = sqlx::query_as(
                "SELECT Date, Time FROM DailyLogModels WHERE AppModelID = ? AND Time > 0",
            )
            .bind(app_id)
            .fetch_all(pool)
            .await?;
            for (date, secs) in daily_rows {
                *day_totals.entry(date).or_insert(0) += secs;
            }
        }

        Ok(aggregate_lifetime_stats(&day_totals, app_total_time))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::services::web_data::WebDataService;
    use sqlx::sqlite::SqlitePoolOptions;

    async fn setup_migrated_pool() -> SqlitePool {
        let pool = SqlitePoolOptions::new()
            .max_connections(1)
            .connect("sqlite::memory:")
            .await
            .expect("open in-memory sqlite");
        crate::migrations::run(&pool, "Asia/Shanghai")
            .await
            .expect("run migrations");
        pool
    }

    #[tokio::test]
    async fn app_and_site_lifetime_stats_aggregate_across_timezones_and_fallback() {
        let pool = setup_migrated_pool().await;

        let app_id: i64 = sqlx::query_scalar(
            "INSERT INTO AppModels (Name, Description, CategoryID, TotalTime) VALUES ('GameA', 'Game A', 1, 5400) RETURNING ID",
        )
        .fetch_one(&pool)
        .await
        .unwrap();

        // 2026-12-10 18:00 UTC -> 2026-12-11 02:00 Asia/Shanghai
        // 2026-12-11 10:00 UTC -> 2026-12-11 18:00 Asia/Shanghai (same day!)
        // 2026-12-12 04:00 UTC -> 2026-12-12 12:00 Asia/Shanghai
        for (ts, secs) in [
            ("2026-12-10T18:00:00Z", 1200_i64),
            ("2026-12-11T10:00:00Z", 2400_i64),
            ("2026-12-12T04:00:00Z", 1800_i64),
        ] {
            sqlx::query("INSERT INTO HoursLogModels (DataTime, AppModelID, Time) VALUES (?, ?, ?)")
                .bind(ts)
                .bind(app_id)
                .bind(secs)
                .execute(&pool)
                .await
                .unwrap();
        }

        let app_stats = AppDataService::get_app_lifetime_stats(&pool, app_id, "Asia/Shanghai")
            .await
            .unwrap();
        assert_eq!(app_stats.total_seconds, 5400);
        assert_eq!(app_stats.active_days, 2);
        assert_eq!(app_stats.longest_day_seconds, 3600);
        assert_eq!(app_stats.longest_day_date.as_deref(), Some("2026-12-11"));
        assert_eq!(app_stats.first_used_date.as_deref(), Some("2026-12-11"));
        assert_eq!(app_stats.last_used_date.as_deref(), Some("2026-12-12"));

        // App with only DailyLogModels fallback
        let legacy_app_id: i64 = sqlx::query_scalar(
            "INSERT INTO AppModels (Name, Description, CategoryID, TotalTime) VALUES ('Legacy', 'Legacy', 1, 9000) RETURNING ID",
        )
        .fetch_one(&pool)
        .await
        .unwrap();
        sqlx::query("INSERT INTO DailyLogModels (Date, AppModelID, Time) VALUES ('2025-05-01', ?, 4000), ('2025-05-03', ?, 5000)")
            .bind(legacy_app_id)
            .bind(legacy_app_id)
            .execute(&pool)
            .await
            .unwrap();
        let legacy_stats = AppDataService::get_app_lifetime_stats(&pool, legacy_app_id, "Asia/Shanghai")
            .await
            .unwrap();
        assert_eq!(legacy_stats.total_seconds, 9000);
        assert_eq!(legacy_stats.active_days, 2);
        assert_eq!(legacy_stats.longest_day_seconds, 5000);
        assert_eq!(legacy_stats.longest_day_date.as_deref(), Some("2025-05-03"));
        assert_eq!(legacy_stats.first_used_date.as_deref(), Some("2025-05-01"));

        // Website stats
        let site_id: i64 = sqlx::query_scalar(
            "INSERT INTO WebSiteModels (Title, Domain, CategoryID, Duration) VALUES ('Bilibili', 'bilibili.com', 1, 3000) RETURNING ID",
        )
        .fetch_one(&pool)
        .await
        .unwrap();
        let url_id: i64 = sqlx::query_scalar(
            "INSERT INTO WebUrlModels (Title, Url) VALUES ('Bilibili', 'https://www.bilibili.com/') RETURNING ID",
        )
        .fetch_one(&pool)
        .await
        .unwrap();
        for (ts, secs) in [
            ("2026-12-14T16:30:00Z", 1500_i64), // 2026-12-15 00:30 Shanghai
            ("2026-12-15T12:00:00Z", 1500_i64), // 2026-12-15 20:00 Shanghai
        ] {
            sqlx::query("INSERT INTO WebBrowseLogModels (UrlId, LogTime, Duration, SiteId) VALUES (?, ?, ?, ?)")
                .bind(url_id)
                .bind(ts)
                .bind(secs)
                .bind(site_id)
                .execute(&pool)
                .await
                .unwrap();
        }
        let site_stats = WebDataService::get_site_lifetime_stats(&pool, site_id, "Asia/Shanghai")
            .await
            .unwrap();
        assert_eq!(site_stats.total_seconds, 3000);
        assert_eq!(site_stats.active_days, 1);
        assert_eq!(site_stats.longest_day_seconds, 3000);
        assert_eq!(site_stats.longest_day_date.as_deref(), Some("2026-12-15"));

        // Unknown ID returns empty defaults
        let missing = AppDataService::get_app_lifetime_stats(&pool, 99999, "Asia/Shanghai")
            .await
            .unwrap();
        assert_eq!(missing, EntityLifetimeStatsModel::default());
    }
}
