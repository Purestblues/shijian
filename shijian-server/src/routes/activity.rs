use axum::{
    extract::{Extension, Path, Query, State},
    routing::{get, post, put},
    Json, Router,
};
use chrono::NaiveDate;
use serde::Deserialize;
use sqlx::SqlitePool;
use std::sync::Arc;

use crate::error::AppError;
use crate::models::activity::{
    ActivityDayModel, ActivityEditsStateModel, ActivityInsightsModel, SaveActivityEditsRequest,
    UndoActivityEditsRequest,
};
use crate::response::ApiResponse;
use crate::services::activity_edits::ActivityEditsService;
use crate::services::activity_insights::ActivityInsightsService;
use crate::services::config::ConfigService;
use crate::services::data::DataService;
use crate::services::entity::EntityService;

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

pub fn router() -> Router<SqlitePool> {
    Router::new()
        .route("/api/activity/day", get(get_day))
        .route(
            "/api/activity/day/{date}/edits",
            put(save_day_edits).delete(reset_day_edits),
        )
        .route("/api/activity/day/{date}/edits/undo", post(undo_day_edits))
        .route("/api/activity/insights", get(get_insights))
}

async fn get_day(
    State(pool): State<SqlitePool>,
    Extension(config_service): Extension<Arc<ConfigService>>,
    Query(query): Query<ActivityDayQuery>,
) -> Json<ApiResponse<ActivityDayModel>> {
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
    let edits_state =
        ActivityEditsService::get_day_edits(&pool, query.date, &query.timezone).await;

    match (app_sessions, usage_hours, edits_state) {
        (Ok(app_sessions), Ok(usage_hours), Ok(edits_state)) => {
            Json(ApiResponse::ok(ActivityDayModel {
                date: query.date,
                timezone: query.timezone,
                app_sessions,
                usage_hours,
                revision: edits_state.revision,
                can_undo: edits_state.can_undo,
                edits: edits_state.groups,
            }))
        }
        (Err(error), _, _) | (_, Err(error), _) | (_, _, Err(error)) => Json(ApiResponse {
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
        Ok(state) => Json(ApiResponse::ok(state)),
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
    match ActivityInsightsService::get_insights(
        &pool,
        &config_service,
        query.end_date,
        &query.timezone,
        days,
    )
    .await
    {
        Ok(insights) => Json(ApiResponse::ok(insights)),
        Err(error) => Json(ApiResponse {
            code: 500,
            message: error.to_string(),
            data: None,
        }),
    }
}
