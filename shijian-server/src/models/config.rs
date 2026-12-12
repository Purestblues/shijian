use base64::Engine as _;
use crate::constants;
use serde::{Deserialize, Serialize};

/// 当前配置版本号
/// 添加新字段时必须升级此版本号！
/// 这样可以确保服务端触发 migrate() 和 persist()，补全缺失字段
///
/// 历史版本变更：
/// - v1: 初始版本
/// - v2: 添加 Shortcut 配置
/// - v3: 添加 DataRetentionDays
/// - v4: 添加 WindowGradientScheme, IsSaveWindowSize, InactiveThreshold, MaxSoundDuration
/// - v5: 添加 MotionMode（客户端动效开关，0 跟随系统 / 1 始终开启 / 2 始终关闭）
/// - v6: 添加 DefaultBrowser（历史站点记录没有浏览器标识时归属给谁）
/// - v7: 添加 WebDav 云同步配置（N15）
/// - v8: 添加 Mcp 本地 AI 接入配置（默认关闭 + Bearer Token）
/// - v9: 添加 WindowTitle 窗口标题采集与脱敏配置（默认关闭）
/// - v10: 添加 AiReview 每日回顾可选 AI / ACP 整理配置（默认关闭，不含密钥）
/// - v11: 升级 AiReview 为多引擎配置（API + 标准 ACP）、任务分工、分层数据授权与主动分析调度（不含密钥）
pub const CURRENT_CONFIG_VERSION: u32 = 11;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct ConfigModel {
    #[serde(rename = "Version", default)]
    pub version: u32,
    #[serde(rename = "General")]
    pub general: GeneralModel,
    #[serde(rename = "Behavior")]
    pub behavior: BehaviorModel,
    #[serde(rename = "Shortcut")]
    pub shortcut: ShortcutModel,
    #[serde(rename = "WebDav")]
    pub webdav: WebDavModel,
    #[serde(rename = "Mcp")]
    pub mcp: McpModel,
    #[serde(rename = "WindowTitle")]
    pub window_title: WindowTitleModel,
    #[serde(rename = "AiReview")]
    pub ai_review: AiReviewModel,
}

impl Default for ConfigModel {
    fn default() -> Self {
        Self {
            version: CURRENT_CONFIG_VERSION,
            general: GeneralModel::default(),
            behavior: BehaviorModel::default(),
            shortcut: ShortcutModel::default(),
            webdav: WebDavModel::default(),
            mcp: McpModel::default(),
            window_title: WindowTitleModel::default(),
            ai_review: AiReviewModel::default(),
        }
    }
}

impl ConfigModel {
    pub fn validate(&self) -> Result<(), String> {
        if self.version == 0 {
            return Err("配置版本缺失或无效".to_string());
        }

        let sync_url = self.general.sync_url.trim();
        if !sync_url.is_empty()
            && !sync_url.starts_with("http://") && !sync_url.starts_with("https://") {
                return Err("同步地址(SyncUrl)必须以 http:// 或 https:// 开头".to_string());
            }

        if self.general.data_retention_days < 1 || self.general.data_retention_days > 9999 {
            return Err("数据保存天数必须在 1 到 9999 之间".to_string());
        }

        if self.behavior.inactive_threshold < 1 || self.behavior.inactive_threshold > 60 {
            return Err("空闲阈值必须在 1 到 60 分钟之间".to_string());
        }

        if self.behavior.max_sound_duration < 15
            || self.behavior.max_sound_duration > 480
            || self.behavior.max_sound_duration % 15 != 0 {
            return Err("声音持续时间必须在 15 到 480 分钟之间，且为 15 的倍数".to_string());
        }

        let webdav_url = self.webdav.url.trim();
        if !webdav_url.is_empty()
            && !webdav_url.starts_with("http://")
            && !webdav_url.starts_with("https://")
        {
            return Err("WebDAV 地址必须以 http:// 或 https:// 开头".to_string());
        }

        if self.webdav.enabled && webdav_url.is_empty() {
            return Err("启用 WebDAV 云同步前请先填写服务器地址".to_string());
        }

        if self.window_title.retention_days < 1 || self.window_title.retention_days > 365 {
            return Err("窗口标题保留天数必须在 1 到 365 之间".to_string());
        }

        let mode = self.window_title.redaction_mode.trim();
        if mode != "mask" && mode != "drop" {
            return Err("窗口标题脱敏模式仅支持 mask 或 drop".to_string());
        }

        let ai_provider = self.ai_review.provider.trim();
        if ai_provider != "openai" && ai_provider != "acp" {
            return Err("AI 整理模式仅支持 openai 或 acp".to_string());
        }

        let ai_endpoint = self.ai_review.endpoint.trim();
        if !ai_endpoint.is_empty()
            && !ai_endpoint.starts_with("http://")
            && !ai_endpoint.starts_with("https://")
        {
            return Err("AI 接口地址必须以 http:// 或 https:// 开头".to_string());
        }

        if self.ai_review.daily_refresh_min_minutes < 5
            || self.ai_review.daily_refresh_min_minutes > 720
        {
            return Err("AI 每日主动刷新间隔必须在 5 到 720 分钟之间".to_string());
        }

        for engine in &self.ai_review.engines {
            if engine.id.trim().is_empty() {
                return Err("AI 引擎配置缺少有效 ID".to_string());
            }
            let kind = engine.kind.trim();
            if kind != "openai" && kind != "acp" {
                return Err("AI 引擎类型仅支持 openai 或 acp".to_string());
            }
            if kind == "openai" {
                let endpoint = engine.endpoint.trim();
                if !endpoint.is_empty()
                    && !endpoint.starts_with("http://")
                    && !endpoint.starts_with("https://")
                {
                    return Err("AI 引擎接口地址必须以 http:// 或 https:// 开头".to_string());
                }
            }
        }

        Ok(())
    }

    /// 版本迁移：处理版本升级时的特殊逻辑
    /// 新增字段由 serde(default) 自动填充，这里只需升级版本号
    pub fn migrate(&mut self) {
        if self.version >= CURRENT_CONFIG_VERSION {
            return;
        }

        self.version = CURRENT_CONFIG_VERSION;
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct GeneralModel {
    #[serde(rename = "Theme")]
    pub theme: i32,
    #[serde(rename = "ThemeColor")]
    pub theme_color: String,
    #[serde(rename = "Language")]
    pub language: i32,
    #[serde(rename = "StartPage")]
    pub start_page: i32,
    #[serde(rename = "IsAutoUpdate")]
    pub is_auto_update: bool,
    #[serde(rename = "IndexPageFrequentUseNum")]
    pub index_page_frequent_use_num: i32,
    #[serde(rename = "IndexPageMoreNum")]
    pub index_page_more_num: i32,
    #[serde(rename = "IsWebEnabled")]
    pub is_web_enabled: bool,
    #[serde(rename = "IsEnableTray")]
    pub is_enable_tray: bool,
    #[serde(rename = "SyncUrl")]
    pub sync_url: String,
    #[serde(rename = "DataRetentionDays")]
    pub data_retention_days: i32,
    #[serde(rename = "WindowGradientScheme")]
    pub window_gradient_scheme: i32,
    #[serde(rename = "IsSaveWindowSize")]
    pub is_save_window_size: bool,
    #[serde(rename = "MotionMode")]
    pub motion_mode: i32,
    /// 默认浏览器（chrome / firefox / safari / …）。
    /// 早期扩展上报的站点记录没有浏览器标识（`BrowserRef` 为 NULL），统一归给它；
    /// 空串表示还没选过，此时按「浏览日志里出现最多的标识」自动推荐。
    #[serde(rename = "DefaultBrowser")]
    pub default_browser: String,
}

impl Default for GeneralModel {
    fn default() -> Self {
        Self {
            theme: 0,
            theme_color: "#FFFF1BBC".to_string(),
            language: 0,
            start_page: 0,
            is_auto_update: true,
            index_page_frequent_use_num: constants::DEFAULT_FREQUENT_USE_NUM,
            index_page_more_num: constants::DEFAULT_MORE_NUM,
            is_web_enabled: false,
            is_enable_tray: true,
            sync_url: String::new(),
            data_retention_days: 31,
            window_gradient_scheme: 3,
            is_save_window_size: false,
            motion_mode: 0,
            default_browser: String::new(),
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct BehaviorModel {
    #[serde(rename = "IsSleepWatch")]
    pub is_sleep_watch: bool,
    #[serde(rename = "IgnoreProcessList")]
    pub ignore_process_list: Vec<String>,
    #[serde(rename = "IgnoreUrlList", alias = "IgnoreURLList")]
    pub ignore_url_list: Vec<String>,
    #[serde(rename = "IsWhiteList")]
    pub is_white_list: bool,
    #[serde(rename = "ProcessWhiteList")]
    pub process_white_list: Vec<String>,
    #[serde(rename = "InactiveThreshold")]
    pub inactive_threshold: i32,
    #[serde(rename = "MaxSoundDuration")]
    pub max_sound_duration: i32,
}

impl Default for BehaviorModel {
    fn default() -> Self {
        Self {
            is_sleep_watch: true,
            ignore_process_list: vec!["ShiJian".to_string(), "Tai".to_string()],
            ignore_url_list: Vec::new(),
            is_white_list: false,
            process_white_list: Vec::new(),
            inactive_threshold: 15,
            max_sound_duration: 120,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct ShortcutModel {
    #[serde(rename = "Refresh")]
    pub refresh: String,
    #[serde(rename = "Search")]
    pub search: String,
    #[serde(rename = "NavigateBack")]
    pub navigate_back: String,
}

impl Default for ShortcutModel {
    fn default() -> Self {
        Self {
            refresh: "F5".to_string(),
            search: "Ctrl+K".to_string(),
            navigate_back: "Alt+Left".to_string(),
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct WebDavModel {
    #[serde(rename = "Enabled")]
    pub enabled: bool,
    #[serde(rename = "Url")]
    pub url: String,
    #[serde(rename = "Username")]
    pub username: String,
    #[serde(rename = "Password")]
    pub password: String,
    #[serde(rename = "RemoteFolder")]
    pub remote_folder: String,
    /// 同步策略: "manual" | "startup" | "hourly" | "daily"
    #[serde(rename = "SyncMode")]
    pub sync_mode: String,
    #[serde(rename = "MergeOnSync")]
    pub merge_on_sync: bool,
    #[serde(rename = "LastSyncAtUtc")]
    pub last_sync_at_utc: String,
    #[serde(rename = "LastSyncStatus")]
    pub last_sync_status: String,
}

impl Default for WebDavModel {
    fn default() -> Self {
        Self {
            enabled: false,
            url: String::new(),
            username: String::new(),
            password: String::new(),
            remote_folder: "ShiJian".to_string(),
            sync_mode: "manual".to_string(),
            merge_on_sync: true,
            last_sync_at_utc: String::new(),
            last_sync_status: String::new(),
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(default)]
pub struct McpModel {
    #[serde(rename = "Enabled")]
    pub enabled: bool,
    #[serde(rename = "Token")]
    pub token: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct WindowTitleModel {
    #[serde(rename = "Enabled")]
    pub enabled: bool,
    #[serde(rename = "AllowedApps")]
    pub allowed_apps: Vec<String>,
    #[serde(rename = "SensitiveKeywords")]
    pub sensitive_keywords: Vec<String>,
    #[serde(rename = "RedactionMode")]
    pub redaction_mode: String,
    #[serde(rename = "RetentionDays")]
    pub retention_days: i32,
}

impl Default for WindowTitleModel {
    fn default() -> Self {
        Self {
            enabled: false,
            allowed_apps: Vec::new(),
            sensitive_keywords: Vec::new(),
            redaction_mode: "mask".to_string(),
            retention_days: 7,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct AiEngineProfileModel {
    #[serde(rename = "Id")]
    pub id: String,
    #[serde(rename = "Name")]
    pub name: String,
    #[serde(rename = "Kind")]
    pub kind: String,
    #[serde(rename = "Enabled")]
    pub enabled: bool,
    #[serde(rename = "Endpoint")]
    pub endpoint: String,
    #[serde(rename = "Model")]
    pub model: String,
    #[serde(rename = "AcpCommand")]
    pub acp_command: String,
    #[serde(rename = "AcpArgs")]
    pub acp_args: String,
    #[serde(rename = "IsAutoDetected")]
    pub is_auto_detected: bool,
}

impl Default for AiEngineProfileModel {
    fn default() -> Self {
        Self {
            id: String::new(),
            name: String::new(),
            kind: "openai".to_string(),
            enabled: true,
            endpoint: String::new(),
            model: String::new(),
            acp_command: String::new(),
            acp_args: String::new(),
            is_auto_detected: false,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct AiReviewModel {
    #[serde(rename = "Enabled")]
    pub enabled: bool,
    #[serde(rename = "Provider")]
    pub provider: String,
    #[serde(rename = "Endpoint")]
    pub endpoint: String,
    #[serde(rename = "Model")]
    pub model: String,
    #[serde(rename = "AcpCommand")]
    pub acp_command: String,
    #[serde(rename = "AcpArgs")]
    pub acp_args: String,
    #[serde(rename = "Engines")]
    pub engines: Vec<AiEngineProfileModel>,
    #[serde(rename = "PrimaryEngineId")]
    pub primary_engine_id: String,
    #[serde(rename = "DailyEngineId")]
    pub daily_engine_id: String,
    #[serde(rename = "DeepReportEngineId")]
    pub deep_report_engine_id: String,
    #[serde(rename = "EnableFallback")]
    pub enable_fallback: bool,
    #[serde(rename = "IncludeWindowTitles")]
    pub include_window_titles: bool,
    #[serde(rename = "IncludeWebTitles")]
    pub include_web_titles: bool,
    #[serde(rename = "SensitiveKeywords")]
    pub sensitive_keywords: Vec<String>,
    #[serde(rename = "AutoAnalyzeDaily")]
    pub auto_analyze_daily: bool,
    #[serde(rename = "AutoAnalyzeWeekly")]
    pub auto_analyze_weekly: bool,
    #[serde(rename = "DailyRefreshMinMinutes")]
    pub daily_refresh_min_minutes: i32,
}

impl Default for AiReviewModel {
    fn default() -> Self {
        Self {
            enabled: false,
            provider: "openai".to_string(),
            endpoint: "https://api.openai.com/v1".to_string(),
            model: "gpt-4o-mini".to_string(),
            acp_command: String::new(),
            acp_args: String::new(),
            engines: Vec::new(),
            primary_engine_id: String::new(),
            daily_engine_id: String::new(),
            deep_report_engine_id: String::new(),
            enable_fallback: true,
            include_window_titles: false,
            include_web_titles: false,
            sensitive_keywords: Vec::new(),
            auto_analyze_daily: true,
            auto_analyze_weekly: true,
            daily_refresh_min_minutes: 30,
        }
    }
}

impl ConfigModel {
    /// 启用 MCP 但未设置 Token 时自动生成一个本地高熵 Bearer Token
    pub fn ensure_mcp_token(&mut self) {
        if self.mcp.enabled && self.mcp.token.trim().is_empty() {
            self.mcp.token = generate_mcp_token();
        }
    }
}

/// 生成本地高熵 MCP Bearer Token（`sj_mcp_<base64url>`）
pub fn generate_mcp_token() -> String {
    let mut bytes = [0u8; 24];
    if fill_os_random(&mut bytes).is_err() {
        // 兜底：使用时间戳 + 地址熵经 SHA-256 哈希，确保任何平台都不会 panic
        use sha2::{Digest, Sha256};
        let mut hasher = Sha256::new();
        let now = std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|d| d.as_nanos())
            .unwrap_or(0);
        hasher.update(now.to_le_bytes());
        hasher.update(std::process::id().to_le_bytes());
        hasher.update((&bytes as *const _ as usize).to_le_bytes());
        let digest = hasher.finalize();
        bytes.copy_from_slice(&digest[..24]);
    }
    let encoded = base64::engine::general_purpose::URL_SAFE_NO_PAD.encode(bytes);
    format!("sj_mcp_{encoded}")
}

#[cfg(windows)]
fn fill_os_random(buf: &mut [u8]) -> Result<(), ()> {
    #[link(name = "bcrypt")]
    extern "system" {
        fn BCryptGenRandom(
            hAlgorithm: *mut core::ffi::c_void,
            pbBuffer: *mut u8,
            cbBuffer: u32,
            dwFlags: u32,
        ) -> i32;
    }
    const BCRYPT_USE_SYSTEM_PREFERRED_RNG: u32 = 0x0000_0002;
    let status = unsafe {
        BCryptGenRandom(
            core::ptr::null_mut(),
            buf.as_mut_ptr(),
            buf.len() as u32,
            BCRYPT_USE_SYSTEM_PREFERRED_RNG,
        )
    };
    if status == 0 {
        Ok(())
    } else {
        Err(())
    }
}

#[cfg(unix)]
fn fill_os_random(buf: &mut [u8]) -> Result<(), ()> {
    use std::io::Read;
    let mut f = std::fs::File::open("/dev/urandom").map_err(|_| ())?;
    f.read_exact(buf).map_err(|_| ())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn ai_review_config_defaults_disabled_and_validates() {
        let mut cfg = ConfigModel::default();
        assert_eq!(cfg.version, 11);
        assert!(!cfg.ai_review.enabled);
        assert_eq!(cfg.ai_review.provider, "openai");
        assert!(cfg.ai_review.engines.is_empty());
        assert!(cfg.ai_review.enable_fallback);
        assert!(!cfg.ai_review.include_window_titles);
        assert!(!cfg.ai_review.include_web_titles);
        assert!(cfg.ai_review.auto_analyze_daily);
        assert!(cfg.ai_review.auto_analyze_weekly);
        assert_eq!(cfg.ai_review.daily_refresh_min_minutes, 30);
        assert!(cfg.validate().is_ok());

        cfg.ai_review.provider = "acp".to_string();
        assert!(cfg.validate().is_ok());

        cfg.ai_review.provider = "invalid".to_string();
        assert!(cfg.validate().is_err());

        cfg.ai_review.provider = "openai".to_string();
        cfg.ai_review.endpoint = "ftp://bad.example".to_string();
        assert!(cfg.validate().is_err());
    }

    #[test]
    fn ai_review_v11_multi_engine_config_validates() {
        let mut cfg = ConfigModel::default();
        cfg.ai_review.engines.push(AiEngineProfileModel {
            id: "openai-1".to_string(),
            name: "DeepSeek".to_string(),
            kind: "openai".to_string(),
            enabled: true,
            endpoint: "https://api.deepseek.com/v1".to_string(),
            model: "deepseek-chat".to_string(),
            ..Default::default()
        });
        cfg.ai_review.engines.push(AiEngineProfileModel {
            id: "acp-opencode".to_string(),
            name: "OpenCode ACP".to_string(),
            kind: "acp".to_string(),
            enabled: true,
            acp_command: "opencode".to_string(),
            acp_args: "acp".to_string(),
            is_auto_detected: true,
            ..Default::default()
        });
        assert!(cfg.validate().is_ok());

        cfg.ai_review.daily_refresh_min_minutes = 2;
        assert!(cfg.validate().is_err());
        cfg.ai_review.daily_refresh_min_minutes = 30;

        cfg.ai_review.engines[0].kind = "unknown".to_string();
        assert!(cfg.validate().is_err());

        cfg.ai_review.engines[0].kind = "openai".to_string();
        cfg.ai_review.engines[0].endpoint = "ws://bad.example".to_string();
        assert!(cfg.validate().is_err());

        cfg.ai_review.engines[0].endpoint = "https://api.deepseek.com/v1".to_string();
        cfg.ai_review.engines[0].id = "   ".to_string();
        assert!(cfg.validate().is_err());
    }
}


