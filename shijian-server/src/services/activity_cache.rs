use std::collections::HashMap;
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::{OnceLock, RwLock};
use std::time::{Duration, Instant};

use chrono::NaiveDate;

use crate::models::activity::{ActivityDayModel, ActivityInsightsModel};

const MAX_DAY_ENTRIES: usize = 64;
const MAX_INSIGHT_ENTRIES: usize = 16;
const TODAY_TTL: Duration = Duration::from_secs(5);
const PAST_DAY_TTL: Duration = Duration::from_secs(120);
const INSIGHTS_TTL: Duration = Duration::from_secs(60);

static DATA_VERSION: AtomicU64 = AtomicU64::new(1);

#[derive(Hash, PartialEq, Eq, Clone)]
struct DayKey {
    date: NaiveDate,
    timezone: String,
    revision: i64,
}

#[derive(Hash, PartialEq, Eq, Clone)]
struct InsightsKey {
    end_date: NaiveDate,
    timezone: String,
    days: i64,
}

struct CachedValue<T> {
    value: T,
    data_version: u64,
    expires_at: Instant,
    inserted_at: Instant,
}

struct CacheStore {
    days: HashMap<DayKey, CachedValue<ActivityDayModel>>,
    insights: HashMap<InsightsKey, CachedValue<ActivityInsightsModel>>,
}

static STORE: OnceLock<RwLock<CacheStore>> = OnceLock::new();

fn store() -> &'static RwLock<CacheStore> {
    STORE.get_or_init(|| {
        RwLock::new(CacheStore {
            days: HashMap::new(),
            insights: HashMap::new(),
        })
    })
}

pub fn current_data_version() -> u64 {
    DATA_VERSION.load(Ordering::Acquire)
}

pub fn invalidate_activity_cache() {
    DATA_VERSION.fetch_add(1, Ordering::AcqRel);
}

pub fn get_day(date: NaiveDate, timezone: &str, revision: i64) -> Option<ActivityDayModel> {
    let ver = current_data_version();
    let now = Instant::now();
    let key = DayKey {
        date,
        timezone: timezone.to_string(),
        revision,
    };

    let guard = store().read().ok()?;
    let entry = guard.days.get(&key)?;
    if entry.data_version == ver && entry.expires_at > now {
        return Some(entry.value.clone());
    }
    None
}

pub fn put_day(date: NaiveDate, timezone: &str, revision: i64, mut model: ActivityDayModel, is_today: bool) {
    // 实时状态不进缓存，由请求路径现取
    model.active_now = None;

    let ver = current_data_version();
    let now = Instant::now();
    let ttl = if is_today { TODAY_TTL } else { PAST_DAY_TTL };
    let key = DayKey {
        date,
        timezone: timezone.to_string(),
        revision,
    };

    if let Ok(mut guard) = store().write() {
        guard.days.retain(|_, v| v.data_version == ver && v.expires_at > now);
        if guard.days.len() >= MAX_DAY_ENTRIES && !guard.days.contains_key(&key) {
            if let Some(oldest_key) = guard
                .days
                .iter()
                .min_by_key(|(_, v)| v.inserted_at)
                .map(|(k, _)| k.clone())
            {
                guard.days.remove(&oldest_key);
            }
        }
        guard.days.insert(
            key,
            CachedValue {
                value: model,
                data_version: ver,
                expires_at: now + ttl,
                inserted_at: now,
            },
        );
    }
}

pub fn get_insights(end_date: NaiveDate, timezone: &str, days: i64) -> Option<ActivityInsightsModel> {
    let ver = current_data_version();
    let now = Instant::now();
    let key = InsightsKey {
        end_date,
        timezone: timezone.to_string(),
        days,
    };

    let guard = store().read().ok()?;
    let entry = guard.insights.get(&key)?;
    if entry.data_version == ver && entry.expires_at > now {
        return Some(entry.value.clone());
    }
    None
}

pub fn put_insights(end_date: NaiveDate, timezone: &str, days: i64, model: ActivityInsightsModel) {
    let ver = current_data_version();
    let now = Instant::now();
    let key = InsightsKey {
        end_date,
        timezone: timezone.to_string(),
        days,
    };

    if let Ok(mut guard) = store().write() {
        guard.insights.retain(|_, v| v.data_version == ver && v.expires_at > now);
        if guard.insights.len() >= MAX_INSIGHT_ENTRIES && !guard.insights.contains_key(&key) {
            if let Some(oldest_key) = guard
                .insights
                .iter()
                .min_by_key(|(_, v)| v.inserted_at)
                .map(|(k, _)| k.clone())
            {
                guard.insights.remove(&oldest_key);
            }
        }
        guard.insights.insert(
            key,
            CachedValue {
                value: model,
                data_version: ver,
                expires_at: now + INSIGHTS_TTL,
                inserted_at: now,
            },
        );
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::{Duration as ChronoDuration, TimeZone, Utc};
    use sqlx::{Row, SqlitePool};

    use crate::migrations;
    use crate::models::activity::{ActivityActiveNowModel, ActivityCoverageModel};
    use crate::models::entity::EntityHoursModel;
    use crate::services::config::ConfigService;
    use crate::services::data::DataService;

    #[test]
    fn cache_strips_active_now_and_invalidates_on_version_bump() {
        let date = NaiveDate::from_ymd_opt(2026, 12, 12).unwrap();
        let tz = "Asia/Shanghai";

        let model = ActivityDayModel {
            date,
            timezone: tz.to_string(),
            app_sessions: vec![],
            usage_hours: EntityHoursModel {
                labels: vec![],
                rows: vec![],
                bucket_count: 0,
                browser_merged: false,
            },
            revision: 3,
            can_undo: false,
            edits: vec![],
            web_segments: vec![],
            active_now: Some(ActivityActiveNowModel {
                app_name: "VS Code".to_string(),
                process_name: "Code".to_string(),
                category_id: 1,
                category_name: Some("开发".to_string()),
                started_at: Utc::now(),
                elapsed_seconds: 60,
            }),
            coverage: ActivityCoverageModel {
                state: "complete".to_string(),
                has_app_sessions: false,
                has_hourly_logs: false,
                has_daily_logs: false,
                has_web_segments: false,
                has_web_hourly: false,
                recorded_through: None,
                reasons: vec![],
            },
        };

        put_day(date, tz, 3, model, true);
        let hit = get_day(date, tz, 3).expect("cached day should hit");
        assert!(hit.active_now.is_none(), "cached entry must strip live active_now");
        assert!(get_day(date, tz, 4).is_none(), "mismatched revision should miss");

        invalidate_activity_cache();
        assert!(get_day(date, tz, 3).is_none(), "invalidate_activity_cache must evict entries");
    }

    #[tokio::test]
    async fn appsessions_range_query_uses_index_and_stays_fast_at_scale() {
        let pool = SqlitePool::connect("sqlite::memory:").await.unwrap();
        migrations::run(&pool, "Asia/Shanghai").await.unwrap();

        sqlx::query("INSERT INTO AppModels (ID, Name, CategoryID) VALUES (1, 'Code', 1)")
            .execute(&pool)
            .await
            .unwrap();

        // 批量插入 10,000 条跨 30 天会话，校验索引命中与查询耗时
        let base = Utc.with_ymd_and_hms(2026, 11, 15, 0, 0, 0).unwrap();
        let mut tx = pool.begin().await.unwrap();
        for i in 0..10_000_i64 {
            let start = base + ChronoDuration::minutes(i * 4);
            let end = start + ChronoDuration::seconds(180);
            sqlx::query(
                "INSERT INTO AppSessions (AppModelID, StartTime, EndTime, Duration) VALUES (1, ?1, ?2, 180)",
            )
            .bind(start)
            .bind(end)
            .execute(&mut *tx)
            .await
            .unwrap();
        }
        tx.commit().await.unwrap();

        let target_day = NaiveDate::from_ymd_opt(2026, 12, 1).unwrap();
        let day_start = target_day.and_hms_opt(0, 0, 0).unwrap();
        let day_end = target_day.succ_opt().unwrap().and_hms_opt(0, 0, 0).unwrap();

        let plan_rows = sqlx::query(
            "EXPLAIN QUERY PLAN \
             SELECT s.ID, s.AppModelID, s.StartTime, s.EndTime, s.Duration \
             FROM AppSessions s \
             WHERE s.StartTime >= ?1 AND s.StartTime < ?2 AND s.EndTime > ?3 \
             ORDER BY s.StartTime ASC",
        )
        .bind(base)
        .bind(base + ChronoDuration::days(1))
        .bind(base)
        .fetch_all(&pool)
        .await
        .unwrap();

        let plan_text: String = plan_rows
            .iter()
            .map(|r| r.get::<String, _>("detail"))
            .collect::<Vec<_>>()
            .join(" | ");
        assert!(
            plan_text.contains("USING INDEX idx_appsessions_start"),
            "expected AppSessions range query to use composite/start index, got: {plan_text}"
        );
        assert!(
            !plan_text.contains("SCAN AppSessions"),
            "range query must not full-scan AppSessions: {plan_text}"
        );

        let temp_dir = std::env::temp_dir().join(format!("shijian_cache_bench_{}", std::process::id()));
        let config_service = ConfigService::new(&temp_dir);

        let started = Instant::now();
        let sessions = DataService::get_activity_app_sessions(
            &pool,
            day_start,
            day_end,
            "Asia/Shanghai",
            &config_service,
        )
        .await
        .unwrap();
        let elapsed = started.elapsed();

        assert!(!sessions.is_empty(), "target day inside 10k fixture should return sessions");
        assert!(
            elapsed < Duration::from_millis(250),
            "single-day query over 10k rows took {:?}, expected < 250ms",
            elapsed
        );

        // 0 条命中边界
        let empty_day = NaiveDate::from_ymd_opt(2025, 1, 1).unwrap();
        let empty = DataService::get_activity_app_sessions(
            &pool,
            empty_day.and_hms_opt(0, 0, 0).unwrap(),
            empty_day.succ_opt().unwrap().and_hms_opt(0, 0, 0).unwrap(),
            "Asia/Shanghai",
            &config_service,
        )
        .await
        .unwrap();
        assert!(empty.is_empty());

        let _ = std::fs::remove_dir_all(&temp_dir);
    }
}
