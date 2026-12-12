use std::collections::{HashMap, HashSet};

use chrono::{DateTime, Duration, NaiveDate, NaiveDateTime, Utc};
use chrono_tz::Tz;
use sqlx::{Row, SqlitePool};

use crate::error::AppError;
use crate::models::activity::WebActivitySegmentModel;
use crate::models::entity::EntityHoursModel;
use crate::services::config::ConfigService;
use crate::utils::{parse_timezone, tz_date_to_utc_range, tz_naive_to_utc};

pub struct WebSegmentsService;

impl WebSegmentsService {
    pub async fn get_day_web_segments(
        pool: &SqlitePool,
        config_service: &ConfigService,
        date: NaiveDate,
        tz_id: &str,
        usage_hours: &EntityHoursModel,
    ) -> Result<Vec<WebActivitySegmentModel>, AppError> {
        let tz = parse_timezone(tz_id);
        let (utc_start, utc_end) = tz_date_to_utc_range(date, &tz);

        let rows = sqlx::query(
            r#"
            SELECT
                seg.ID,
                seg.SegmentId,
                seg.SiteId,
                COALESCE(NULLIF(TRIM(s.Alias), ''), NULLIF(TRIM(s.Title), ''), s.Domain, '') AS SiteName,
                COALESCE(s.Domain, '') AS Domain,
                COALESCE(s.CategoryID, 0) AS CategoryId,
                c.Name AS CategoryName,
                u.Title AS PageTitle,
                seg.BrowserRef,
                seg.StartTime,
                seg.EndTime,
                seg.Duration
            FROM WebActivitySegments seg
            LEFT JOIN WebSiteModels s ON seg.SiteId = s.ID
            LEFT JOIN CategoryModels c ON s.CategoryID = c.ID
            LEFT JOIN WebUrlModels u ON seg.UrlId = u.ID
            WHERE seg.EndTime > ? AND seg.StartTime < ?
            ORDER BY seg.StartTime ASC, seg.ID ASC
            "#,
        )
        .bind(utc_start)
        .bind(utc_end)
        .fetch_all(pool)
        .await?;

        if rows.is_empty() {
            return Ok(Vec::new());
        }

        let domains: Vec<String> = rows
            .iter()
            .map(|r| r.get::<String, _>("Domain"))
            .filter(|d| !d.is_empty())
            .collect();
        let domain_refs: Vec<&str> = domains.iter().map(String::as_str).collect();
        let excluded_domains: HashSet<String> = config_service
            .get_excluded_domains(&domain_refs)
            .await
            .into_iter()
            .collect();

        let mut raw_segments = Vec::with_capacity(rows.len());
        for row in rows {
            let domain: String = row.get("Domain");
            if !domain.is_empty() && excluded_domains.contains(&domain) {
                continue;
            }
            let start_time: DateTime<Utc> = row.get("StartTime");
            let end_time: DateTime<Utc> = row.get("EndTime");
            let clipped_start = start_time.max(utc_start);
            let clipped_end = end_time.min(utc_end);
            let clipped_dur = (clipped_end - clipped_start).num_seconds();
            if clipped_dur <= 0 {
                continue;
            }
            let raw_dur: i64 = row.get("Duration");
            let effective_dur = raw_dur.min(clipped_dur).max(0);
            if effective_dur <= 0 {
                continue;
            }

            raw_segments.push(WebActivitySegmentModel {
                id: row.get("ID"),
                segment_id: row.get("SegmentId"),
                site_id: row.get("SiteId"),
                site_name: row.get("SiteName"),
                domain,
                category_id: row.get("CategoryId"),
                category_name: row.get("CategoryName"),
                title: row.get("PageTitle"),
                browser_ref: row.get("BrowserRef"),
                start_time: clipped_start,
                end_time: clipped_start + Duration::seconds(effective_dur),
                duration: effective_dur,
            });
        }

        Ok(apply_hourly_entity_budget(raw_segments, usage_hours, &tz))
    }
}

/// 将精确网页片段按 `/api/entity/hours` 算出的每小时互斥站点预算封顶，
/// 确保同一小时内任一站点（或合并站点组）精确片段累计时长不超过其互斥预算。
pub fn apply_hourly_entity_budget(
    segments: Vec<WebActivitySegmentModel>,
    usage_hours: &EntityHoursModel,
    tz: &Tz,
) -> Vec<WebActivitySegmentModel> {
    if segments.is_empty() {
        return segments;
    }

    let bucket_starts: Vec<DateTime<Utc>> = usage_hours
        .labels
        .iter()
        .filter_map(|label| parse_bucket_label(label, tz))
        .collect();
    if bucket_starts.is_empty() {
        return segments;
    }

    // 构建 site_id -> budget_key 映射（未合并站点用 "site:{id}"，合并站点组共享组 key）
    let mut site_to_budget_key: HashMap<i64, String> = HashMap::new();
    let mut budgets: HashMap<String, Vec<i64>> = HashMap::new();

    for row in &usage_hours.rows {
        if row.kind != "site" {
            continue;
        }
        budgets.insert(row.key.clone(), row.values.clone());
        if let Some(site_id) = parse_site_key(&row.key) {
            site_to_budget_key.insert(site_id, row.key.clone());
        }
        for member in &row.members {
            if let Some(site_id) = parse_site_key(&member.key) {
                site_to_budget_key.insert(site_id, row.key.clone());
            }
        }
    }

    // 计算每个 segment 在各小时桶中的原始秒数，以及每个 (budget_key, bucket_idx) 的总原始秒数
    let mut raw_totals: HashMap<(String, usize), i64> = HashMap::new();
    let mut per_seg_slices: Vec<Vec<(usize, i64)>> = Vec::with_capacity(segments.len());

    for seg in &segments {
        let mut slices = Vec::new();
        for (b_idx, &b_start) in bucket_starts.iter().enumerate() {
            let b_end = bucket_starts
                .get(b_idx + 1)
                .copied()
                .unwrap_or_else(|| b_start + Duration::hours(1));
            let ov_start = seg.start_time.max(b_start);
            let ov_end = seg.end_time.min(b_end);
            let ov_secs = (ov_end - ov_start).num_seconds();
            if ov_secs > 0 {
                slices.push((b_idx, ov_secs));
                if let Some(b_key) = site_to_budget_key.get(&seg.site_id) {
                    *raw_totals.entry((b_key.clone(), b_idx)).or_default() += ov_secs;
                }
            }
        }
        per_seg_slices.push(slices);
    }

    // 针对每个 (budget_key, bucket_idx) 超过预算的情况，按比例缩放并保留总和 <= budget
    let mut result = Vec::with_capacity(segments.len());
    let mut used_budget: HashMap<(String, usize), i64> = HashMap::new();

    for (idx, mut seg) in segments.into_iter().enumerate() {
        let slices = &per_seg_slices[idx];
        if slices.is_empty() {
            continue;
        }
        let Some(b_key) = site_to_budget_key.get(&seg.site_id).cloned() else {
            // 若在 entity 中已被完全合并/过滤且无站点预算（预算 = 0），过滤掉
            continue;
        };

        let mut capped_total = 0_i64;
        for &(b_idx, ov_secs) in slices {
            let budget = budgets
                .get(&b_key)
                .and_then(|vals| vals.get(b_idx))
                .copied()
                .unwrap_or(0)
                .max(0);
            if budget <= 0 {
                continue;
            }
            let raw_total = raw_totals
                .get(&(b_key.clone(), b_idx))
                .copied()
                .unwrap_or(ov_secs);
            let used = used_budget
                .entry((b_key.clone(), b_idx))
                .or_insert(0);
            let remaining = (budget - *used).max(0);
            if remaining == 0 {
                continue;
            }

            let granted = if raw_total <= budget {
                ov_secs.min(remaining)
            } else {
                let scaled = ((ov_secs as f64) * (budget as f64) / (raw_total as f64)).round() as i64;
                let min_one = if remaining > 0 && scaled == 0 && ov_secs > 0 { 1 } else { scaled };
                min_one.min(remaining)
            };

            *used += granted;
            capped_total += granted;
        }

        if capped_total <= 0 {
            continue;
        }

        seg.duration = capped_total.min(seg.duration);
        seg.end_time = seg.start_time + Duration::seconds(seg.duration);
        result.push(seg);
    }

    result
}

fn parse_site_key(key: &str) -> Option<i64> {
    key.strip_prefix("site:")?.parse::<i64>().ok()
}

fn parse_bucket_label(label: &str, tz: &Tz) -> Option<DateTime<Utc>> {
    if let Ok(dt) = DateTime::parse_from_rfc3339(label) {
        return Some(dt.with_timezone(&Utc));
    }
    if let Ok(naive) = NaiveDateTime::parse_from_str(label, "%Y-%m-%dT%H:%M:%S") {
        return Some(tz_naive_to_utc(naive, tz));
    }
    None
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::migrations;
    use crate::models::entity::EntityHoursRow;
    use crate::models::request::AddUrlBrowseTimeRequest;
    use crate::services::web_data::WebDataService;
    use sqlx::sqlite::SqliteConnectOptions;
    use std::str::FromStr;

    #[test]
    fn budget_cap_prevents_over_reporting_and_drops_zero_budget() {
        let tz = parse_timezone("Asia/Shanghai");
        let hour1 = DateTime::parse_from_rfc3339("2026-12-12T10:00:00+08:00").unwrap();
        let hour2 = DateTime::parse_from_rfc3339("2026-12-12T11:00:00+08:00").unwrap();

        let usage_hours = EntityHoursModel {
            labels: vec![hour1.to_rfc3339(), hour2.to_rfc3339()],
            rows: vec![EntityHoursRow {
                key: "site:1".to_string(),
                kind: "site".to_string(),
                name: "GitHub".to_string(),
                icon: None,
                category_id: 1,
                category_kind: "site".to_string(),
                category_name: Some("开发".to_string()),
                category_color: None,
                is_browser: false,
                values: vec![300, 0], // hour1 budget = 300s, hour2 budget = 0s
                members: vec![],
            }],
            browser_merged: false,
            bucket_count: 2,
        };

        let seg1_start = hour1.with_timezone(&Utc) + Duration::minutes(5);
        let seg2_start = hour1.with_timezone(&Utc) + Duration::minutes(20);
        let seg3_start = hour2.with_timezone(&Utc) + Duration::minutes(5);

        let segments = vec![
            WebActivitySegmentModel {
                id: 1,
                segment_id: "s1".to_string(),
                site_id: 1,
                site_name: "GitHub".to_string(),
                domain: "github.com".to_string(),
                category_id: 1,
                category_name: Some("开发".to_string()),
                title: Some("Repo 1".to_string()),
                browser_ref: Some("chrome".to_string()),
                start_time: seg1_start,
                end_time: seg1_start + Duration::seconds(300),
                duration: 300,
            },
            WebActivitySegmentModel {
                id: 2,
                segment_id: "s2".to_string(),
                site_id: 1,
                site_name: "GitHub".to_string(),
                domain: "github.com".to_string(),
                category_id: 1,
                category_name: Some("开发".to_string()),
                title: Some("Repo 2".to_string()),
                browser_ref: Some("chrome".to_string()),
                start_time: seg2_start,
                end_time: seg2_start + Duration::seconds(300),
                duration: 300,
            },
            WebActivitySegmentModel {
                id: 3,
                segment_id: "s3".to_string(),
                site_id: 1,
                site_name: "GitHub".to_string(),
                domain: "github.com".to_string(),
                category_id: 1,
                category_name: Some("开发".to_string()),
                title: Some("Zero budget hour".to_string()),
                browser_ref: Some("chrome".to_string()),
                start_time: seg3_start,
                end_time: seg3_start + Duration::seconds(120),
                duration: 120,
            },
        ];

        let capped = apply_hourly_entity_budget(segments, &usage_hours, &tz);
        assert_eq!(capped.len(), 2);
        let total_secs: i64 = capped.iter().map(|s| s.duration).sum();
        assert_eq!(total_secs, 300);
    }

    #[tokio::test]
    async fn segment_id_deduplicates_retries_across_browse_log_and_segments() {
        let pool = SqlitePool::connect_with(
            SqliteConnectOptions::from_str("sqlite::memory:")
                .unwrap()
                .foreign_keys(true),
        )
        .await
        .unwrap();
        migrations::run(&pool, "Asia/Shanghai").await.unwrap();

        let ts = DateTime::parse_from_rfc3339("2026-12-12T04:10:00Z")
            .unwrap()
            .with_timezone(&Utc);
        let req = AddUrlBrowseTimeRequest {
            url: "https://github.com/Purestblues/shijian".to_string(),
            title: Some("ShiJian Repo".to_string()),
            duration: 180,
            date_time: Some(ts),
            icon_url: None,
            browser: Some("chrome".to_string()),
            segment_id: Some("chrome-seg-001".to_string()),
        };

        WebDataService::add_url_browse_time(&pool, req.clone(), None)
            .await
            .unwrap();
        // Retry with same SegmentId must be idempotent
        WebDataService::add_url_browse_time(&pool, req, None)
            .await
            .unwrap();

        let seg_count: i64 = sqlx::query_scalar("SELECT COUNT(*) FROM WebActivitySegments")
            .fetch_one(&pool)
            .await
            .unwrap();
        let browse_sum: i64 = sqlx::query_scalar("SELECT SUM(Duration) FROM WebBrowseLogModels")
            .fetch_one(&pool)
            .await
            .unwrap();

        assert_eq!(seg_count, 1);
        assert_eq!(browse_sum, 180);

        pool.close().await;
    }
}
