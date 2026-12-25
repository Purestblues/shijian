use std::net::SocketAddr;
use std::sync::Arc;
use tokio::net::TcpListener;
use tokio::sync::watch;

use crate::routes::web_sentry::SentryState;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct WebSentryConfig {
    pub enabled: bool,
    pub port: u16,
}

impl Default for WebSentryConfig {
    fn default() -> Self {
        Self {
            enabled: false,
            port: crate::constants::DEFAULT_WEBSOCKET_PORT,
        }
    }
}

pub async fn run(mut rx: watch::Receiver<WebSentryConfig>, sentry_state: Arc<SentryState>) {
    let mut current_cfg = *rx.borrow();

    loop {
        if current_cfg.enabled {
            let ws_addr: SocketAddr = format!("127.0.0.1:{}", current_cfg.port).parse().unwrap();
            match TcpListener::bind(ws_addr).await {
                Ok(listener) => {
                    let app = crate::routes::web_sentry::router(sentry_state.clone());
                    let (shutdown_tx, shutdown_rx) = tokio::sync::oneshot::channel::<()>();
                    let server = axum::serve(listener, app).with_graceful_shutdown(async move {
                        let _ = shutdown_rx.await;
                    });

                    tracing::info!(
                        "WebSocket listening on ws://{}/ws/web-sentry",
                        ws_addr
                    );
                    let server_handle = tokio::spawn(async move {
                        if let Err(e) = server.await {
                            tracing::error!("WebSocket server error: {}", e);
                        }
                    });

                    // 等待开关或端口变化，或通道关闭
                    loop {
                        match rx.changed().await {
                            Ok(()) => {
                                let next_cfg = *rx.borrow();
                                if next_cfg != current_cfg {
                                    current_cfg = next_cfg;
                                    break;
                                }
                            }
                            Err(_) => {
                                let _ = shutdown_tx.send(());
                                let _ = server_handle.await;
                                return;
                            }
                        }
                    }

                    let _ = shutdown_tx.send(());
                    let _ = server_handle.await;
                    tracing::info!("WebSocket server stopped (addr={})", ws_addr);
                }
                Err(e) => {
                    tracing::warn!(
                        "WebSocket 端口 {} 绑定失败（{}），将在配置再次变更后重试",
                        ws_addr,
                        e
                    );
                    match rx.changed().await {
                        Ok(()) => current_cfg = *rx.borrow(),
                        Err(_) => return,
                    }
                }
            }
        } else {
            tracing::info!("WebSocket server disabled by config");
            match rx.changed().await {
                Ok(()) => current_cfg = *rx.borrow(),
                Err(_) => return,
            }
        }
    }
}
