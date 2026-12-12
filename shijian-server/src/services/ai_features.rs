use std::collections::{BTreeMap, HashMap, HashSet};

use chrono::{DateTime, Duration, NaiveDate, TimeZone, Timelike, Utc};
use chrono_tz::Tz;
use sha2::{Digest, Sha256};
use sqlx::{Row, SqlitePool};

use crate::error::AppError;
use crate::models::activity::{
    AiBaselineComparisonModel, AiBehaviorFeaturePackModel, AiCategoryComparisonModel,
    AiDailyPointFeatureModel, AiEntityFeatureModel, AiFocusBlockModel, AiTimeSlotFeatureModel,
    AiTitleCueModel,
};
use crate::models::log::AppSessionModel;
use crate::services::config::ConfigService;
use crate::services::data::DataService;
use crate::utils::{parse_timezone, tz_date_to_utc_range, tz_naive_to_utc};

const DEEP_FOCUS_GAP_TOLERANCE_SECS: i64 = 90;
const DEEP_FOCUS_MIN_SECONDS: i64 = 1500; // 25 分钟
const SWITCH_MAX_GAP_SECS: i64 = 900;
const SHORT_BURST_THRESHOLD_SECS: i64 = 60;
const VALID_DAY_MIN_SECONDS: i64 = 60;
const SLOTS: [&str; 4] = ["morning", "afternoon", "evening", "night"];

pub struct AiFeaturesService;

impl AiFeaturesService {
    pub async fn get_feature_pack(
        pool: &SqlitePool,
        config_service: &ConfigService,
        kind: &str,
        end_date: NaiveDate,
        tz_id: &str,
        days: Option<i64>,
    ) -> Result<AiBehaviorFeaturePackModel, AppError> {
        let normalized_kind = normalize_kind(kind);
        let tz = parse_timezone(tz_id);

        let (window_days, baseline_days) = match normalized_kind.as_str() {
            "daily" => (1i64, 7i64),
            "weekly" => (7i64, 7i64),
            _ => {
                let d = days.unwrap_or(14).clamp(7, 28);
                (d, d)
            }
        };

        let start_date = end_date - Duration::days(window_days - 1);
        let baseline_start = start_date - Duration::days(baseline_days);

        let current_start_local = start_date.and_hms_opt(0, 0, 0).unwrap();
        let current_end_local = (end_date + Duration::days(1)).and_hms_opt(0, 0, 0).unwrap();
        let baseline_start_local = baseline_start.and_hms_opt(0, 0, 0).unwrap();

        let current_sessions = DataService::get_activity_app_sessions(
            pool,
            current_start_local,
            current_end_local,
            tz_id,
            config_service,
        )
        .await?;

        let baseline_sessions = DataService::get_activity_app_sessions(
            pool,
            baseline_start_local,
            current_start_local,
            tz_id,
            config_service,
        )
        .await?;

        let mut pack = compute_features_from_sessions(
            &current_sessions,
            &baseline_sessions,
            &normalized_kind,
            start_date,
            end_date,
            baseline_start,
            tz_id,
            &tz,
        );

        let utc_start = tz_naive_to_utc(current_start_local, &tz);
        let utc_end = tz_naive_to_utc(current_end_local, &tz);

        pack.top_domains = load_top_domains(pool, config_service, utc_start, utc_end).await?;

        let cfg = config_service.load().await?;
        let mut sensitive_keywords: Vec<String> = cfg.ai_review.sensitive_keywords.clone();
        sensitive_keywords.extend(cfg.window_title.sensitive_keywords.iter().cloned());

        let mut cues = Vec::new();
        if cfg.ai_review.include_window_titles {
            let mut win_cues =
                load_window_title_cues(pool, utc_start, utc_end, &sensitive_keywords).await?;
            cues.append(&mut win_cues);
        }
        if cfg.ai_review.include_web_titles {
            let mut web_cues =
                load_web_title_cues(pool, config_service, utc_start, utc_end, &sensitive_keywords)
                    .await?;
            cues.append(&mut web_cues);
        }
        cues.sort_by(|a, b| b.seconds.cmp(&a.seconds));
        cues.truncate(20);
        pack.title_cues = cues;

        pack.source_fingerprint = compute_fingerprint(
            &pack,
            cfg.ai_review.include_window_titles,
            cfg.ai_review.include_web_titles,
        );

        Ok(pack)
    }
}

fn normalize_kind(raw: &str) -> String {
    match raw.trim().to_ascii_lowercase().as_str() {
        "weekly" => "weekly".to_string(),
        "trend" => "trend".to_string(),
        _ => "daily".to_string(),
    }
}

#[derive(Clone)]
struct LocalSlice {
    start_local: DateTime<Tz>,
    end_local: DateTime<Tz>,
    duration: i64,
    app_name: String,
    category_name: String,
}

#[derive(Default)]
struct WindowAgg {
    total_seconds: i64,
    first_minutes: Vec<i32>,
    last_minutes: Vec<i32>,
    active_days: i32,
    deep_focus_block_count: i32,
    deep_focus_seconds: i64,
    longest_focus_block: Option<AiFocusBlockModel>,
    context_switch_count: i32,
    short_burst_count: i32,
    hourly_seconds: [i64; 24],
    slot_seconds: HashMap<&'static str, i64>,
    slot_cat_seconds: HashMap<(&'static str, String), i64>,
    slot_switches: HashMap<&'static str, i32>,
    cat_seconds: HashMap<String, i64>,
    app_stats: HashMap<String, (String, i64, i32)>,
    daily_points: BTreeMap<NaiveDate, AiDailyPointFeatureModel>,
    first_ever_time: Option<DateTime<Tz>>,
    last_ever_time: Option<DateTime<Tz>>,
}

#[allow(clippy::too_many_arguments)]
pub(crate) fn compute_features_from_sessions(
    current_sessions: &[AppSessionModel],
    baseline_sessions: &[AppSessionModel],
    kind: &str,
    start_date: NaiveDate,
    end_date: NaiveDate,
    baseline_start: NaiveDate,
    tz_id: &str,
    tz: &Tz,
) -> AiBehaviorFeaturePackModel {
    let current_agg = aggregate_window(current_sessions, start_date, end_date, tz);
    let baseline_end = start_date - Duration::days(1);
    let baseline_agg = aggregate_window(baseline_sessions, baseline_start, baseline_end, tz);

    let active_days = current_agg.active_days;
    let avg_daily_seconds = if active_days > 0 {
        current_agg.total_seconds / active_days as i64
    } else {
        0
    };

    let switches_per_hour = if current_agg.total_seconds > 0 {
        let raw = current_agg.context_switch_count as f64
            / (current_agg.total_seconds as f64 / 3600.0);
        (raw * 10.0).round() / 10.0
    } else {
        0.0
    };

    let focus_score = compute_focus_score(
        current_agg.total_seconds,
        current_agg.deep_focus_seconds,
        switches_per_hour,
    );

    let baseline_switches_per_hour = if baseline_agg.total_seconds > 0 {
        baseline_agg.context_switch_count as f64 / (baseline_agg.total_seconds as f64 / 3600.0)
    } else {
        0.0
    };
    let baseline_focus_score = compute_focus_score(
        baseline_agg.total_seconds,
        baseline_agg.deep_focus_seconds,
        baseline_switches_per_hour,
    );

    let baseline_avg_daily = if baseline_agg.active_days > 0 {
        baseline_agg.total_seconds / baseline_agg.active_days as i64
    } else {
        0
    };

    let total_delta_percent = percent_delta(avg_daily_seconds, baseline_avg_daily);
    let first_shift = mean_diff(&current_agg.first_minutes, &baseline_agg.first_minutes);
    let last_shift = mean_diff(&current_agg.last_minutes, &baseline_agg.last_minutes);
    let focus_delta = if baseline_agg.total_seconds > 0 && current_agg.total_seconds > 0 {
        focus_score - baseline_focus_score
    } else {
        0
    };

    let slot_distribution = SLOTS
        .iter()
        .map(|&slot| {
            let active_seconds = current_agg.slot_seconds.get(slot).copied().unwrap_or(0);
            let top_category = current_agg
                .slot_cat_seconds
                .iter()
                .filter(|((s, _), _)| *s == slot)
                .max_by_key(|(_, secs)| *secs)
                .map(|((_, cat), _)| cat.clone())
                .unwrap_or_default();
            let switch_count = current_agg.slot_switches.get(slot).copied().unwrap_or(0);
            AiTimeSlotFeatureModel {
                slot: slot.to_string(),
                active_seconds,
                top_category,
                switch_count,
            }
        })
        .collect();

    let mut category_comparisons: Vec<AiCategoryComparisonModel> = current_agg
        .cat_seconds
        .iter()
        .map(|(name, &secs)| {
            let share = if current_agg.total_seconds > 0 {
                ((secs as f64 / current_agg.total_seconds as f64) * 1000.0).round() / 10.0
            } else {
                0.0
            };
            let current_per_day = if active_days > 0 {
                secs / active_days as i64
            } else {
                0
            };
            let base_secs = baseline_agg.cat_seconds.get(name).copied().unwrap_or(0);
            let base_per_day = if baseline_agg.active_days > 0 {
                base_secs / baseline_agg.active_days as i64
            } else {
                0
            };
            AiCategoryComparisonModel {
                name: name.clone(),
                active_seconds: secs,
                share_percent: share,
                baseline_avg_seconds: base_per_day,
                delta_percent: percent_delta(current_per_day, base_per_day),
            }
        })
        .collect();
    category_comparisons.sort_by(|a, b| b.active_seconds.cmp(&a.active_seconds));

    let mut top_apps: Vec<AiEntityFeatureModel> = current_agg
        .app_stats
        .into_iter()
        .map(|(name, (category, seconds, sessions))| AiEntityFeatureModel {
            name,
            category,
            seconds,
            sessions,
        })
        .collect();
    top_apps.sort_by(|a, b| b.seconds.cmp(&a.seconds));
    top_apps.truncate(12);

    let mut pack = AiBehaviorFeaturePackModel {
        report_kind: kind.to_string(),
        start_date: start_date.format("%Y-%m-%d").to_string(),
        end_date: end_date.format("%Y-%m-%d").to_string(),
        timezone: tz_id.to_string(),
        source_fingerprint: String::new(),
        total_active_seconds: current_agg.total_seconds,
        active_days,
        avg_daily_seconds,
        first_active_local_time: current_agg
            .first_ever_time
            .map(|dt| dt.format("%H:%M").to_string()),
        last_active_local_time: current_agg
            .last_ever_time
            .map(|dt| dt.format("%H:%M").to_string()),
        focus_score,
        deep_focus_block_count: current_agg.deep_focus_block_count,
        deep_focus_seconds: current_agg.deep_focus_seconds,
        longest_focus_block: current_agg.longest_focus_block,
        context_switch_count: current_agg.context_switch_count,
        switches_per_active_hour: switches_per_hour,
        short_burst_count: current_agg.short_burst_count,
        slot_distribution,
        hourly_seconds: current_agg.hourly_seconds.to_vec(),
        daily_series: current_agg.daily_points.into_values().collect(),
        category_comparisons,
        top_apps,
        top_domains: Vec::new(),
        baseline_comparison: AiBaselineComparisonModel {
            baseline_days: baseline_agg.active_days,
            baseline_avg_daily_seconds: baseline_avg_daily,
            total_delta_percent,
            first_active_shift_minutes: first_shift,
            last_active_shift_minutes: last_shift,
            focus_score_delta: focus_delta,
        },
        title_cues: Vec::new(),
    };

    pack.source_fingerprint = compute_fingerprint(&pack, false, false);
    pack
}

fn aggregate_window(
    sessions: &[AppSessionModel],
    start_date: NaiveDate,
    end_date: NaiveDate,
    tz: &Tz,
) -> WindowAgg {
    let mut agg = WindowAgg::default();

    let mut cur = start_date;
    while cur <= end_date {
        agg.daily_points.insert(
            cur,
            AiDailyPointFeatureModel {
                date: cur.format("%Y-%m-%d").to_string(),
                total_seconds: 0,
                deep_focus_seconds: 0,
                switch_count: 0,
                first_active_minute: None,
                last_active_minute: None,
                top_category: String::new(),
            },
        );
        cur += Duration::days(1);
    }

    let mut by_day: BTreeMap<NaiveDate, Vec<LocalSlice>> = BTreeMap::new();
    for s in sessions {
        let app_name = resolve_app_name(s);
        let category_name = resolve_category_name(s);

        let total_span = (s.end_time - s.start_time).num_seconds();
        if total_span <= 0 || s.duration <= 0 {
            continue;
        }
        let effective_end = s.start_time + Duration::seconds(s.duration.min(total_span));

        let mut slice_start_utc = s.start_time;
        while slice_start_utc < effective_end {
            let local_start = slice_start_utc.with_timezone(tz);
            let date = local_start.date_naive();
            let next_midnight_utc = tz_date_to_utc_range(date, tz).1;
            let slice_end_utc = effective_end.min(next_midnight_utc);
            let dur = (slice_end_utc - slice_start_utc).num_seconds();
            if dur > 0 && date >= start_date && date <= end_date {
                let end_local = slice_end_utc.with_timezone(tz);
                by_day.entry(date).or_default().push(LocalSlice {
                    start_local: local_start,
                    end_local,
                    duration: dur,
                    app_name: app_name.clone(),
                    category_name: category_name.clone(),
                });
            }
            if slice_end_utc <= slice_start_utc {
                break;
            }
            slice_start_utc = slice_end_utc;
        }
    }

    for (date, mut slices) in by_day {
        slices.sort_by_key(|sl| sl.start_local);

        let mut day_total = 0i64;
        let mut day_switches = 0i32;
        let mut day_cat_seconds: HashMap<String, i64> = HashMap::new();
        let mut day_first_min: Option<i32> = None;
        let mut day_last_min: Option<i32> = None;

        for (idx, sl) in slices.iter().enumerate() {
            agg.total_seconds += sl.duration;
            day_total += sl.duration;
            *agg.cat_seconds.entry(sl.category_name.clone()).or_insert(0) += sl.duration;
            *day_cat_seconds.entry(sl.category_name.clone()).or_insert(0) += sl.duration;

            let entry = agg
                .app_stats
                .entry(sl.app_name.clone())
                .or_insert_with(|| (sl.category_name.clone(), 0, 0));
            entry.1 += sl.duration;
            entry.2 += 1;

            if sl.duration < SHORT_BURST_THRESHOLD_SECS {
                agg.short_burst_count += 1;
            }

            let start_min = (sl.start_local.hour() * 60 + sl.start_local.minute()) as i32;
            let end_min = (sl.end_local.hour() * 60 + sl.end_local.minute()) as i32;
            day_first_min = Some(day_first_min.map_or(start_min, |m| m.min(start_min)));
            day_last_min = Some(day_last_min.map_or(end_min, |m| m.max(end_min)));

            if agg.first_ever_time.map_or(true, |t| sl.start_local < t) {
                agg.first_ever_time = Some(sl.start_local);
            }
            if agg.last_ever_time.map_or(true, |t| sl.end_local > t) {
                agg.last_ever_time = Some(sl.end_local);
            }

            let slot = slot_for_hour(sl.start_local.hour());
            *agg.slot_seconds.entry(slot).or_insert(0) += sl.duration;
            *agg.slot_cat_seconds
                .entry((slot, sl.category_name.clone()))
                .or_insert(0) += sl.duration;

            distribute_to_hours(sl.start_local, sl.end_local, &mut agg.hourly_seconds);

            if idx > 0 {
                let prev = &slices[idx - 1];
                let gap = (sl.start_local - prev.end_local).num_seconds();
                if gap <= SWITCH_MAX_GAP_SECS && prev.app_name != sl.app_name {
                    agg.context_switch_count += 1;
                    day_switches += 1;
                    *agg.slot_switches.entry(slot).or_insert(0) += 1;
                }
            }
        }

        // 计算当日连续深度专注块（同分类或同应用，间隔 <= 90s，累计 >= 25 分钟）
        let mut day_deep_seconds = 0i64;
        if !slices.is_empty() {
            let mut blk_start = slices[0].start_local;
            let mut blk_end = slices[0].end_local;
            let mut blk_dur = slices[0].duration;
            let mut blk_cat = slices[0].category_name.clone();
            let mut blk_app_secs: HashMap<String, i64> = HashMap::new();
            blk_app_secs.insert(slices[0].app_name.clone(), slices[0].duration);

            let finalize_block =
                |start: DateTime<Tz>,
                 end: DateTime<Tz>,
                 dur: i64,
                 cat: &str,
                 app_secs: &HashMap<String, i64>,
                 agg_ref: &mut WindowAgg,
                 day_deep_ref: &mut i64| {
                    if dur >= DEEP_FOCUS_MIN_SECONDS {
                        agg_ref.deep_focus_block_count += 1;
                        agg_ref.deep_focus_seconds += dur;
                        *day_deep_ref += dur;

                        let top_app = app_secs
                            .iter()
                            .max_by_key(|(_, v)| *v)
                            .map(|(k, _)| k.clone())
                            .unwrap_or_default();
                        let replace = agg_ref
                            .longest_focus_block
                            .as_ref()
                            .map_or(true, |b| dur > b.duration_seconds);
                        if replace {
                            agg_ref.longest_focus_block = Some(AiFocusBlockModel {
                                start: start.format("%H:%M").to_string(),
                                end: end.format("%H:%M").to_string(),
                                duration_seconds: dur,
                                category: cat.to_string(),
                                top_app,
                            });
                        }
                    }
                };

            for sl in slices.iter().skip(1) {
                let gap = (sl.start_local - blk_end).num_seconds();
                let same_topic =
                    sl.category_name == blk_cat || blk_app_secs.contains_key(&sl.app_name);
                if gap <= DEEP_FOCUS_GAP_TOLERANCE_SECS && same_topic {
                    blk_end = blk_end.max(sl.end_local);
                    blk_dur += sl.duration;
                    *blk_app_secs.entry(sl.app_name.clone()).or_insert(0) += sl.duration;
                } else {
                    finalize_block(
                        blk_start,
                        blk_end,
                        blk_dur,
                        &blk_cat,
                        &blk_app_secs,
                        &mut agg,
                        &mut day_deep_seconds,
                    );
                    blk_start = sl.start_local;
                    blk_end = sl.end_local;
                    blk_dur = sl.duration;
                    blk_cat = sl.category_name.clone();
                    blk_app_secs.clear();
                    blk_app_secs.insert(sl.app_name.clone(), sl.duration);
                }
            }
            finalize_block(
                blk_start,
                blk_end,
                blk_dur,
                &blk_cat,
                &blk_app_secs,
                &mut agg,
                &mut day_deep_seconds,
            );
        }

        if day_total >= VALID_DAY_MIN_SECONDS {
            agg.active_days += 1;
            if let Some(m) = day_first_min {
                agg.first_minutes.push(m);
            }
            if let Some(m) = day_last_min {
                agg.last_minutes.push(m);
            }
        }

        let top_cat = day_cat_seconds
            .into_iter()
            .max_by_key(|(_, secs)| *secs)
            .map(|(c, _)| c)
            .unwrap_or_default();

        if let Some(point) = agg.daily_points.get_mut(&date) {
            point.total_seconds = day_total;
            point.deep_focus_seconds = day_deep_seconds;
            point.switch_count = day_switches;
            point.first_active_minute = day_first_min;
            point.last_active_minute = day_last_min;
            point.top_category = top_cat;
        }
    }

    agg
}

fn resolve_app_name(session: &AppSessionModel) -> String {
    if let Some(app) = &session.app_model {
        if let Some(alias) = app.alias.as_deref().map(str::trim).filter(|s| !s.is_empty()) {
            return alias.to_string();
        }
        if let Some(name) = app.name.as_deref().map(str::trim).filter(|s| !s.is_empty()) {
            return name.to_string();
        }
    }
    format!("App#{}", session.app_model_id)
}

fn resolve_category_name(session: &AppSessionModel) -> String {
    if let Some(app) = &session.app_model {
        if let Some(cat) = &app.category {
            if let Some(name) = cat.name.as_deref().map(str::trim).filter(|s| !s.is_empty()) {
                return name.to_string();
            }
        }
    }
    "未分类".to_string()
}

fn slot_for_hour(hour: u32) -> &'static str {
    match hour {
        6..=11 => "morning",
        12..=17 => "afternoon",
        18..=23 => "evening",
        _ => "night",
    }
}

fn distribute_to_hours(start: DateTime<Tz>, end: DateTime<Tz>, hourly: &mut [i64; 24]) {
    let mut cursor = start;
    while cursor < end {
        let hour_idx = cursor.hour() as usize;
        let hour_end = cursor
            .date_naive()
            .and_hms_opt(cursor.hour(), 0, 0)
            .unwrap()
            + Duration::hours(1);
        let next_boundary = match hour_end.and_local_timezone(start.timezone()) {
            chrono::LocalResult::Single(dt) => dt,
            _ => cursor + Duration::hours(1),
        };
        let seg_end = end.min(next_boundary);
        let secs = (seg_end - cursor).num_seconds();
        if secs > 0 && hour_idx < 24 {
            hourly[hour_idx] += secs;
        }
        if seg_end <= cursor {
            break;
        }
        cursor = seg_end;
    }
}

fn compute_focus_score(total_seconds: i64, deep_seconds: i64, switches_per_hour: f64) -> i32 {
    if total_seconds <= 0 {
        return 0;
    }
    let deep_ratio = (deep_seconds as f64 / total_seconds as f64).clamp(0.0, 1.0);
    let deep_points = deep_ratio * 65.0;
    let continuity_points = (35.0 - switches_per_hour * 0.8).clamp(0.0, 35.0);
    (deep_points + continuity_points).round().clamp(0.0, 100.0) as i32
}

fn percent_delta(current: i64, baseline: i64) -> f64 {
    if baseline <= 0 {
        return 0.0;
    }
    let raw = ((current - baseline) as f64 / baseline as f64) * 100.0;
    (raw * 10.0).round() / 10.0
}

fn mean_diff(current: &[i32], baseline: &[i32]) -> i32 {
    if current.is_empty() || baseline.is_empty() {
        return 0;
    }
    let cur_avg = current.iter().map(|&v| v as f64).sum::<f64>() / current.len() as f64;
    let base_avg = baseline.iter().map(|&v| v as f64).sum::<f64>() / baseline.len() as f64;
    (cur_avg - base_avg).round() as i32
}

async fn load_top_domains(
    pool: &SqlitePool,
    config_service: &ConfigService,
    utc_start: DateTime<Utc>,
    utc_end: DateTime<Utc>,
) -> Result<Vec<AiEntityFeatureModel>, AppError> {
    let rows = sqlx::query(
        r#"
        SELECT
            COALESCE(NULLIF(TRIM(s.Alias), ''), s.Domain, '') AS SiteName,
            COALESCE(s.Domain, '') AS Domain,
            COALESCE(c.Name, '未分类') AS CategoryName,
            SUM(wb.Duration) AS TotalSeconds,
            COUNT(*) AS Hits
        FROM WebBrowseLogModels wb
        JOIN WebSiteModels s ON wb.SiteId = s.ID
        LEFT JOIN CategoryModels c ON s.CategoryID = c.ID
        WHERE wb.LogTime >= ? AND wb.LogTime < ? AND wb.Duration > 0
        GROUP BY s.ID
        ORDER BY TotalSeconds DESC
        LIMIT 30
        "#,
    )
    .bind(utc_start)
    .bind(utc_end)
    .fetch_all(pool)
    .await?;

    let domains: Vec<String> = rows
        .iter()
        .map(|r| r.get::<String, _>("Domain"))
        .filter(|d| !d.is_empty())
        .collect();
    let domain_refs: Vec<&str> = domains.iter().map(String::as_str).collect();
    let excluded: HashSet<String> = config_service
        .get_excluded_domains(&domain_refs)
        .await
        .into_iter()
        .collect();

    let mut result = Vec::new();
    for row in rows {
        let domain: String = row.get("Domain");
        if !domain.is_empty() && excluded.contains(&domain) {
            continue;
        }
        let name: String = row.get("SiteName");
        if name.trim().is_empty() {
            continue;
        }
        result.push(AiEntityFeatureModel {
            name,
            category: row.get("CategoryName"),
            seconds: row.get("TotalSeconds"),
            sessions: row.get::<i64, _>("Hits") as i32,
        });
        if result.len() >= 12 {
            break;
        }
    }
    Ok(result)
}

async fn load_window_title_cues(
    pool: &SqlitePool,
    utc_start: DateTime<Utc>,
    utc_end: DateTime<Utc>,
    keywords: &[String],
) -> Result<Vec<AiTitleCueModel>, AppError> {
    let rows = sqlx::query(
        r#"
        SELECT
            COALESCE(NULLIF(TRIM(a.Alias), ''), a.Name, '') AS AppName,
            w.StartTime,
            w.EndTime,
            w.Title
        FROM WindowTitleSegments w
        LEFT JOIN AppModels a ON w.AppModelID = a.ID
        WHERE w.EndTime > ? AND w.StartTime < ?
        "#,
    )
    .bind(utc_start)
    .bind(utc_end)
    .fetch_all(pool)
    .await?;

    let mut grouped: HashMap<(String, String), i64> = HashMap::new();
    for row in rows {
        let app: String = row.get("AppName");
        let raw_title: String = row.get("Title");
        let st: DateTime<Utc> = row.get("StartTime");
        let et: DateTime<Utc> = row.get("EndTime");
        let dur = (et.min(utc_end) - st.max(utc_start)).num_seconds().max(0);
        if dur <= 0 {
            continue;
        }
        let cleaned = redact_cue_title(&raw_title, keywords);
        if cleaned.is_empty() {
            continue;
        }
        *grouped.entry((app, cleaned)).or_insert(0) += dur;
    }

    let mut cues: Vec<AiTitleCueModel> = grouped
        .into_iter()
        .map(|((app, title), seconds)| AiTitleCueModel {
            source_type: "window".to_string(),
            app_or_domain: app,
            title,
            seconds,
        })
        .collect();
    cues.sort_by(|a, b| b.seconds.cmp(&a.seconds));
    cues.truncate(12);
    Ok(cues)
}

async fn load_web_title_cues(
    pool: &SqlitePool,
    config_service: &ConfigService,
    utc_start: DateTime<Utc>,
    utc_end: DateTime<Utc>,
    keywords: &[String],
) -> Result<Vec<AiTitleCueModel>, AppError> {
    let rows = sqlx::query(
        r#"
        SELECT
            COALESCE(s.Domain, '') AS Domain,
            COALESCE(u.Title, '') AS PageTitle,
            SUM(wb.Duration) AS TotalSeconds
        FROM WebBrowseLogModels wb
        JOIN WebSiteModels s ON wb.SiteId = s.ID
        JOIN WebUrlModels u ON wb.UrlId = u.ID
        WHERE wb.LogTime >= ? AND wb.LogTime < ? AND wb.Duration > 0
        GROUP BY s.Domain, u.Title
        ORDER BY TotalSeconds DESC
        LIMIT 30
        "#,
    )
    .bind(utc_start)
    .bind(utc_end)
    .fetch_all(pool)
    .await?;

    let domains: Vec<String> = rows
        .iter()
        .map(|r| r.get::<String, _>("Domain"))
        .filter(|d| !d.is_empty())
        .collect();
    let domain_refs: Vec<&str> = domains.iter().map(String::as_str).collect();
    let excluded: HashSet<String> = config_service
        .get_excluded_domains(&domain_refs)
        .await
        .into_iter()
        .collect();

    let mut grouped: HashMap<(String, String), i64> = HashMap::new();
    for row in rows {
        let domain: String = row.get("Domain");
        if !domain.is_empty() && excluded.contains(&domain) {
            continue;
        }
        let raw_title: String = row.get("PageTitle");
        let secs: i64 = row.get("TotalSeconds");
        let cleaned = redact_cue_title(&raw_title, keywords);
        if cleaned.is_empty() || secs <= 0 {
            continue;
        }
        *grouped.entry((domain, cleaned)).or_insert(0) += secs;
    }

    let mut cues: Vec<AiTitleCueModel> = grouped
        .into_iter()
        .map(|((domain, title), seconds)| AiTitleCueModel {
            source_type: "web".to_string(),
            app_or_domain: domain,
            title,
            seconds,
        })
        .collect();
    cues.sort_by(|a, b| b.seconds.cmp(&a.seconds));
    cues.truncate(12);
    Ok(cues)
}

pub(crate) fn redact_cue_title(raw: &str, keywords: &[String]) -> String {
    let mut text = raw.replace(['\r', '\n', '\t'], " ").trim().to_string();
    if text.is_empty() {
        return String::new();
    }

    // 移除潜在完整 URL 片段，只保留主题文字
    if let Some(pos) = text.find("http://").or_else(|| text.find("https://")) {
        text = text[..pos].trim().to_string();
    }
    if text.is_empty() {
        return String::new();
    }

    for kw in keywords {
        let trimmed = kw.trim();
        if trimmed.is_empty() {
            continue;
        }
        text = replace_case_insensitive(&text, trimmed, "[已遮蔽]");
    }

    let truncated: String = text.chars().take(60).collect();
    truncated.trim().to_string()
}

fn replace_case_insensitive(haystack: &str, needle: &str, replacement: &str) -> String {
    let lower_hay = haystack.to_lowercase();
    let lower_needle = needle.to_lowercase();
    if lower_needle.is_empty() || !lower_hay.contains(&lower_needle) {
        return haystack.to_string();
    }

    // 仅在字符边界安全（如 ASCII 或等长字节偏移）直接切片，否则逐字符回退避免 panic
    if haystack.len() == lower_hay.len() {
        let mut out = String::with_capacity(haystack.len());
        let mut last = 0;
        for (idx, _) in lower_hay.match_indices(&lower_needle) {
            out.push_str(&haystack[last..idx]);
            out.push_str(replacement);
            last = idx + lower_needle.len();
        }
        out.push_str(&haystack[last..]);
        return out;
    }

    haystack.replace(needle, replacement)
}

fn compute_fingerprint(
    pack: &AiBehaviorFeaturePackModel,
    include_win: bool,
    include_web: bool,
) -> String {
    let mut hasher = Sha256::new();
    hasher.update(pack.report_kind.as_bytes());
    hasher.update(pack.start_date.as_bytes());
    hasher.update(pack.end_date.as_bytes());
    hasher.update(pack.timezone.as_bytes());
    hasher.update(pack.total_active_seconds.to_le_bytes());
    hasher.update(pack.deep_focus_seconds.to_le_bytes());
    hasher.update(pack.context_switch_count.to_le_bytes());
    hasher.update([u8::from(include_win), u8::from(include_web)]);
    for app in &pack.top_apps {
        hasher.update(app.name.as_bytes());
        hasher.update(app.seconds.to_le_bytes());
    }
    for dom in &pack.top_domains {
        hasher.update(dom.name.as_bytes());
        hasher.update(dom.seconds.to_le_bytes());
    }
    for cue in &pack.title_cues {
        hasher.update(cue.source_type.as_bytes());
        hasher.update(cue.title.as_bytes());
        hasher.update(cue.seconds.to_le_bytes());
    }
    format!("{:x}", hasher.finalize())[..16].to_string()
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::models::app::AppModel;
    use crate::models::category::CategoryModel;
    use sqlx::sqlite::SqlitePoolOptions;

    fn make_session(
        id: i64,
        app_id: i64,
        app_name: &str,
        cat_name: &str,
        local_date: &str,
        start_hms: &str,
        duration_secs: i64,
        tz: &Tz,
    ) -> AppSessionModel {
        let naive = chrono::NaiveDateTime::parse_from_str(
            &format!("{local_date} {start_hms}"),
            "%Y-%m-%d %H:%M:%S",
        )
        .unwrap();
        let start_utc = tz.from_local_datetime(&naive).unwrap().with_timezone(&Utc);
        let end_utc = start_utc + Duration::seconds(duration_secs);
        AppSessionModel {
            id,
            app_model_id: app_id,
            start_time: start_utc,
            end_time: end_utc,
            duration: duration_secs,
            app_model: Some(AppModel {
                id: app_id,
                name: Some(app_name.to_string()),
                alias: None,
                description: None,
                file: None,
                category_id: 1,
                icon_file: None,
                total_time: duration_secs,
                publisher: None,
                category: Some(CategoryModel {
                    id: 1,
                    name: Some(cat_name.to_string()),
                    icon_file: None,
                    color: None,
                    is_directory_match: false,
                    directories: None,
                    is_system: false,
                    is_url_match: false,
                    url_patterns: None,
                }),
            }),
        }
    }

    #[test]
    fn computes_focus_blocks_switches_and_baseline_shift() {
        let tz = parse_timezone("Asia/Shanghai");
        let day = NaiveDate::from_ymd_opt(2026, 12, 12).unwrap();
        let baseline_day = NaiveDate::from_ymd_opt(2026, 12, 11).unwrap();

        // 09:00-09:20 VSCode (开发) + 30s 间隙 + 09:20:30-09:40:30 Code2 (开发) => 合并成 40m 深度专注块 (2400s)
        // 10:00:00-10:00:40 微信 (社交) => 短打断 (< 60s)
        let current = vec![
            make_session(1, 1, "VSCode", "开发", "2026-12-12", "09:00:00", 1200, &tz),
            make_session(2, 2, "Terminal", "开发", "2026-12-12", "09:20:30", 1200, &tz),
            make_session(3, 3, "微信", "社交", "2026-12-12", "10:00:00", 40, &tz),
        ];

        // 基线日 08:00 开始使用 (比今日 09:00 早 60 分钟)
        let baseline = vec![
            make_session(4, 1, "VSCode", "开发", "2026-12-11", "08:00:00", 1800, &tz),
        ];

        let pack = compute_features_from_sessions(
            &current,
            &baseline,
            "daily",
            day,
            day,
            baseline_day,
            "Asia/Shanghai",
            &tz,
        );

        assert_eq!(pack.total_active_seconds, 2440);
        assert_eq!(pack.deep_focus_block_count, 1);
        assert_eq!(pack.deep_focus_seconds, 2400);
        assert_eq!(pack.context_switch_count, 1); // VSCode -> Terminal is same window merge but Terminal counts as app switch? Wait: VSCode->Terminal gap 30s (switch=1), Terminal->微信 gap 1170s (>900s)
        assert_eq!(pack.short_burst_count, 1);
        assert_eq!(pack.first_active_local_time.as_deref(), Some("09:00"));
        assert_eq!(pack.baseline_comparison.first_active_shift_minutes, 60);
        assert!(pack.focus_score >= 60);
    }

    #[tokio::test]
    async fn title_cues_respect_default_opt_out_and_redact_sensitive_keywords() {
        let pool = SqlitePoolOptions::new()
            .connect("sqlite::memory:")
            .await
            .unwrap();
        crate::migrations::run(&pool, "Asia/Shanghai").await.unwrap();

        let temp_dir = std::env::temp_dir().join("shijian_test_ai_features_cfg");
        let cfg_svc = ConfigService::new(&temp_dir);
        // 插入一个 WindowTitleSegments
        sqlx::query("INSERT INTO AppModels (Name, CategoryID) VALUES ('Code', 1)")
            .execute(&pool)
            .await
            .unwrap();
        let app_id: i64 = sqlx::query_scalar("SELECT ID FROM AppModels LIMIT 1")
            .fetch_one(&pool)
            .await
            .unwrap();

        sqlx::query(
            "INSERT INTO WindowTitleSegments (AppModelID, StartTime, EndTime, Title, CreatedAt) VALUES (?, '2026-12-12T02:00:00+00:00', '2026-12-12T02:30:00+00:00', 'SecretProject salary.xlsx https://internal.corp/secret', '2026-12-12T02:30:00+00:00')",
        )
        .bind(app_id)
        .execute(&pool)
        .await
        .unwrap();

        let date = NaiveDate::from_ymd_opt(2026, 12, 12).unwrap();

        // 默认配置下 include_window_titles = false -> 不输出任何 title_cues
        let default_pack = AiFeaturesService::get_feature_pack(
            &pool,
            &cfg_svc,
            "daily",
            date,
            "Asia/Shanghai",
            None,
        )
        .await
        .unwrap();
        assert!(default_pack.title_cues.is_empty());

        // 测试脱敏函数本身：遮蔽关键词并剥离 URL
        let redacted = redact_cue_title(
            "SecretProject salary.xlsx https://internal.corp/secret",
            &["salary".to_string()],
        );
        assert!(!redacted.contains("salary"));
        assert!(!redacted.contains("https://"));
        assert!(redacted.contains("[已遮蔽]"));
    }
}
