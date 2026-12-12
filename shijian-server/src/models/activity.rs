use chrono::NaiveDate;
use serde::{Deserialize, Serialize};

use crate::models::entity::EntityHoursModel;
use crate::models::log::AppSessionModel;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivityDayModel {
    pub date: NaiveDate,
    pub timezone: String,
    pub app_sessions: Vec<AppSessionModel>,
    pub usage_hours: EntityHoursModel,
    pub revision: i64,
    pub can_undo: bool,
    pub edits: Vec<ActivityEditGroupModel>,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub struct ActivityEditGroupModel {
    pub sort_order: i32,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub display_name: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub category_id: Option<i64>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub category_name: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub note: Option<String>,
    pub override_mask: i32,
    pub source_keys: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivityEditsStateModel {
    pub date: NaiveDate,
    pub timezone: String,
    pub revision: i64,
    pub can_undo: bool,
    pub groups: Vec<ActivityEditGroupModel>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct SaveActivityEditsRequest {
    pub timezone: String,
    pub expected_revision: i64,
    pub groups: Vec<ActivityEditGroupModel>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct UndoActivityEditsRequest {
    pub timezone: String,
    pub expected_revision: i64,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivityInsightsModel {
    pub end_date: NaiveDate,
    pub effective_end_date: NaiveDate,
    pub timezone: String,
    pub days: i64,
    pub algorithm_version: i32,
    pub valid_days_in_window: usize,
    pub baseline_valid_days: usize,
    pub excluded_reasons: Vec<String>,
    pub insights: Vec<ActivityInsightItemModel>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivityInsightItemModel {
    pub id: String,
    pub kind: String,
    pub confidence: String,
    pub window_start: NaiveDate,
    pub window_end: NaiveDate,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub baseline_start: Option<NaiveDate>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub baseline_end: Option<NaiveDate>,
    pub window_days: i64,
    pub sample_days: usize,
    pub baseline_sample_days: usize,
    pub matched_days: usize,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub category_id: Option<i64>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub category_name: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub slot: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub baseline_value: Option<f64>,
    pub current_value: f64,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub delta_value: Option<f64>,
    pub unit: String,
    pub excluded_reasons: Vec<String>,
    pub evidence_days: Vec<ActivityInsightEvidenceDayModel>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivityInsightEvidenceDayModel {
    pub date: NaiveDate,
    pub value: f64,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub baseline_date: Option<NaiveDate>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub baseline_value: Option<f64>,
    pub session_count: usize,
}
