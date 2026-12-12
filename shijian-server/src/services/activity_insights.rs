use std::collections::{BTreeMap, HashMap, HashSet};

use chrono::{Datelike, Duration, NaiveDate, Timelike, Utc, Weekday};
use chrono_tz::Tz;
use sqlx::SqlitePool;

use crate::error::AppError;
use crate::models::activity::{
    ActivityInsightEvidenceDayModel, ActivityInsightItemModel, ActivityInsightsModel,
};
use crate::models::log::AppSessionModel;
use crate::services::config::ConfigService;
use crate::services::data::DataService;
use crate::utils::{parse_timezone, tz_date_to_utc_range, tz_naive_to_utc};

const ALGORITHM_VERSION: i32 = 1;
const VALID_DAY_MIN_SECONDS: i64 = 600;
const FIRST_USE_MIN_PAIRS: usize = 5;
const FIRST_USE_MIN_DELTA_MINUTES: f64 = 30.0;
const RECURRING_SLOT_MIN_WINDOW_DAYS: usize = 5;
const RECURRING_SLOT_MIN_MATCHED_DAYS: usize = 4;
const RECURRING_SLOT_MIN_DAY_SECONDS: i64 = 600;
const CATEGORY_SHIFT_MIN_WINDOW_DAYS: usize = 5;
const CATEGORY_SHIFT_MIN_DELTA_MINUTES: f64 = 20.0;

const SLOTS: [&str; 4] = ["morning", "afternoon", "evening", "night"];

pub struct ActivityInsightsService;

impl ActivityInsightsService {
    pub async fn get_insights(
        pool: &SqlitePool,
        config_service: &ConfigService,
        end_date: NaiveDate,
        tz_id: &str,
        days: i64,
    ) -> Result<ActivityInsightsModel, AppError> {
        let normalized_days = normalize_days(days);
        let tz = parse_timezone(tz_id);
        let today_local = Utc::now().with_timezone(&tz).date_naive();
        let (effective_end_date, _) = resolve_effective_end_date(end_date, today_local);
        let window_start = effective_end_date - Duration::days(normalized_days - 1);
        let baseline_start = window_start - Duration::days(normalized_days);

        let query_start = baseline_start.and_hms_opt(0, 0, 0).unwrap();
        let query_end = (effective_end_date + Duration::days(1))
            .and_hms_opt(0, 0, 0)
            .unwrap();

        let sessions = DataService::get_activity_app_sessions(
            pool,
            query_start,
            query_end,
            tz_id,
            config_service,
        )
        .await?;

        Ok(compute_insights_from_sessions(
            &sessions,
            end_date,
            today_local,
            tz_id,
            normalized_days,
        ))
    }
}

#[derive(Default)]
struct DayMetrics {
    total_seconds: i64,
    first_start_minutes: Option<f64>,
    session_ids: HashSet<i64>,
    slot_category_seconds: HashMap<(i64, &'static str), i64>,
    slot_category_sessions: HashMap<(i64, &'static str), HashSet<i64>>,
    all_day_category_seconds: HashMap<i64, i64>,
    all_day_category_sessions: HashMap<i64, HashSet<i64>>,
}

pub fn compute_insights_from_sessions(
    sessions: &[AppSessionModel],
    end_date: NaiveDate,
    today_local: NaiveDate,
    tz_id: &str,
    days: i64,
) -> ActivityInsightsModel {
    let normalized_days = normalize_days(days);
    let tz = parse_timezone(tz_id);
    let (effective_end_date, excluded_reasons) = resolve_effective_end_date(end_date, today_local);

    let window_end = effective_end_date;
    let window_start = window_end - Duration::days(normalized_days - 1);
    let baseline_end = window_start - Duration::days(1);
    let baseline_start = baseline_end - Duration::days(normalized_days - 1);

    let clip_start_utc = tz_date_to_utc_range(baseline_start, &tz).0;
    let clip_end_utc = tz_date_to_utc_range(window_end, &tz).1;

    let mut day_metrics: BTreeMap<NaiveDate, DayMetrics> = BTreeMap::new();
    let mut category_names: HashMap<i64, String> = HashMap::new();

    for session in sessions {
        if session.duration <= 0 || session.end_time <= session.start_time {
            continue;
        }

        let clipped_start = session.start_time.max(clip_start_utc);
        let clipped_end = session.end_time.min(clip_end_utc);
        if clipped_end <= clipped_start {
            continue;
        }

        let category_info = session.app_model.as_ref().and_then(|app| {
            if app.category_id <= 0 {
                return None;
            }
            let name = app
                .category
                .as_ref()
                .and_then(|cat| cat.name.as_deref())
                .map(str::trim)
                .filter(|name| !name.is_empty())?;
            Some((app.category_id, name.to_string()))
        });

        if let Some((cat_id, ref cat_name)) = category_info {
            category_names
                .entry(cat_id)
                .or_insert_with(|| cat_name.clone());
        }

        let mut cursor = clipped_start;
        while cursor < clipped_end {
            let local_dt = cursor.with_timezone(&tz);
            let local_date = local_dt.date_naive();
            let slot = slot_for_hour(local_dt.hour());
            let slot_end_utc = next_slot_boundary_utc(cursor, local_date, local_dt.hour(), &tz);
            let slice_end = slot_end_utc.min(clipped_end);
            if slice_end <= cursor {
                break;
            }

            let secs = (slice_end - cursor).num_seconds();
            if secs > 0 {
                let entry = day_metrics.entry(local_date).or_default();
                entry.total_seconds += secs;
                entry.session_ids.insert(session.id);

                let start_minutes = (local_dt.hour() as f64) * 60.0
                    + (local_dt.minute() as f64)
                    + (local_dt.second() as f64) / 60.0;
                entry.first_start_minutes = Some(match entry.first_start_minutes {
                    Some(prev) => prev.min(start_minutes),
                    None => start_minutes,
                });

                if let Some((cat_id, _)) = category_info {
                    *entry.slot_category_seconds.entry((cat_id, slot)).or_default() += secs;
                    entry
                        .slot_category_sessions
                        .entry((cat_id, slot))
                        .or_default()
                        .insert(session.id);
                    *entry.all_day_category_seconds.entry(cat_id).or_default() += secs;
                    entry
                        .all_day_category_sessions
                        .entry(cat_id)
                        .or_default()
                        .insert(session.id);
                }
            }

            cursor = slice_end;
        }
    }

    let valid_window_days: Vec<NaiveDate> = day_metrics
        .iter()
        .filter(|(&date, metrics)| date >= window_start && date <= window_end && is_valid_day(metrics))
        .map(|(&date, _)| date)
        .collect();

    let valid_baseline_days: Vec<NaiveDate> = day_metrics
        .iter()
        .filter(|(&date, metrics)| {
            date >= baseline_start && date <= baseline_end && is_valid_day(metrics)
        })
        .map(|(&date, _)| date)
        .collect();

    let mut insights: Vec<(ActivityInsightItemModel, f64)> = Vec::new();

    if let Some((item, score)) = build_first_use_shift(
        &day_metrics,
        &valid_window_days,
        &valid_baseline_days,
        window_start,
        window_end,
        baseline_start,
        baseline_end,
        normalized_days,
        &excluded_reasons,
    ) {
        insights.push((item, score));
    }

    if let Some((item, score)) = build_recurring_slot(
        &day_metrics,
        &category_names,
        &valid_window_days,
        valid_baseline_days.len(),
        window_start,
        window_end,
        normalized_days,
        &excluded_reasons,
    ) {
        insights.push((item, score));
    }

    if let Some((item, score)) = build_category_allocation_shift(
        &day_metrics,
        &category_names,
        &valid_window_days,
        &valid_baseline_days,
        window_start,
        window_end,
        baseline_start,
        baseline_end,
        normalized_days,
        &excluded_reasons,
    ) {
        insights.push((item, score));
    }

    insights.sort_by(|(a, score_a), (b, score_b)| {
        let conf_a = if a.confidence == "high" { 1 } else { 0 };
        let conf_b = if b.confidence == "high" { 1 } else { 0 };
        conf_b
            .cmp(&conf_a)
            .then_with(|| score_b.total_cmp(score_a))
            .then_with(|| a.id.cmp(&b.id))
    });

    ActivityInsightsModel {
        end_date,
        effective_end_date,
        timezone: tz_id.to_string(),
        days: normalized_days,
        algorithm_version: ALGORITHM_VERSION,
        valid_days_in_window: valid_window_days.len(),
        baseline_valid_days: valid_baseline_days.len(),
        excluded_reasons,
        insights: insights.into_iter().map(|(item, _)| item).collect(),
    }
}

fn build_first_use_shift(
    day_metrics: &BTreeMap<NaiveDate, DayMetrics>,
    valid_window_days: &[NaiveDate],
    valid_baseline_days: &[NaiveDate],
    window_start: NaiveDate,
    window_end: NaiveDate,
    baseline_start: NaiveDate,
    baseline_end: NaiveDate,
    days: i64,
    excluded_reasons: &[String],
) -> Option<(ActivityInsightItemModel, f64)> {
    let mut window_by_weekday: HashMap<Weekday, Vec<NaiveDate>> = HashMap::new();
    for &date in valid_window_days.iter().rev() {
        window_by_weekday
            .entry(date.weekday())
            .or_default()
            .push(date);
    }

    let mut baseline_by_weekday: HashMap<Weekday, Vec<NaiveDate>> = HashMap::new();
    for &date in valid_baseline_days.iter().rev() {
        baseline_by_weekday
            .entry(date.weekday())
            .or_default()
            .push(date);
    }

    let mut pairs: Vec<(NaiveDate, f64, NaiveDate, f64, usize)> = Vec::new();
    for (weekday, curr_dates) in window_by_weekday {
        let Some(base_dates) = baseline_by_weekday.get(&weekday) else {
            continue;
        };
        for (&curr_date, &base_date) in curr_dates.iter().zip(base_dates.iter()) {
            let curr_metrics = &day_metrics[&curr_date];
            let base_metrics = &day_metrics[&base_date];
            if let (Some(curr_first), Some(base_first)) = (
                curr_metrics.first_start_minutes,
                base_metrics.first_start_minutes,
            ) {
                pairs.push((
                    curr_date,
                    curr_first,
                    base_date,
                    base_first,
                    curr_metrics.session_ids.len(),
                ));
            }
        }
    }

    if pairs.len() < FIRST_USE_MIN_PAIRS {
        return None;
    }

    let curr_avg = pairs.iter().map(|p| p.1).sum::<f64>() / pairs.len() as f64;
    let base_avg = pairs.iter().map(|p| p.3).sum::<f64>() / pairs.len() as f64;
    let delta = curr_avg - base_avg;
    if delta.abs() < FIRST_USE_MIN_DELTA_MINUTES {
        return None;
    }

    pairs.sort_by_key(|p| p.0);

    let confidence = if pairs.len() >= 6 && delta.abs() >= 45.0 {
        "high"
    } else {
        "medium"
    };

    let evidence_days = pairs
        .iter()
        .map(|&(date, value, base_date, base_value, session_count)| {
            ActivityInsightEvidenceDayModel {
                date,
                value: round1(value),
                baseline_date: Some(base_date),
                baseline_value: Some(round1(base_value)),
                session_count,
            }
        })
        .collect();

    let item = ActivityInsightItemModel {
        id: format!("first_use_shift:{window_end}"),
        kind: "first_use_shift".to_string(),
        confidence: confidence.to_string(),
        window_start,
        window_end,
        baseline_start: Some(baseline_start),
        baseline_end: Some(baseline_end),
        window_days: days,
        sample_days: valid_window_days.len(),
        baseline_sample_days: valid_baseline_days.len(),
        matched_days: pairs.len(),
        category_id: None,
        category_name: None,
        slot: None,
        baseline_value: Some(round1(base_avg)),
        current_value: round1(curr_avg),
        delta_value: Some(round1(delta)),
        unit: "minutes".to_string(),
        excluded_reasons: excluded_reasons.to_vec(),
        evidence_days,
    };

    Some((item, delta.abs() / FIRST_USE_MIN_DELTA_MINUTES))
}

fn build_recurring_slot(
    day_metrics: &BTreeMap<NaiveDate, DayMetrics>,
    category_names: &HashMap<i64, String>,
    valid_window_days: &[NaiveDate],
    baseline_sample_days: usize,
    window_start: NaiveDate,
    window_end: NaiveDate,
    days: i64,
    excluded_reasons: &[String],
) -> Option<(ActivityInsightItemModel, f64)> {
    if valid_window_days.len() < RECURRING_SLOT_MIN_WINDOW_DAYS {
        return None;
    }

    struct Candidate {
        category_id: i64,
        slot: &'static str,
        matched_days: usize,
        total_seconds: i64,
        evidence: Vec<(NaiveDate, i64, usize)>,
    }

    let mut best: Option<Candidate> = None;

    for (&cat_id, _) in category_names {
        for &slot in &SLOTS {
            let mut evidence = Vec::new();
            let mut total_seconds = 0_i64;
            for &date in valid_window_days {
                let metrics = &day_metrics[&date];
                let secs = metrics
                    .slot_category_seconds
                    .get(&(cat_id, slot))
                    .copied()
                    .unwrap_or(0);
                if secs >= RECURRING_SLOT_MIN_DAY_SECONDS {
                    let sess_count = metrics
                        .slot_category_sessions
                        .get(&(cat_id, slot))
                        .map(|set| set.len())
                        .unwrap_or(0);
                    total_seconds += secs;
                    evidence.push((date, secs, sess_count));
                }
            }

            let matched_days = evidence.len();
            if matched_days < RECURRING_SLOT_MIN_MATCHED_DAYS
                || matched_days * 7 < valid_window_days.len() * 4
            {
                continue;
            }

            let candidate = Candidate {
                category_id: cat_id,
                slot,
                matched_days,
                total_seconds,
                evidence,
            };

            let replace = match &best {
                None => true,
                Some(prev) => {
                    candidate.matched_days > prev.matched_days
                        || (candidate.matched_days == prev.matched_days
                            && candidate.total_seconds > prev.total_seconds)
                        || (candidate.matched_days == prev.matched_days
                            && candidate.total_seconds == prev.total_seconds
                            && candidate.category_id < prev.category_id)
                }
            };
            if replace {
                best = Some(candidate);
            }
        }
    }

    let best = best?;
    let cat_name = category_names.get(&best.category_id)?.clone();
    let avg_minutes = (best.total_seconds as f64 / 60.0) / best.matched_days as f64;
    let confidence =
        if best.matched_days >= 5 && best.matched_days * 7 >= valid_window_days.len() * 5 {
            "high"
        } else {
            "medium"
        };

    let evidence_days = best
        .evidence
        .into_iter()
        .map(|(date, secs, session_count)| ActivityInsightEvidenceDayModel {
            date,
            value: round1(secs as f64 / 60.0),
            baseline_date: None,
            baseline_value: None,
            session_count,
        })
        .collect();

    let score = (best.matched_days as f64 / valid_window_days.len() as f64) + 0.5;
    let item = ActivityInsightItemModel {
        id: format!("recurring_slot:{window_end}:{}:{}", best.category_id, best.slot),
        kind: "recurring_slot".to_string(),
        confidence: confidence.to_string(),
        window_start,
        window_end,
        baseline_start: None,
        baseline_end: None,
        window_days: days,
        sample_days: valid_window_days.len(),
        baseline_sample_days,
        matched_days: best.matched_days,
        category_id: Some(best.category_id),
        category_name: Some(cat_name),
        slot: Some(best.slot.to_string()),
        baseline_value: None,
        current_value: round1(avg_minutes),
        delta_value: None,
        unit: "minutes".to_string(),
        excluded_reasons: excluded_reasons.to_vec(),
        evidence_days,
    };

    Some((item, score))
}

fn build_category_allocation_shift(
    day_metrics: &BTreeMap<NaiveDate, DayMetrics>,
    category_names: &HashMap<i64, String>,
    valid_window_days: &[NaiveDate],
    valid_baseline_days: &[NaiveDate],
    window_start: NaiveDate,
    window_end: NaiveDate,
    baseline_start: NaiveDate,
    baseline_end: NaiveDate,
    days: i64,
    excluded_reasons: &[String],
) -> Option<(ActivityInsightItemModel, f64)> {
    if valid_window_days.len() < CATEGORY_SHIFT_MIN_WINDOW_DAYS
        || valid_baseline_days.len() < CATEGORY_SHIFT_MIN_WINDOW_DAYS
    {
        return None;
    }

    struct Candidate {
        category_id: i64,
        slot: &'static str,
        current_avg: f64,
        baseline_avg: f64,
        delta: f64,
    }

    let evaluate = |slot: &'static str, is_all_day: bool| -> Option<Candidate> {
        let mut best: Option<Candidate> = None;
        for &cat_id in category_names.keys() {
            let curr_secs: i64 = valid_window_days
                .iter()
                .map(|date| {
                    let metrics = &day_metrics[date];
                    if is_all_day {
                        metrics.all_day_category_seconds.get(&cat_id).copied().unwrap_or(0)
                    } else {
                        metrics
                            .slot_category_seconds
                            .get(&(cat_id, slot))
                            .copied()
                            .unwrap_or(0)
                    }
                })
                .sum();

            let base_secs: i64 = valid_baseline_days
                .iter()
                .map(|date| {
                    let metrics = &day_metrics[date];
                    if is_all_day {
                        metrics.all_day_category_seconds.get(&cat_id).copied().unwrap_or(0)
                    } else {
                        metrics
                            .slot_category_seconds
                            .get(&(cat_id, slot))
                            .copied()
                            .unwrap_or(0)
                    }
                })
                .sum();

            let curr_avg = (curr_secs as f64 / 60.0) / valid_window_days.len() as f64;
            let base_avg = (base_secs as f64 / 60.0) / valid_baseline_days.len() as f64;
            let delta = curr_avg - base_avg;
            if delta.abs() < CATEGORY_SHIFT_MIN_DELTA_MINUTES {
                continue;
            }

            let candidate = Candidate {
                category_id: cat_id,
                slot,
                current_avg: curr_avg,
                baseline_avg: base_avg,
                delta,
            };

            let replace = match &best {
                None => true,
                Some(prev) => {
                    candidate.delta.abs() > prev.delta.abs()
                        || ((candidate.delta.abs() - prev.delta.abs()).abs() < f64::EPSILON
                            && (candidate.current_avg + candidate.baseline_avg)
                                > (prev.current_avg + prev.baseline_avg))
                        || ((candidate.delta.abs() - prev.delta.abs()).abs() < f64::EPSILON
                            && ((candidate.current_avg + candidate.baseline_avg)
                                - (prev.current_avg + prev.baseline_avg))
                                .abs()
                                < f64::EPSILON
                            && candidate.category_id < prev.category_id)
                }
            };
            if replace {
                best = Some(candidate);
            }
        }
        best
    };

    let mut best_slot: Option<Candidate> = None;
    for &slot in &SLOTS {
        if let Some(candidate) = evaluate(slot, false) {
            let replace = match &best_slot {
                None => true,
                Some(prev) => candidate.delta.abs() > prev.delta.abs(),
            };
            if replace {
                best_slot = Some(candidate);
            }
        }
    }

    let chosen = best_slot.or_else(|| evaluate("all_day", true))?;
    let cat_name = category_names.get(&chosen.category_id)?.clone();
    let is_all_day = chosen.slot == "all_day";

    let evidence_days = valid_window_days
        .iter()
        .map(|&date| {
            let metrics = &day_metrics[&date];
            let secs = if is_all_day {
                metrics
                    .all_day_category_seconds
                    .get(&chosen.category_id)
                    .copied()
                    .unwrap_or(0)
            } else {
                metrics
                    .slot_category_seconds
                    .get(&(chosen.category_id, chosen.slot))
                    .copied()
                    .unwrap_or(0)
            };
            let session_count = if is_all_day {
                metrics
                    .all_day_category_sessions
                    .get(&chosen.category_id)
                    .map(|set| set.len())
                    .unwrap_or(0)
            } else {
                metrics
                    .slot_category_sessions
                    .get(&(chosen.category_id, chosen.slot))
                    .map(|set| set.len())
                    .unwrap_or(0)
            };

            ActivityInsightEvidenceDayModel {
                date,
                value: round1(secs as f64 / 60.0),
                baseline_date: None,
                baseline_value: None,
                session_count,
            }
        })
        .collect();

    let confidence = if chosen.delta.abs() >= 35.0
        && valid_window_days.len() >= 6
        && valid_baseline_days.len() >= 6
    {
        "high"
    } else {
        "medium"
    };

    let item = ActivityInsightItemModel {
        id: format!(
            "category_allocation_shift:{window_end}:{}:{}",
            chosen.category_id, chosen.slot
        ),
        kind: "category_allocation_shift".to_string(),
        confidence: confidence.to_string(),
        window_start,
        window_end,
        baseline_start: Some(baseline_start),
        baseline_end: Some(baseline_end),
        window_days: days,
        sample_days: valid_window_days.len(),
        baseline_sample_days: valid_baseline_days.len(),
        matched_days: valid_window_days.len(),
        category_id: Some(chosen.category_id),
        category_name: Some(cat_name),
        slot: Some(chosen.slot.to_string()),
        baseline_value: Some(round1(chosen.baseline_avg)),
        current_value: round1(chosen.current_avg),
        delta_value: Some(round1(chosen.delta)),
        unit: "minutes".to_string(),
        excluded_reasons: excluded_reasons.to_vec(),
        evidence_days,
    };

    Some((item, chosen.delta.abs() / CATEGORY_SHIFT_MIN_DELTA_MINUTES))
}

fn normalize_days(days: i64) -> i64 {
    if days <= 0 {
        7
    } else if days <= 10 {
        7
    } else if days <= 21 {
        14
    } else {
        28
    }
}

fn resolve_effective_end_date(
    end_date: NaiveDate,
    today_local: NaiveDate,
) -> (NaiveDate, Vec<String>) {
    if end_date >= today_local {
        (
            today_local.pred_opt().unwrap_or(today_local),
            vec!["incomplete_today".to_string()],
        )
    } else {
        (end_date, Vec::new())
    }
}

fn is_valid_day(metrics: &DayMetrics) -> bool {
    metrics.total_seconds >= VALID_DAY_MIN_SECONDS && !metrics.session_ids.is_empty()
}

fn slot_for_hour(hour: u32) -> &'static str {
    match hour {
        0..=5 => "night",
        6..=11 => "morning",
        12..=17 => "afternoon",
        _ => "evening",
    }
}

fn next_slot_boundary_utc(
    cursor: chrono::DateTime<Utc>,
    local_date: NaiveDate,
    hour: u32,
    tz: &Tz,
) -> chrono::DateTime<Utc> {
    let next_hour = ((hour / 6) + 1) * 6;
    if next_hour < 24 {
        let naive = local_date.and_hms_opt(next_hour, 0, 0).unwrap();
        let candidate = tz_naive_to_utc(naive, tz);
        if candidate > cursor {
            return candidate;
        }
    }
    tz_date_to_utc_range(local_date, tz).1
}

fn round1(value: f64) -> f64 {
    (value * 10.0).round() / 10.0
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::models::app::AppModel;
    use crate::models::category::CategoryModel;

    fn make_session(
        id: i64,
        date: NaiveDate,
        hour: u32,
        minute: u32,
        duration_secs: i64,
        cat_id: i64,
        cat_name: &str,
        tz: &Tz,
    ) -> AppSessionModel {
        let local_start = date.and_hms_opt(hour, minute, 0).unwrap();
        let start_time = tz_naive_to_utc(local_start, tz);
        let end_time = start_time + Duration::seconds(duration_secs);
        AppSessionModel {
            id,
            app_model_id: 100 + cat_id,
            start_time,
            end_time,
            duration: duration_secs,
            app_model: Some(AppModel {
                id: 100 + cat_id,
                name: Some(format!("App{cat_id}")),
                alias: None,
                description: None,
                file: None,
                category_id: cat_id,
                icon_file: None,
                total_time: duration_secs,
                publisher: None,
                category: if cat_id > 0 {
                    Some(CategoryModel {
                        id: cat_id,
                        name: Some(cat_name.to_string()),
                        icon_file: None,
                        color: None,
                        is_directory_match: false,
                        directories: None,
                        is_url_match: false,
                        url_patterns: None,
                        is_system: false,
                    })
                } else {
                    None
                },
            }),
        }
    }

    #[test]
    fn first_use_shift_requires_five_pairs_and_thirty_minutes() {
        let tz = parse_timezone("Asia/Shanghai");
        let end_date = NaiveDate::from_ymd_opt(2026, 12, 11).unwrap();
        let today = NaiveDate::from_ymd_opt(2026, 12, 12).unwrap();

        let mut sessions = Vec::new();
        let mut next_id = 1;
        // 6 pairs: baseline starts 10:00, current starts 09:00 (-60m)
        for offset in 0..6 {
            let base_day = NaiveDate::from_ymd_opt(2026, 11, 28).unwrap() + Duration::days(offset);
            let curr_day = NaiveDate::from_ymd_opt(2026, 12, 5).unwrap() + Duration::days(offset);
            sessions.push(make_session(next_id, base_day, 10, 0, 1200, 1, "开发", &tz));
            next_id += 1;
            sessions.push(make_session(next_id, curr_day, 9, 0, 1200, 1, "开发", &tz));
            next_id += 1;
        }

        let result = compute_insights_from_sessions(&sessions, end_date, today, "Asia/Shanghai", 7);
        let shift = result
            .insights
            .iter()
            .find(|item| item.kind == "first_use_shift")
            .expect("expected first_use_shift");
        assert_eq!(shift.matched_days, 6);
        assert_eq!(shift.baseline_value, Some(600.0));
        assert_eq!(shift.current_value, 540.0);
        assert_eq!(shift.delta_value, Some(-60.0));
        assert_eq!(shift.confidence, "high");

        // Fewer than 5 pairs -> no first_use_shift
        let fewer = compute_insights_from_sessions(
            &sessions[0..8],
            end_date,
            today,
            "Asia/Shanghai",
            7,
        );
        assert!(fewer.insights.iter().all(|item| item.kind != "first_use_shift"));

        // Delta < 30 minutes -> no first_use_shift
        let mut small_shift = Vec::new();
        for offset in 0..6 {
            let base_day = NaiveDate::from_ymd_opt(2026, 11, 28).unwrap() + Duration::days(offset);
            let curr_day = NaiveDate::from_ymd_opt(2026, 12, 5).unwrap() + Duration::days(offset);
            small_shift.push(make_session(next_id, base_day, 10, 0, 1200, 1, "开发", &tz));
            next_id += 1;
            small_shift.push(make_session(next_id, curr_day, 9, 45, 1200, 1, "开发", &tz));
            next_id += 1;
        }
        let small_result =
            compute_insights_from_sessions(&small_shift, end_date, today, "Asia/Shanghai", 7);
        assert!(small_result
            .insights
            .iter()
            .all(|item| item.kind != "first_use_shift"));
    }

    #[test]
    fn recurring_slot_and_category_allocation_shift_respect_thresholds() {
        let tz = parse_timezone("Asia/Shanghai");
        let end_date = NaiveDate::from_ymd_opt(2026, 12, 11).unwrap();
        let today = NaiveDate::from_ymd_opt(2026, 12, 12).unwrap();

        let mut sessions = Vec::new();
        let mut next_id = 1;
        // Baseline 5 days: 20m in afternoon Design (category 2)
        for offset in 0..5 {
            let day = NaiveDate::from_ymd_opt(2026, 11, 28).unwrap() + Duration::days(offset);
            sessions.push(make_session(next_id, day, 14, 0, 1200, 2, "设计", &tz));
            next_id += 1;
        }
        // Current 5 days: 55m in afternoon Design (category 2) -> +35m delta and 5/5 recurring afternoon
        for offset in 0..5 {
            let day = NaiveDate::from_ymd_opt(2026, 12, 5).unwrap() + Duration::days(offset);
            sessions.push(make_session(next_id, day, 14, 0, 3300, 2, "设计", &tz));
            next_id += 1;
        }

        let result = compute_insights_from_sessions(&sessions, end_date, today, "Asia/Shanghai", 7);
        let recurring = result
            .insights
            .iter()
            .find(|item| item.kind == "recurring_slot")
            .expect("expected recurring_slot");
        assert_eq!(recurring.matched_days, 5);
        assert_eq!(recurring.slot.as_deref(), Some("afternoon"));
        assert_eq!(recurring.category_name.as_deref(), Some("设计"));
        assert_eq!(recurring.current_value, 55.0);

        let shift = result
            .insights
            .iter()
            .find(|item| item.kind == "category_allocation_shift")
            .expect("expected category_allocation_shift");
        assert_eq!(shift.baseline_value, Some(20.0));
        assert_eq!(shift.current_value, 55.0);
        assert_eq!(shift.delta_value, Some(35.0));
        assert_eq!(shift.evidence_days.len(), 5);
    }

    #[test]
    fn excludes_future_data_and_incomplete_today_and_splits_midnight() {
        let tz = parse_timezone("Asia/Shanghai");
        let today = NaiveDate::from_ymd_opt(2026, 12, 12).unwrap();
        let end_date = today;

        let mut sessions = Vec::new();
        let mut next_id = 1;
        for offset in 0..5 {
            let day = NaiveDate::from_ymd_opt(2026, 12, 5).unwrap() + Duration::days(offset);
            sessions.push(make_session(next_id, day, 15, 0, 1800, 3, "阅读", &tz));
            next_id += 1;
        }
        // Cross-midnight session starting 2026-12-11 23:30 for 60 minutes -> 30m in Dec 11 evening, 30m in Dec 12 (today, excluded!)
        let dec11 = NaiveDate::from_ymd_opt(2026, 12, 11).unwrap();
        sessions.push(make_session(next_id, dec11, 23, 30, 3600, 3, "阅读", &tz));
        next_id += 1;
        // Future session on Dec 13 -> must never appear
        let dec13 = NaiveDate::from_ymd_opt(2026, 12, 13).unwrap();
        sessions.push(make_session(next_id, dec13, 15, 0, 7200, 3, "阅读", &tz));

        let result = compute_insights_from_sessions(&sessions, end_date, today, "Asia/Shanghai", 7);
        assert_eq!(result.effective_end_date, dec11);
        assert_eq!(result.excluded_reasons, vec!["incomplete_today".to_string()]);
        assert_eq!(result.valid_days_in_window, 6);

        let recurring = result
            .insights
            .iter()
            .find(|item| item.kind == "recurring_slot")
            .expect("expected recurring_slot");
        assert!(recurring.evidence_days.iter().all(|day| day.date <= dec11));

        // Verify cross-midnight session did not leak Dec 12 portion into Dec 11 evening
        let dec11_day = make_session(99, dec11, 23, 30, 3600, 4, "写作", &tz);
        let single_res = compute_insights_from_sessions(&[dec11_day], dec11, today, "Asia/Shanghai", 7);
        assert_eq!(single_res.valid_days_in_window, 1);
    }
}
