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
}
