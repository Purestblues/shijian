use axum::{
    extract::ws::{Message, WebSocket, WebSocketUpgrade},
    extract::State,
    response::IntoResponse,
    routing::get,
    Router,
};
use serde::Deserialize;
use sqlx::SqlitePool;
use std::path::PathBuf;
use std::sync::Arc;
use tokio::sync::{broadcast, RwLock, Semaphore};

use crate::models::request::AddUrlBrowseTimeRequest;
use crate::services::web_data::WebDataService;

pub const WEB_SENTRY_PROTOCOL_VERSION: u32 = 2;

pub struct SentryState {
    pub pool: SqlitePool,
    pub is_sleep: RwLock<bool>,
    pub tx: broadcast::Sender<String>,
    pub web_favicons_dir: PathBuf,
    pub semaphore: Arc<Semaphore>,
}

#[derive(Debug, Deserialize)]
struct WebBrowseData {
    /// 严格 v2 协议版本；旧 Tai / Taix 插件不携带此字段，直接拒绝
    #[serde(rename = "ProtocolVersion")]
    protocol_version: u32,
    #[serde(rename = "Url")]
    url: String,
    #[serde(rename = "Title")]
    title: Option<String>,
    #[serde(rename = "Icon")]
    icon: Option<String>,
    #[serde(rename = "Duration")]
    duration: i64,
    #[serde(rename = "ActiveTime")]
    active_time: i64,
    /// 必填浏览器标识（如 chrome / edge / brave / vivaldi / opera / arc / firefox / safari）
    #[serde(rename = "Browser")]
    browser: String,
}

fn parse_browse_data_v2(text: &str) -> Result<WebBrowseData, String> {
    let data: WebBrowseData =
        serde_json::from_str(text).map_err(|e| format!("Failed to parse browse data: {}", e))?;
    if data.protocol_version != WEB_SENTRY_PROTOCOL_VERSION {
        return Err(format!(
            "Unsupported protocol version: {} (expected {})",
            data.protocol_version, WEB_SENTRY_PROTOCOL_VERSION
        ));
    }
    if data.browser.trim().is_empty() {
        return Err("Missing Browser identifier".to_string());
    }
    Ok(data)
}

pub fn router(state: Arc<SentryState>) -> Router {
    Router::new()
        .route("/ws/web-sentry", get(ws_handler))
        .with_state(state)
}

async fn ws_handler(
    ws: WebSocketUpgrade,
    State(state): State<Arc<SentryState>>,
) -> impl IntoResponse {
    ws.on_upgrade(move |socket| handle_socket(socket, state))
}

async fn handle_socket(mut socket: WebSocket, state: Arc<SentryState>) {
    let mut rx = state.tx.subscribe();

    loop {
        tokio::select! {
            msg = socket.recv() => {
                match msg {
                    Some(Ok(Message::Text(text))) => {
                        if text == "ping" {
                            let _ = socket.send(Message::Text("pong".to_string())).await;
                            continue;
                        }
                        if text == "pong" {
                            continue;
                        }

                        if text == "sleep" {
                            let _ = state.tx.send("sleep".to_string());
                            continue;
                        }

                        if text == "wake" {
                            let _ = state.tx.send("wake".to_string());
                            continue;
                        }

                        match parse_browse_data_v2(&text) {
                            Ok(data) => {
                                let state = state.clone();
                                tokio::spawn(async move {
                                    let Ok(_permit) = state.semaphore.clone().try_acquire_owned() else {
                                        tracing::warn!("[WebSentry] Too many concurrent tasks, dropping browse data");
                                        return;
                                    };
                                    handle_browse_data(state, data).await;
                                });
                            }
                            Err(e) => {
                                tracing::debug!("[WebSentry] Rejecting message: {}", e);
                            }
                        }
                    }
                    Some(Ok(Message::Close(_))) | None => break,
                    _ => {}
                }
            }
            Ok(msg) = rx.recv() => {
                let _ = socket.send(Message::Text(msg)).await;
            }
        }
    }
}

async fn handle_browse_data(state: Arc<SentryState>, data: WebBrowseData) {
    let date_time = chrono::DateTime::from_timestamp(data.active_time, 0);
    let req = AddUrlBrowseTimeRequest {
        url: data.url,
        title: data.title,
        duration: data.duration,
        date_time,
        icon_url: data.icon,
        browser: Some(data.browser),
    };

    let favicons_dir = &state.web_favicons_dir;
    let _ = WebDataService::add_url_browse_time(
        &state.pool,
        req,
        Some(favicons_dir),
    ).await;
}

#[cfg(test)]
mod tests {
    use super::*;
    use axum::body::Body;
    use axum::http::{Request, StatusCode};
    use tower::ServiceExt;

    #[test]
    fn rejects_legacy_payload_without_protocol_version() {
        let legacy = r#"{"Url":"https://example.com","Title":"Example","Icon":"","Duration":10,"ActiveTime":1700000000}"#;
        assert!(parse_browse_data_v2(legacy).is_err());
    }

    #[test]
    fn rejects_wrong_protocol_version_and_empty_browser() {
        let bad_ver = r#"{"ProtocolVersion":1,"Url":"https://example.com","Duration":10,"ActiveTime":1700000000,"Browser":"chrome"}"#;
        assert!(parse_browse_data_v2(bad_ver).is_err());

        let empty_browser = r#"{"ProtocolVersion":2,"Url":"https://example.com","Duration":10,"ActiveTime":1700000000,"Browser":"   "}"#;
        assert!(parse_browse_data_v2(empty_browser).is_err());
    }

    #[test]
    fn accepts_valid_v2_payload() {
        let valid = r#"{"ProtocolVersion":2,"Url":"https://example.com","Title":"Ex","Icon":"","Duration":15,"ActiveTime":1700000000,"Browser":"edge"}"#;
        let parsed = parse_browse_data_v2(valid).expect("v2 payload should parse");
        assert_eq!(parsed.protocol_version, 2);
        assert_eq!(parsed.browser, "edge");
        assert_eq!(parsed.duration, 15);
    }

    #[tokio::test]
    async fn legacy_route_tai_web_sentry_is_removed() {
        let pool = SqlitePool::connect("sqlite::memory:").await.unwrap();
        let (tx, _) = broadcast::channel(4);
        let state = Arc::new(SentryState {
            pool,
            is_sleep: RwLock::new(false),
            tx,
            web_favicons_dir: PathBuf::from("."),
            semaphore: Arc::new(Semaphore::new(4)),
        });
        let app = router(state);

        let resp = app
            .clone()
            .oneshot(
                Request::builder()
                    .uri("/TaiWebSentry")
                    .body(Body::empty())
                    .unwrap(),
            )
            .await
            .unwrap();
        assert_eq!(resp.status(), StatusCode::NOT_FOUND);

        // /ws/web-sentry 存在，但非 WebSocket Upgrade 请求返回 400/426 而非 404
        let new_resp = app
            .oneshot(
                Request::builder()
                    .uri("/ws/web-sentry")
                    .body(Body::empty())
                    .unwrap(),
            )
            .await
            .unwrap();
        assert_ne!(new_resp.status(), StatusCode::NOT_FOUND);
    }
}
