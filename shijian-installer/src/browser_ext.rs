//! 内置浏览器扩展路径解析与 Firefox 企业策略（ExtensionSettings）增量维护。
//!
//! 原则：
//! - Chrome / Edge：由安装器把扩展解压到 `<install_dir>\browser-extension\chrome`，并在完成页引导用户首次加载；
//!   后续升级直接覆盖该目录即可同步更新。
//! - Firefox：仅当安装包内存在 Mozilla AMO 签名的 `shijian-web-sentry.xpi` 时，才以**增量合并**方式
//!   写入 `HKLM\SOFTWARE\Policies\Mozilla\Firefox\ExtensionSettings`，绝不覆盖用户或其他软件的策略。
//! - 卸载：仅摘除 `shijian-web-sentry@shijian.app` 单条记录，不触碰其余策略或用户数据。

use std::path::{Path, PathBuf};

use anyhow::Result;

pub const FIREFOX_EXT_ID: &str = "shijian-web-sentry@shijian.app";
pub const CHROME_EXT_REL: &str = "browser-extension\\chrome";
pub const FIREFOX_XPI_REL: &str = "browser-extension\\firefox\\shijian-web-sentry.xpi";

#[cfg(target_os = "windows")]
const FIREFOX_POLICY_KEY: &str = r"HKLM\SOFTWARE\Policies\Mozilla\Firefox";
#[cfg(target_os = "windows")]
const EXTENSION_SETTINGS_VALUE: &str = "ExtensionSettings";

pub fn chrome_ext_dir(install_dir: &Path) -> PathBuf {
    install_dir.join("browser-extension").join("chrome")
}

pub fn firefox_signed_xpi_path(install_dir: &Path) -> PathBuf {
    install_dir
        .join("browser-extension")
        .join("firefox")
        .join("shijian-web-sentry.xpi")
}

/// 将本地路径转换为合规的 `file:///` URL，保留盘符冒号与路径分隔符，对空格等做百分号编码。
pub fn path_to_file_url(path: &Path) -> String {
    let raw = path.to_string_lossy().replace('\\', "/");
    let mut encoded = String::with_capacity(raw.len() + 16);
    for (idx, b) in raw.bytes().enumerate() {
        let is_drive_colon = idx == 1 && b == b':' && raw.as_bytes()[0].is_ascii_alphabetic();
        if is_drive_colon
            || b.is_ascii_alphanumeric()
            || matches!(b, b'/' | b'-' | b'_' | b'.' | b'~')
        {
            encoded.push(b as char);
        } else {
            encoded.push_str(&format!("%{:02X}", b));
        }
    }
    if encoded.starts_with('/') {
        format!("file://{}", encoded)
    } else {
        format!("file:///{}", encoded)
    }
}

/// 增量合并 Firefox `ExtensionSettings` JSON，保留其他扩展的所有现有策略。
pub fn merge_firefox_extension_settings(
    existing_json: Option<&str>,
    ext_id: &str,
    install_url: &str,
) -> String {
    let mut root = existing_json
        .and_then(|s| serde_json::from_str::<serde_json::Value>(s).ok())
        .and_then(|v| match v {
            serde_json::Value::Object(map) => Some(map),
            _ => None,
        })
        .unwrap_or_default();

    root.insert(
        ext_id.to_string(),
        serde_json::json!({
            "installation_mode": "normal_installed",
            "install_url": install_url
        }),
    );

    serde_json::Value::Object(root).to_string()
}

/// 仅从 `ExtensionSettings` JSON 中移除指定扩展条目；若对象为空则返回 `None` 表示可删除该值。
pub fn remove_firefox_extension_settings(existing_json: &str, ext_id: &str) -> Option<String> {
    let mut map = match serde_json::from_str::<serde_json::Value>(existing_json).ok()? {
        serde_json::Value::Object(map) => map,
        _ => return None,
    };
    map.remove(ext_id);
    if map.is_empty() {
        None
    } else {
        Some(serde_json::Value::Object(map).to_string())
    }
}

#[cfg(target_os = "windows")]
fn read_extension_settings_registry() -> Option<String> {
    use std::os::windows::process::CommandExt;
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;

    let output = std::process::Command::new("reg")
        .args(["query", FIREFOX_POLICY_KEY, "/v", EXTENSION_SETTINGS_VALUE])
        .creation_flags(CREATE_NO_WINDOW)
        .output()
        .ok()?;
    if !output.status.success() {
        return None;
    }
    let stdout = String::from_utf8_lossy(&output.stdout);
    for line in stdout.lines() {
        let trimmed = line.trim();
        if !trimmed.starts_with(EXTENSION_SETTINGS_VALUE) {
            continue;
        }
        // 形如: ExtensionSettings    REG_SZ    {"...": {...}}
        if let Some(pos) = trimmed.find('{') {
            return Some(trimmed[pos..].trim().to_string());
        }
    }
    None
}

#[cfg(target_os = "windows")]
pub fn install_firefox_policy(install_dir: &Path) -> Result<bool> {
    use std::os::windows::process::CommandExt;
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;

    let xpi_path = firefox_signed_xpi_path(install_dir);
    if !xpi_path.is_file() {
        return Ok(false);
    }

    let install_url = path_to_file_url(&xpi_path);
    let existing = read_extension_settings_registry();
    let merged =
        merge_firefox_extension_settings(existing.as_deref(), FIREFOX_EXT_ID, &install_url);

    let status = std::process::Command::new("reg")
        .args([
            "add",
            FIREFOX_POLICY_KEY,
            "/v",
            EXTENSION_SETTINGS_VALUE,
            "/t",
            "REG_SZ",
            "/d",
            &merged,
            "/f",
        ])
        .creation_flags(CREATE_NO_WINDOW)
        .status()?;

    if !status.success() {
        anyhow::bail!("写入 Firefox ExtensionSettings 注册表策略失败（exit={:?}）", status.code());
    }
    Ok(true)
}

#[cfg(not(target_os = "windows"))]
pub fn install_firefox_policy(_install_dir: &Path) -> Result<bool> {
    Ok(false)
}

#[cfg(target_os = "windows")]
pub fn uninstall_firefox_policy() -> Result<()> {
    use std::os::windows::process::CommandExt;
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;

    let Some(existing) = read_extension_settings_registry() else {
        return Ok(());
    };

    match remove_firefox_extension_settings(&existing, FIREFOX_EXT_ID) {
        Some(updated) => {
            let _ = std::process::Command::new("reg")
                .args([
                    "add",
                    FIREFOX_POLICY_KEY,
                    "/v",
                    EXTENSION_SETTINGS_VALUE,
                    "/t",
                    "REG_SZ",
                    "/d",
                    &updated,
                    "/f",
                ])
                .creation_flags(CREATE_NO_WINDOW)
                .status();
        }
        None => {
            let _ = std::process::Command::new("reg")
                .args([
                    "delete",
                    FIREFOX_POLICY_KEY,
                    "/v",
                    EXTENSION_SETTINGS_VALUE,
                    "/f",
                ])
                .creation_flags(CREATE_NO_WINDOW)
                .status();
        }
    }
    Ok(())
}

#[cfg(not(target_os = "windows"))]
pub fn uninstall_firefox_policy() -> Result<()> {
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn converts_windows_path_with_spaces_to_file_url() {
        let p = Path::new(r"C:\Program Files\ShiJian\browser-extension\firefox\shijian-web-sentry.xpi");
        assert_eq!(
            path_to_file_url(p),
            "file:///C:/Program%20Files/ShiJian/browser-extension/firefox/shijian-web-sentry.xpi"
        );
    }

    #[test]
    fn merges_extension_settings_preserving_existing_entries() {
        let existing = r#"{"other@example.com":{"installation_mode":"force_installed","install_url":"https://example.com/a.xpi"}}"#;
        let merged = merge_firefox_extension_settings(
            Some(existing),
            FIREFOX_EXT_ID,
            "file:///C:/ShiJian/ext.xpi",
        );
        let parsed: serde_json::Value = serde_json::from_str(&merged).unwrap();
        assert_eq!(
            parsed["other@example.com"]["installation_mode"],
            "force_installed"
        );
        assert_eq!(
            parsed[FIREFOX_EXT_ID]["installation_mode"],
            "normal_installed"
        );
        assert_eq!(
            parsed[FIREFOX_EXT_ID]["install_url"],
            "file:///C:/ShiJian/ext.xpi"
        );
    }

    #[test]
    fn merges_from_empty_or_invalid_json() {
        let merged = merge_firefox_extension_settings(
            Some("not-json"),
            FIREFOX_EXT_ID,
            "file:///C:/ShiJian/ext.xpi",
        );
        let parsed: serde_json::Value = serde_json::from_str(&merged).unwrap();
        assert_eq!(
            parsed[FIREFOX_EXT_ID]["install_url"],
            "file:///C:/ShiJian/ext.xpi"
        );
    }

    #[test]
    fn removes_only_target_extension_entry() {
        let existing = r#"{"other@example.com":{"installation_mode":"allowed"},"shijian-web-sentry@shijian.app":{"installation_mode":"normal_installed","install_url":"file:///C:/a.xpi"}}"#;
        let updated = remove_firefox_extension_settings(existing, FIREFOX_EXT_ID).unwrap();
        let parsed: serde_json::Value = serde_json::from_str(&updated).unwrap();
        assert!(parsed.get(FIREFOX_EXT_ID).is_none());
        assert!(parsed.get("other@example.com").is_some());

        let only_target = format!(r#"{{"{}":{{"installation_mode":"normal_installed"}}}}"#, FIREFOX_EXT_ID);
        assert!(remove_firefox_extension_settings(&only_target, FIREFOX_EXT_ID).is_none());
    }
}
