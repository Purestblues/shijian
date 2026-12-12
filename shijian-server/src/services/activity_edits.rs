use std::collections::HashSet;

use chrono::{NaiveDate, SecondsFormat, Utc};
use sqlx::{Row, Sqlite, SqlitePool, Transaction};

use crate::error::AppError;
use crate::models::activity::{
    ActivityEditGroupModel, ActivityEditsStateModel, SaveActivityEditsRequest,
    UndoActivityEditsRequest,
};

const ALGORITHM_VERSION: i64 = 1;
const MAX_UNDO_HISTORY: i64 = 20;

pub struct ActivityEditsService;

impl ActivityEditsService {
    pub async fn get_day_edits(
        pool: &SqlitePool,
        date: NaiveDate,
        timezone: &str,
    ) -> Result<ActivityEditsStateModel, AppError> {
        let local_date = date.format("%Y-%m-%d").to_string();
        let tz = timezone.trim();

        let set_row: Option<(i64, i64)> = sqlx::query_as(
            "SELECT ID, Revision FROM ActivityEditSets WHERE LocalDate = ? AND TimeZone = ?",
        )
        .bind(&local_date)
        .bind(tz)
        .fetch_optional(pool)
        .await?;

        let (revision, groups) = match set_row {
            Some((set_id, rev)) => (rev, load_groups_pool(pool, set_id).await?),
            None => (0, Vec::new()),
        };

        let history_count: i64 = sqlx::query_scalar(
            "SELECT COUNT(*) FROM ActivityEditHistory WHERE LocalDate = ? AND TimeZone = ?",
        )
        .bind(&local_date)
        .bind(tz)
        .fetch_one(pool)
        .await
        .unwrap_or(0);

        Ok(ActivityEditsStateModel {
            date,
            timezone: tz.to_string(),
            revision,
            can_undo: history_count > 0,
            groups,
        })
    }

    pub async fn save_day_edits(
        pool: &SqlitePool,
        date: NaiveDate,
        req: SaveActivityEditsRequest,
    ) -> Result<ActivityEditsStateModel, AppError> {
        let tz = req.timezone.trim().to_string();
        if tz.is_empty() {
            return Err(AppError::Business("timezone 不能为空".to_string()));
        }

        let normalized_groups = normalize_and_validate_groups(req.groups)?;
        let local_date = date.format("%Y-%m-%d").to_string();
        let now_utc = Utc::now().to_rfc3339_opts(SecondsFormat::Millis, true);

        let mut tx = pool.begin().await?;
        let existing: Option<(i64, i64)> = sqlx::query_as(
            "SELECT ID, Revision FROM ActivityEditSets WHERE LocalDate = ? AND TimeZone = ?",
        )
        .bind(&local_date)
        .bind(&tz)
        .fetch_optional(&mut *tx)
        .await?;

        let (set_id, new_revision) = match existing {
            Some((set_id, current_rev)) => {
                if current_rev != req.expected_revision {
                    return Err(AppError::Business(format!(
                        "revision conflict: expected {}, actual {}",
                        req.expected_revision, current_rev
                    )));
                }
                let prev_groups = load_groups_tx(&mut tx, set_id).await?;
                push_history_tx(&mut tx, &local_date, &tz, current_rev, &prev_groups, &now_utc)
                    .await?;
                sqlx::query("DELETE FROM ActivityEditGroups WHERE EditSetID = ?")
                    .bind(set_id)
                    .execute(&mut *tx)
                    .await?;
                let next_rev = current_rev + 1;
                sqlx::query(
                    "UPDATE ActivityEditSets SET AlgorithmVersion = ?, Revision = ?, UpdatedAt = ? WHERE ID = ?",
                )
                .bind(ALGORITHM_VERSION)
                .bind(next_rev)
                .bind(&now_utc)
                .bind(set_id)
                .execute(&mut *tx)
                .await?;
                (set_id, next_rev)
            }
            None => {
                if req.expected_revision != 0 {
                    return Err(AppError::Business(format!(
                        "revision conflict: expected {}, actual 0",
                        req.expected_revision
                    )));
                }
                push_history_tx(&mut tx, &local_date, &tz, 0, &[], &now_utc).await?;
                let next_rev = 1;
                let set_id = sqlx::query(
                    "INSERT INTO ActivityEditSets (LocalDate, TimeZone, AlgorithmVersion, Revision, UpdatedAt) VALUES (?, ?, ?, ?, ?)",
                )
                .bind(&local_date)
                .bind(&tz)
                .bind(ALGORITHM_VERSION)
                .bind(next_rev)
                .bind(&now_utc)
                .execute(&mut *tx)
                .await?
                .last_insert_rowid();
                (set_id, next_rev)
            }
        };

        insert_groups_tx(&mut tx, set_id, &normalized_groups).await?;
        tx.commit().await?;

        Ok(ActivityEditsStateModel {
            date,
            timezone: tz,
            revision: new_revision,
            can_undo: true,
            groups: normalized_groups,
        })
    }

    pub async fn undo_day_edits(
        pool: &SqlitePool,
        date: NaiveDate,
        req: UndoActivityEditsRequest,
    ) -> Result<ActivityEditsStateModel, AppError> {
        let tz = req.timezone.trim().to_string();
        if tz.is_empty() {
            return Err(AppError::Business("timezone 不能为空".to_string()));
        }

        let local_date = date.format("%Y-%m-%d").to_string();
        let now_utc = Utc::now().to_rfc3339_opts(SecondsFormat::Millis, true);

        let mut tx = pool.begin().await?;
        let existing: Option<(i64, i64)> = sqlx::query_as(
            "SELECT ID, Revision FROM ActivityEditSets WHERE LocalDate = ? AND TimeZone = ?",
        )
        .bind(&local_date)
        .bind(&tz)
        .fetch_optional(&mut *tx)
        .await?;

        let (set_id, current_rev) = match existing {
            Some(pair) => pair,
            None => {
                if req.expected_revision != 0 {
                    return Err(AppError::Business(format!(
                        "revision conflict: expected {}, actual 0",
                        req.expected_revision
                    )));
                }
                return Err(AppError::Business("没有可撤销的活动修正记录".to_string()));
            }
        };

        if current_rev != req.expected_revision {
            return Err(AppError::Business(format!(
                "revision conflict: expected {}, actual {}",
                req.expected_revision, current_rev
            )));
        }

        let latest_hist: Option<(i64, String)> = sqlx::query_as(
            "SELECT ID, SnapshotJson FROM ActivityEditHistory WHERE LocalDate = ? AND TimeZone = ? ORDER BY ID DESC LIMIT 1",
        )
        .bind(&local_date)
        .bind(&tz)
        .fetch_optional(&mut *tx)
        .await?;

        let (hist_id, snapshot_json) = latest_hist
            .ok_or_else(|| AppError::Business("没有可撤销的活动修正记录".to_string()))?;

        let restored_groups: Vec<ActivityEditGroupModel> = serde_json::from_str(&snapshot_json)
            .map_err(|e| AppError::Internal(format!("解析撤销快照失败: {}", e)))?;

        sqlx::query("DELETE FROM ActivityEditHistory WHERE ID = ?")
            .bind(hist_id)
            .execute(&mut *tx)
            .await?;

        sqlx::query("DELETE FROM ActivityEditGroups WHERE EditSetID = ?")
            .bind(set_id)
            .execute(&mut *tx)
            .await?;

        insert_groups_tx(&mut tx, set_id, &restored_groups).await?;

        let next_rev = current_rev + 1;
        sqlx::query("UPDATE ActivityEditSets SET Revision = ?, UpdatedAt = ? WHERE ID = ?")
            .bind(next_rev)
            .bind(&now_utc)
            .bind(set_id)
            .execute(&mut *tx)
            .await?;

        let remaining_history: i64 = sqlx::query_scalar(
            "SELECT COUNT(*) FROM ActivityEditHistory WHERE LocalDate = ? AND TimeZone = ?",
        )
        .bind(&local_date)
        .bind(&tz)
        .fetch_one(&mut *tx)
        .await
        .unwrap_or(0);

        tx.commit().await?;

        Ok(ActivityEditsStateModel {
            date,
            timezone: tz,
            revision: next_rev,
            can_undo: remaining_history > 0,
            groups: restored_groups,
        })
    }

    pub async fn reset_day_edits(
        pool: &SqlitePool,
        date: NaiveDate,
        timezone: &str,
        expected_revision: i64,
    ) -> Result<ActivityEditsStateModel, AppError> {
        let tz = timezone.trim().to_string();
        if tz.is_empty() {
            return Err(AppError::Business("timezone 不能为空".to_string()));
        }

        let local_date = date.format("%Y-%m-%d").to_string();
        let now_utc = Utc::now().to_rfc3339_opts(SecondsFormat::Millis, true);

        let mut tx = pool.begin().await?;
        let existing: Option<(i64, i64)> = sqlx::query_as(
            "SELECT ID, Revision FROM ActivityEditSets WHERE LocalDate = ? AND TimeZone = ?",
        )
        .bind(&local_date)
        .bind(&tz)
        .fetch_optional(&mut *tx)
        .await?;

        let (set_id, current_rev) = match existing {
            Some(pair) => pair,
            None => {
                if expected_revision != 0 {
                    return Err(AppError::Business(format!(
                        "revision conflict: expected {}, actual 0",
                        expected_revision
                    )));
                }
                let remaining_history: i64 = sqlx::query_scalar(
                    "SELECT COUNT(*) FROM ActivityEditHistory WHERE LocalDate = ? AND TimeZone = ?",
                )
                .bind(&local_date)
                .bind(&tz)
                .fetch_one(&mut *tx)
                .await
                .unwrap_or(0);
                tx.commit().await?;
                return Ok(ActivityEditsStateModel {
                    date,
                    timezone: tz,
                    revision: 0,
                    can_undo: remaining_history > 0,
                    groups: Vec::new(),
                });
            }
        };

        if current_rev != expected_revision {
            return Err(AppError::Business(format!(
                "revision conflict: expected {}, actual {}",
                expected_revision, current_rev
            )));
        }

        let prev_groups = load_groups_tx(&mut tx, set_id).await?;
        if prev_groups.is_empty() {
            let remaining_history: i64 = sqlx::query_scalar(
                "SELECT COUNT(*) FROM ActivityEditHistory WHERE LocalDate = ? AND TimeZone = ?",
            )
            .bind(&local_date)
            .bind(&tz)
            .fetch_one(&mut *tx)
            .await
            .unwrap_or(0);
            tx.commit().await?;
            return Ok(ActivityEditsStateModel {
                date,
                timezone: tz,
                revision: current_rev,
                can_undo: remaining_history > 0,
                groups: Vec::new(),
            });
        }

        push_history_tx(&mut tx, &local_date, &tz, current_rev, &prev_groups, &now_utc).await?;
        sqlx::query("DELETE FROM ActivityEditGroups WHERE EditSetID = ?")
            .bind(set_id)
            .execute(&mut *tx)
            .await?;

        let next_rev = current_rev + 1;
        sqlx::query("UPDATE ActivityEditSets SET Revision = ?, UpdatedAt = ? WHERE ID = ?")
            .bind(next_rev)
            .bind(&now_utc)
            .bind(set_id)
            .execute(&mut *tx)
            .await?;

        tx.commit().await?;

        Ok(ActivityEditsStateModel {
            date,
            timezone: tz,
            revision: next_rev,
            can_undo: true,
            groups: Vec::new(),
        })
    }
}

fn normalize_and_validate_groups(
    groups: Vec<ActivityEditGroupModel>,
) -> Result<Vec<ActivityEditGroupModel>, AppError> {
    let mut seen_keys = HashSet::new();
    let mut result = Vec::with_capacity(groups.len());

    for (idx, group) in groups.into_iter().enumerate() {
        if group.source_keys.is_empty() {
            return Err(AppError::Business(
                "活动修正分组必须包含至少一条来源".to_string(),
            ));
        }

        let mut cleaned_keys = Vec::with_capacity(group.source_keys.len());
        for raw_key in group.source_keys {
            let key = raw_key.trim().to_string();
            if key.is_empty() {
                return Err(AppError::Business("sourceKey 不能为空".to_string()));
            }
            if !seen_keys.insert(key.clone()) {
                return Err(AppError::Business(
                    "来源键重复，每条来源只能归属一个活动分组".to_string(),
                ));
            }
            cleaned_keys.push(key);
        }

        result.push(ActivityEditGroupModel {
            sort_order: idx as i32,
            display_name: group
                .display_name
                .map(|s| s.trim().to_string())
                .filter(|s| !s.is_empty()),
            category_id: group.category_id.filter(|&id| id > 0),
            category_name: group
                .category_name
                .map(|s| s.trim().to_string())
                .filter(|s| !s.is_empty()),
            note: group
                .note
                .map(|s| s.trim().to_string())
                .filter(|s| !s.is_empty()),
            override_mask: group.override_mask,
            source_keys: cleaned_keys,
        });
    }

    Ok(result)
}

async fn load_groups_pool(
    pool: &SqlitePool,
    set_id: i64,
) -> Result<Vec<ActivityEditGroupModel>, AppError> {
    let rows = sqlx::query(
        "SELECT SortOrder, DisplayName, CategoryId, CategoryName, Note, OverrideMask, SourceKeysJson FROM ActivityEditGroups WHERE EditSetID = ? ORDER BY SortOrder ASC, ID ASC",
    )
    .bind(set_id)
    .fetch_all(pool)
    .await?;

    rows_to_groups(rows)
}

async fn load_groups_tx(
    tx: &mut Transaction<'_, Sqlite>,
    set_id: i64,
) -> Result<Vec<ActivityEditGroupModel>, AppError> {
    let rows = sqlx::query(
        "SELECT SortOrder, DisplayName, CategoryId, CategoryName, Note, OverrideMask, SourceKeysJson FROM ActivityEditGroups WHERE EditSetID = ? ORDER BY SortOrder ASC, ID ASC",
    )
    .bind(set_id)
    .fetch_all(&mut **tx)
    .await?;

    rows_to_groups(rows)
}

fn rows_to_groups(
    rows: Vec<sqlx::sqlite::SqliteRow>,
) -> Result<Vec<ActivityEditGroupModel>, AppError> {
    let mut groups = Vec::with_capacity(rows.len());
    for row in rows {
        let source_keys_json: String = row.get("SourceKeysJson");
        let source_keys: Vec<String> = serde_json::from_str(&source_keys_json)
            .map_err(|e| AppError::Internal(format!("解析 SourceKeysJson 失败: {}", e)))?;
        groups.push(ActivityEditGroupModel {
            sort_order: row.get::<i64, _>("SortOrder") as i32,
            display_name: row.get("DisplayName"),
            category_id: row.get("CategoryId"),
            category_name: row.get("CategoryName"),
            note: row.get("Note"),
            override_mask: row.get::<i64, _>("OverrideMask") as i32,
            source_keys,
        });
    }
    Ok(groups)
}

async fn insert_groups_tx(
    tx: &mut Transaction<'_, Sqlite>,
    set_id: i64,
    groups: &[ActivityEditGroupModel],
) -> Result<(), AppError> {
    for (idx, group) in groups.iter().enumerate() {
        let source_keys_json = serde_json::to_string(&group.source_keys)
            .map_err(|e| AppError::Internal(format!("序列化 SourceKeysJson 失败: {}", e)))?;
        sqlx::query(
            "INSERT INTO ActivityEditGroups (EditSetID, SortOrder, DisplayName, CategoryId, CategoryName, Note, OverrideMask, SourceKeysJson) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
        )
        .bind(set_id)
        .bind(idx as i64)
        .bind(&group.display_name)
        .bind(group.category_id)
        .bind(&group.category_name)
        .bind(&group.note)
        .bind(group.override_mask as i64)
        .bind(&source_keys_json)
        .execute(&mut **tx)
        .await?;
    }
    Ok(())
}

async fn push_history_tx(
    tx: &mut Transaction<'_, Sqlite>,
    local_date: &str,
    tz: &str,
    revision: i64,
    groups: &[ActivityEditGroupModel],
    created_at: &str,
) -> Result<(), AppError> {
    let snapshot_json = serde_json::to_string(groups)
        .map_err(|e| AppError::Internal(format!("序列化修正快照失败: {}", e)))?;

    sqlx::query(
        "INSERT INTO ActivityEditHistory (LocalDate, TimeZone, Revision, SnapshotJson, CreatedAt) VALUES (?, ?, ?, ?, ?)",
    )
    .bind(local_date)
    .bind(tz)
    .bind(revision)
    .bind(&snapshot_json)
    .bind(created_at)
    .execute(&mut **tx)
    .await?;

    sqlx::query(
        "DELETE FROM ActivityEditHistory WHERE LocalDate = ? AND TimeZone = ? AND ID NOT IN (SELECT ID FROM ActivityEditHistory WHERE LocalDate = ? AND TimeZone = ? ORDER BY ID DESC LIMIT ?)",
    )
    .bind(local_date)
    .bind(tz)
    .bind(local_date)
    .bind(tz)
    .bind(MAX_UNDO_HISTORY)
    .execute(&mut **tx)
    .await?;

    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::migrations;
    use sqlx::sqlite::SqliteConnectOptions;
    use std::str::FromStr;

    async fn test_pool() -> SqlitePool {
        let opts = SqliteConnectOptions::from_str("sqlite::memory:")
            .unwrap()
            .foreign_keys(true);
        let pool = SqlitePool::connect_with(opts).await.unwrap();
        migrations::run(&pool, "Asia/Shanghai").await.unwrap();
        pool
    }

    fn group(name: &str, keys: Vec<&str>) -> ActivityEditGroupModel {
        ActivityEditGroupModel {
            sort_order: 0,
            display_name: Some(name.to_string()),
            category_id: Some(1),
            category_name: Some("开发".to_string()),
            note: Some("notes".to_string()),
            override_mask: 7,
            source_keys: keys.into_iter().map(str::to_string).collect(),
        }
    }

    #[tokio::test]
    async fn save_conflict_duplicate_undo_and_reset_work_end_to_end() {
        let pool = test_pool().await;
        let date = NaiveDate::from_ymd_opt(2026, 12, 12).unwrap();

        let initial = ActivityEditsService::get_day_edits(&pool, date, "Asia/Shanghai")
            .await
            .unwrap();
        assert_eq!(initial.revision, 0);
        assert!(!initial.can_undo);
        assert!(initial.groups.is_empty());

        // Save revision 0 -> 1
        let saved = ActivityEditsService::save_day_edits(
            &pool,
            date,
            SaveActivityEditsRequest {
                timezone: "Asia/Shanghai".to_string(),
                expected_revision: 0,
                groups: vec![group("架构设计", vec!["app_session:code|100|200"])],
            },
        )
        .await
        .unwrap();
        assert_eq!(saved.revision, 1);
        assert!(saved.can_undo);
        assert_eq!(saved.groups.len(), 1);

        // Stale expectedRevision rejected
        let conflict = ActivityEditsService::save_day_edits(
            &pool,
            date,
            SaveActivityEditsRequest {
                timezone: "Asia/Shanghai".to_string(),
                expected_revision: 0,
                groups: vec![group("冲突", vec!["app_session:code|100|200"])],
            },
        )
        .await;
        assert!(conflict.unwrap_err().to_string().contains("revision conflict"));

        // Duplicate sourceKey rejected
        let duplicate = ActivityEditsService::save_day_edits(
            &pool,
            date,
            SaveActivityEditsRequest {
                timezone: "Asia/Shanghai".to_string(),
                expected_revision: 1,
                groups: vec![
                    group("A", vec!["app_session:code|100|200"]),
                    group("B", vec!["app_session:code|100|200"]),
                ],
            },
        )
        .await;
        assert!(duplicate.is_err());

        // Reset day pushes to undo stack and clears groups
        let reset = ActivityEditsService::reset_day_edits(&pool, date, "Asia/Shanghai", 1)
            .await
            .unwrap();
        assert_eq!(reset.revision, 2);
        assert!(reset.can_undo);
        assert!(reset.groups.is_empty());

        // Undo restores the reset groups
        let undone_reset = ActivityEditsService::undo_day_edits(
            &pool,
            date,
            UndoActivityEditsRequest {
                timezone: "Asia/Shanghai".to_string(),
                expected_revision: 2,
            },
        )
        .await
        .unwrap();
        assert_eq!(undone_reset.revision, 3);
        assert_eq!(undone_reset.groups.len(), 1);
        assert_eq!(undone_reset.groups[0].display_name.as_deref(), Some("架构设计"));

        // Push 22 edits to verify 20-entry undo cap
        let mut rev = undone_reset.revision;
        for step in 0..22 {
            let next = ActivityEditsService::save_day_edits(
                &pool,
                date,
                SaveActivityEditsRequest {
                    timezone: "Asia/Shanghai".to_string(),
                    expected_revision: rev,
                    groups: vec![group(
                        &format!("Step {step}"),
                        vec!["app_session:code|100|200"],
                    )],
                },
            )
            .await
            .unwrap();
            rev = next.revision;
        }

        let hist_count: i64 = sqlx::query_scalar(
            "SELECT COUNT(*) FROM ActivityEditHistory WHERE LocalDate = '2026-12-12' AND TimeZone = 'Asia/Shanghai'",
        )
        .fetch_one(&pool)
        .await
        .unwrap();
        assert_eq!(hist_count, 20);
    }
}
