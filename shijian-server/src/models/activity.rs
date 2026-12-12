use chrono::{DateTime, NaiveDate, Utc};
use serde::{Deserialize, Serialize};

use crate::models::entity::EntityHoursModel;
use crate::models::log::AppSessionModel;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivityActiveNowModel {
    pub app_name: String,
    pub process_name: String,
    pub category_id: i64,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub category_name: Option<String>,
    pub started_at: DateTime<Utc>,
    pub elapsed_seconds: i64,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivityCoverageModel {
    pub state: String,
    pub has_app_sessions: bool,
    pub has_hourly_logs: bool,
    pub has_daily_logs: bool,
    pub has_web_segments: bool,
    pub has_web_hourly: bool,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub recorded_through: Option<DateTime<Utc>>,
    pub reasons: Vec<String>,
}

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
    pub web_segments: Vec<WebActivitySegmentModel>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub active_now: Option<ActivityActiveNowModel>,
    pub coverage: ActivityCoverageModel,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct WebActivitySegmentModel {
    pub id: i64,
    pub segment_id: String,
    pub site_id: i64,
    pub site_name: String,
    pub domain: String,
    pub category_id: i64,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub category_name: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub title: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub browser_ref: Option<String>,
    pub start_time: DateTime<Utc>,
    pub end_time: DateTime<Utc>,
    pub duration: i64,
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
pub struct WindowTitleSegmentModel {
    pub id: i64,
    pub app_model_id: i64,
    pub app_name: String,
    pub start_time: DateTime<Utc>,
    pub end_time: DateTime<Utc>,
    pub title: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct WindowTitlePreviewRequest {
    pub process_name: String,
    pub title: String,
    pub allowed_apps: Vec<String>,
    pub sensitive_keywords: Vec<String>,
    pub redaction_mode: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct WindowTitlePreviewResponse {
    pub allowed: bool,
    pub action: String,
    pub matched_keywords: Vec<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub result: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ClearWindowTitlesResponse {
    pub deleted: u64,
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

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiInsightReportModel {
    pub id: i64,
    pub report_key: String,
    pub report_kind: String,
    pub start_date: String,
    pub end_date: String,
    pub timezone: String,
    pub source_fingerprint: String,
    pub source_active_seconds: i64,
    pub engine_id: String,
    pub engine_name: String,
    pub engine_kind: String,
    pub schema_version: i32,
    pub content_json: String,
    pub generated_at_utc: String,
    pub updated_at_utc: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct SaveAiInsightReportRequest {
    pub report_key: String,
    pub report_kind: String,
    pub start_date: String,
    pub end_date: String,
    pub timezone: String,
    pub source_fingerprint: String,
    pub source_active_seconds: i64,
    #[serde(default)]
    pub engine_id: String,
    #[serde(default)]
    pub engine_name: String,
    #[serde(default)]
    pub engine_kind: String,
    #[serde(default = "default_ai_report_schema_version")]
    pub schema_version: i32,
    pub content_json: String,
}

fn default_ai_report_schema_version() -> i32 {
    1
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiBehaviorFeaturePackModel {
    pub report_kind: String,
    pub start_date: String,
    pub end_date: String,
    pub timezone: String,
    pub source_fingerprint: String,
    pub total_active_seconds: i64,
    pub active_days: i32,
    pub avg_daily_seconds: i64,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub first_active_local_time: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub last_active_local_time: Option<String>,
    pub focus_score: i32,
    pub deep_focus_block_count: i32,
    pub deep_focus_seconds: i64,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub longest_focus_block: Option<AiFocusBlockModel>,
    pub context_switch_count: i32,
    pub switches_per_active_hour: f64,
    pub short_burst_count: i32,
    pub slot_distribution: Vec<AiTimeSlotFeatureModel>,
    pub hourly_seconds: Vec<i64>,
    pub daily_series: Vec<AiDailyPointFeatureModel>,
    pub category_comparisons: Vec<AiCategoryComparisonModel>,
    pub top_apps: Vec<AiEntityFeatureModel>,
    pub top_domains: Vec<AiEntityFeatureModel>,
    pub baseline_comparison: AiBaselineComparisonModel,
    pub title_cues: Vec<AiTitleCueModel>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiFocusBlockModel {
    pub start: String,
    pub end: String,
    pub duration_seconds: i64,
    pub category: String,
    pub top_app: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiTimeSlotFeatureModel {
    pub slot: String,
    pub active_seconds: i64,
    pub top_category: String,
    pub switch_count: i32,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiDailyPointFeatureModel {
    pub date: String,
    pub total_seconds: i64,
    pub deep_focus_seconds: i64,
    pub switch_count: i32,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub first_active_minute: Option<i32>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub last_active_minute: Option<i32>,
    pub top_category: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiCategoryComparisonModel {
    pub name: String,
    pub active_seconds: i64,
    pub share_percent: f64,
    pub baseline_avg_seconds: i64,
    pub delta_percent: f64,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiEntityFeatureModel {
    pub name: String,
    pub category: String,
    pub seconds: i64,
    pub sessions: i32,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiBaselineComparisonModel {
    pub baseline_days: i32,
    pub baseline_avg_daily_seconds: i64,
    pub total_delta_percent: f64,
    pub first_active_shift_minutes: i32,
    pub last_active_shift_minutes: i32,
    pub focus_score_delta: i32,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AiTitleCueModel {
    pub source_type: String,
    pub app_or_domain: String,
    pub title: String,
    pub seconds: i64,
}
