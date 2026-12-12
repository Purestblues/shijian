use axum::{
    extract::{Extension, Path, Query, State},
    routing::{get, post, put},
    Json, Router,
};
use chrono::{DateTime, NaiveDate, Utc};
use serde::Deserialize;
use sqlx::SqlitePool;
use std::sync::Arc;

use crate::error::AppError;
use crate::models::activity::{
    ActivityCoverageModel, ActivityDayModel, ActivityEditsStateModel, ActivityInsightsModel,
    AiBehaviorFeaturePackModel, AiInsightReportModel, ClearWindowTitlesResponse,
    SaveActivityEditsRequest, SaveAiInsightReportRequest, UndoActivityEditsRequest,
    WindowTitlePreviewRequest, WindowTitlePreviewResponse, WindowTitleSegmentModel,
};
use crate::plugins::{current, PluginState};
use crate::response::ApiResponse;
use crate::services::activity_cache;
use crate::services::activity_edits::ActivityEditsService;
use crate::services::activity_insights::ActivityInsightsService;
use crate::services::ai_features::AiFeaturesService;
use crate::services::ai_reports::AiReportsService;
use crate::services::config::ConfigService;
use crate::services::data::DataService;
use crate::services::entity::EntityService;
use crate::services::web_segments::WebSegmentsService;
use crate::services::window_titles::WindowTitleService;
use crate::utils::{parse_timezone, tz_date_to_utc_range};

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ActivityDayQuery {
    date: NaiveDate,
    timezone: String,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ActivityInsightsQuery {
    end_date: NaiveDate,
    timezone: String,
    days: Option<i64>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ResetActivityEditsQuery {
    timezone: String,
    expected_revision: i64,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ClearTitlesQuery {
    start: Option<NaiveDate>,
    end: Option<NaiveDate>,
    timezone: Option<String>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct AiFeaturesQuery {
    kind: Option<String>,
    date: NaiveDate,
    days: Option<i64>,
    timezone: String,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct AiReportsListQuery {
    kind: Option<String>,
    limit: Option<i64>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct AiReportKeyQuery {
    key: String,
}

pub fn router() -> Router<SqlitePool> {
    Router::new()
        .route("/api/activity/day", get(get_day))
        .route(
            "/api/activity/day/{date}/edits",
            put(save_day_edits).delete(reset_day_edits),
        )
        .route("/api/activity/day/{date}/edits/undo", post(undo_day_edits))
        .route("/api/activity/insights", get(get_insights))
        .route("/api/activity/titles", get(get_day_titles).delete(clear_titles))
        .route("/api/activity/titles/preview", post(preview_title))
        .route("/api/activity/ai/features", get(get_ai_features))
        .route("/api/activity/ai/reports", get(list_ai_reports))
        .route(
            "/api/activity/ai/report",
            get(get_ai_report).put(save_ai_report).delete(delete_ai_report),
        )
}

async fn get_day(
    State(pool): State<SqlitePool>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Extension(plugin_state): Extension<Arc<PluginState>>,
    Query(query): Query<ActivityDayQuery>,
) -> Json<ApiResponse<ActivityDayModel>> {
    let edits_state = match ActivityEditsService::get_day_edits(&pool, query.date, &query.timezone).await {
        Ok(state) => state,
        Err(error) => {
            return Json(ApiResponse {
                code: 500,
                message: error.to_string(),
                data: None,
            });
        }
    };

    let tz = parse_timezone(&query.timezone);
    let today_in_tz = Utc::now().with_timezone(&tz).date_naive();
    let is_today = query.date == today_in_tz;

    if let Some(mut cached) = activity_cache::get_day(query.date, &query.timezone, edits_state.revision) {
        if is_today {
            let excluded = config_service.get_excluded_app_id_set(&pool).await;
            let active_now = current::ongoing_activity_overlay(&plugin_state, &pool, &excluded).await;
            if active_now.is_some() {
                if cached.coverage.state == "none" || cached.coverage.state == "summary_only" {
                    cached.coverage = compute_coverage(
                        cached.coverage.has_app_sessions,
                        true,
                        cached.coverage.has_hourly_logs,
                        cached.coverage.has_daily_logs,
                        cached.coverage.has_web_segments,
                        cached.coverage.has_web_hourly,
                        Some(Utc::now()),
                    );
                } else {
                    cached.coverage.recorded_through = Some(Utc::now());
                }
            }
            cached.active_now = active_now;
        }
        return Json(ApiResponse::ok(cached));
    }

    let start = query.date.and_hms_opt(0, 0, 0).unwrap();
    let end = query
        .date
        .succ_opt()
        .and_then(|date| date.and_hms_opt(0, 0, 0))
        .unwrap();

    let app_sessions =
        DataService::get_activity_app_sessions(&pool, start, end, &query.timezone, &config_service)
            .await;
    let usage_hours = EntityService::hours(
        &pool,
        &config_service,
        query.date,
        query.date,
        &query.timezone,
        "hour",
        false,
    )
    .await;

    match (app_sessions, usage_hours) {
        (Ok(app_sessions), Ok(usage_hours)) => {
            let web_segments = match WebSegmentsService::get_day_web_segments(
                &pool,
                &config_service,
                query.date,
                &query.timezone,
                &usage_hours,
            )
            .await
            {
                Ok(segments) => segments,
                Err(error) => {
                    return Json(ApiResponse {
                        code: 500,
                        message: error.to_string(),
                        data: None,
                    });
                }
            };

            let active_now = if is_today {
                let excluded = config_service.get_excluded_app_id_set(&pool).await;
                current::ongoing_activity_overlay(&plugin_state, &pool, &excluded).await
            } else {
                None
            };

            let has_app_sessions = !app_sessions.is_empty();
            let has_web_segments = !web_segments.is_empty();
            let has_hourly_logs = usage_hours
                .rows
                .iter()
                .any(|row| row.kind == "app" && row.values.iter().any(|&v| v > 0));
            let has_web_hourly = usage_hours
                .rows
                .iter()
                .any(|row| row.kind == "site" && row.values.iter().any(|&v| v > 0));

            let has_daily_logs = if !has_app_sessions && !has_hourly_logs {
                let (utc_start, utc_end) = tz_date_to_utc_range(query.date, &tz);
                sqlx::query_scalar::<_, i64>(
                    "SELECT 1 FROM DailyLogModels WHERE Date >= ?1 AND Date < ?2 AND Time > 0 LIMIT 1",
                )
                .bind(utc_start.to_rfc3339())
                .bind(utc_end.to_rfc3339())
                .fetch_optional(&pool)
                .await
                .map(|row| row.is_some())
                .unwrap_or(false)
            } else {
                false
            };

            let max_app_end = app_sessions.iter().map(|s| s.end_time).max();
            let max_web_end = web_segments.iter().map(|s| s.end_time).max();
            let persisted_recorded_through = [max_app_end, max_web_end].into_iter().flatten().max();

            let cache_coverage = compute_coverage(
                has_app_sessions,
                false,
                has_hourly_logs,
                has_daily_logs,
                has_web_segments,
                has_web_hourly,
                persisted_recorded_through,
            );

            let base_model = ActivityDayModel {
                date: query.date,
                timezone: query.timezone.clone(),
                app_sessions,
                usage_hours,
                revision: edits_state.revision,
                can_undo: edits_state.can_undo,
                edits: edits_state.groups,
                web_segments,
                active_now: None,
                coverage: cache_coverage,
            };

            activity_cache::put_day(
                query.date,
                &query.timezone,
                edits_state.revision,
                base_model.clone(),
                is_today,
            );

            let mut response_model = base_model;
            if active_now.is_some() {
                response_model.coverage = compute_coverage(
                    has_app_sessions,
                    true,
                    has_hourly_logs,
                    has_daily_logs,
                    has_web_segments,
                    has_web_hourly,
                    Some(Utc::now()),
                );
            }
            response_model.active_now = active_now;

            Json(ApiResponse::ok(response_model))
        }
        (Err(error), _) | (_, Err(error)) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

async fn save_day_edits(
    State(pool): State<SqlitePool>,
    Path(date): Path<NaiveDate>,
    Json(req): Json<SaveActivityEditsRequest>,
) -> Json<ApiResponse<ActivityEditsStateModel>> {
    map_edits_result(ActivityEditsService::save_day_edits(&pool, date, req).await)
}

async fn undo_day_edits(
    State(pool): State<SqlitePool>,
    Path(date): Path<NaiveDate>,
    Json(req): Json<UndoActivityEditsRequest>,
) -> Json<ApiResponse<ActivityEditsStateModel>> {
    map_edits_result(ActivityEditsService::undo_day_edits(&pool, date, req).await)
}

async fn reset_day_edits(
    State(pool): State<SqlitePool>,
    Path(date): Path<NaiveDate>,
    Query(query): Query<ResetActivityEditsQuery>,
) -> Json<ApiResponse<ActivityEditsStateModel>> {
    map_edits_result(
        ActivityEditsService::reset_day_edits(
            &pool,
            date,
            &query.timezone,
            query.expected_revision,
        )
        .await,
    )
}

fn map_edits_result(
    result: Result<ActivityEditsStateModel, AppError>,
) -> Json<ApiResponse<ActivityEditsStateModel>> {
    match result {
        Ok(state) => {
            activity_cache::invalidate_activity_cache();
            Json(ApiResponse::ok(state))
        }
        Err(AppError::Business(msg)) => {
            let code = if msg.contains("revision conflict") {
                409
            } else {
                400
            };
            Json(ApiResponse {
                code,
                message: msg,
                data: None,
            })
        }
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

async fn get_insights(
    State(pool): State<SqlitePool>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Query(query): Query<ActivityInsightsQuery>,
) -> Json<ApiResponse<ActivityInsightsModel>> {
    let days = query.days.unwrap_or(7);
    if let Some(cached) = activity_cache::get_insights(query.end_date, &query.timezone, days) {
        return Json(ApiResponse::ok(cached));
    }
    match ActivityInsightsService::get_insights(
        &pool,
        &config_service,
        query.end_date,
        &query.timezone,
        days,
    )
    .await
    {
        Ok(insights) => {
            activity_cache::put_insights(query.end_date, &query.timezone, days, insights.clone());
            Json(ApiResponse::ok(insights))
        }
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

async fn get_day_titles(
    State(pool): State<SqlitePool>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Query(query): Query<ActivityDayQuery>,
) -> Json<ApiResponse<Vec<WindowTitleSegmentModel>>> {
    match WindowTitleService::get_day_titles(&pool, &config_service, query.date, &query.timezone)
        .await
    {
        Ok(items) => Json(ApiResponse::ok(items)),
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

async fn preview_title(
    Json(req): Json<WindowTitlePreviewRequest>,
) -> Json<ApiResponse<WindowTitlePreviewResponse>> {
    let result = WindowTitleService::evaluate_window_title(
        &req.process_name,
        &req.title,
        true,
        &req.allowed_apps,
        &req.sensitive_keywords,
        &req.redaction_mode,
    );
    Json(ApiResponse::ok(result))
}

async fn clear_titles(
    State(pool): State<SqlitePool>,
    Query(query): Query<ClearTitlesQuery>,
) -> Json<ApiResponse<ClearWindowTitlesResponse>> {
    let tz = query.timezone.as_deref().unwrap_or("UTC");
    match WindowTitleService::clear_titles(&pool, query.start, query.end, tz).await {
        Ok(deleted) => {
            activity_cache::invalidate_activity_cache();
            Json(ApiResponse::ok(ClearWindowTitlesResponse { deleted }))
        }
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

pub fn compute_coverage(
    has_app_sessions: bool,
    has_active_now: bool,
    has_hourly_logs: bool,
    has_daily_logs: bool,
    has_web_segments: bool,
    has_web_hourly: bool,
    recorded_through: Option<DateTime<Utc>>,
) -> ActivityCoverageModel {
    let mut reasons = Vec::new();
    let state = if has_app_sessions || has_active_now {
        if has_web_hourly && !has_web_segments {
            reasons.push("web_hourly_only".to_string());
            "partial".to_string()
        } else {
            "complete".to_string()
        }
    } else if has_hourly_logs || has_web_hourly || has_daily_logs {
        if has_hourly_logs || has_web_hourly {
            reasons.push("hourly_only".to_string());
        } else {
            reasons.push("daily_only".to_string());
        }
        "summary_only".to_string()
    } else {
        "none".to_string()
    };

    ActivityCoverageModel {
        state,
        has_app_sessions,
        has_hourly_logs,
        has_daily_logs,
        has_web_segments,
        has_web_hourly,
        recorded_through,
        reasons,
    }
}

async fn get_ai_features(
    State(pool): State<SqlitePool>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Query(query): Query<AiFeaturesQuery>,
) -> Json<ApiResponse<AiBehaviorFeaturePackModel>> {
    let kind = query.kind.as_deref().unwrap_or("daily");
    match AiFeaturesService::get_feature_pack(
        &pool,
        &config_service,
        kind,
        query.date,
        &query.timezone,
        query.days,
    )
    .await
    {
        Ok(pack) => Json(ApiResponse::ok(pack)),
        Err(AppError::Business(msg)) => Json(ApiResponse {
            code: 400,
            message: msg,
            data: None,
        }),
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

async fn list_ai_reports(
    State(pool): State<SqlitePool>,
    Query(query): Query<AiReportsListQuery>,
) -> Json<ApiResponse<Vec<AiInsightReportModel>>> {
    match AiReportsService::list_reports(&pool, query.kind.as_deref(), query.limit.unwrap_or(20))
        .await
    {
        Ok(items) => Json(ApiResponse::ok(items)),
        Err(AppError::Business(msg)) => Json(ApiResponse {
            code: 400,
            message: msg,
            data: None,
        }),
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

async fn get_ai_report(
    State(pool): State<SqlitePool>,
    Query(query): Query<AiReportKeyQuery>,
) -> Json<ApiResponse<Option<AiInsightReportModel>>> {
    match AiReportsService::get_report(&pool, &query.key).await {
        Ok(item) => Json(ApiResponse::ok(item)),
        Err(AppError::Business(msg)) => Json(ApiResponse {
            code: 400,
            message: msg,
            data: None,
        }),
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

async fn save_ai_report(
    State(pool): State<SqlitePool>,
    Json(req): Json<SaveAiInsightReportRequest>,
) -> Json<ApiResponse<AiInsightReportModel>> {
    match AiReportsService::upsert_report(&pool, &req).await {
        Ok(item) => Json(ApiResponse::ok(item)),
        Err(AppError::Business(msg)) => Json(ApiResponse {
            code: 400,
            message: msg,
            data: None,
        }),
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

async fn delete_ai_report(
    State(pool): State<SqlitePool>,
    Query(query): Query<AiReportKeyQuery>,
) -> Json<ApiResponse<bool>> {
    match AiReportsService::delete_report(&pool, &query.key).await {
        Ok(deleted) => Json(ApiResponse::ok(deleted)),
        Err(AppError::Business(msg)) => Json(ApiResponse {
            code: 400,
            message: msg,
            data: None,
        }),
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn coverage_state_classification_covers_all_modes() {
        let now = Utc::now();

        let complete = compute_coverage(true, false, true, false, true, true, Some(now));
        assert_eq!(complete.state, "complete");
        assert!(complete.reasons.is_empty());

        let partial = compute_coverage(true, false, true, false, false, true, Some(now));
        assert_eq!(partial.state, "partial");
        assert_eq!(partial.reasons, vec!["web_hourly_only".to_string()]);

        let summary_hourly = compute_coverage(false, false, true, false, false, false, None);
        assert_eq!(summary_hourly.state, "summary_only");
        assert_eq!(summary_hourly.reasons, vec!["hourly_only".to_string()]);

        let summary_daily = compute_coverage(false, false, false, true, false, false, None);
        assert_eq!(summary_daily.state, "summary_only");
        assert_eq!(summary_daily.reasons, vec!["daily_only".to_string()]);

        let none = compute_coverage(false, false, false, false, false, false, None);
        assert_eq!(none.state, "none");
        assert!(none.reasons.is_empty());

        let active_only = compute_coverage(false, true, false, false, false, false, Some(now));
        assert_eq!(active_only.state, "complete");
    }
}
