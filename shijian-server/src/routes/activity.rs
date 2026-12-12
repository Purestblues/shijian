use axum::{
    extract::{Extension, Query, State},
    routing::get,
    Json, Router,
};
use chrono::NaiveDate;
use serde::Deserialize;
use sqlx::SqlitePool;
use std::sync::Arc;

use crate::models::activity::{ActivityDayModel, ActivityInsightsModel};
use crate::response::ApiResponse;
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

pub fn router() -> Router<SqlitePool> {
    Router::new()
        .route("/api/activity/day", get(get_day))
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

    match (app_sessions, usage_hours) {
        (Ok(app_sessions), Ok(usage_hours)) => Json(ApiResponse::ok(ActivityDayModel {
            date: query.date,
            timezone: query.timezone,
            app_sessions,
            usage_hours,
        })),
        (Err(error), _) | (_, Err(error)) => Json(ApiResponse {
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
