use anyhow::{bail, Result};
use std::path::PathBuf;

use crate::platform::{Platform, PROCESSES, TASK_NAME, save_install_location, remove_install_location};
use crate::sfx;
use crate::ui::cli;

pub fn run_install(
    install_dir: Option<PathBuf>,
    _silent: bool,
    _desktop_shortcut: bool,
    _defender_exclusion: bool,
) -> Result<()> {
    if !sfx::has_payload() {
        bail!("安装程序无效");
    }

    let dest = if let Some(dir) = install_dir {
        dir
    } else {
        let default = <() as Platform>::default_install_dir();
        cli::prompt_install_dir(&default)?
    };

    cli::show_step(1, 4, "检查运行中的旧版本进程与自启动项...");
    crate::legacy::stop_legacy();
    let legacy_dir = crate::legacy::find_legacy_install_dir();
    for proc_name in PROCESSES {
        if <() as Platform>::is_process_running(proc_name) {
            <() as Platform>::stop_process(proc_name)?;
        }
    }

    std::thread::sleep(std::time::Duration::from_secs(2));

    for proc_name in PROCESSES {
        let mut retries = 0;
        while <() as Platform>::is_process_running(proc_name) && retries < 5 {
            <() as Platform>::stop_process(proc_name)?;
            std::thread::sleep(std::time::Duration::from_secs(1));
            retries += 1;
        }
    }

    cli::show_step(2, 4, "解压文件...");
    cli::show_extracting();
    sfx::extract_to(&dest)?;

    if let Err(e) = cleanup_legacy_dlls(&dest) {
        println!("[警告] 清理旧版动态库失败: {e}");
    }

    if let Some(old) = legacy_dir.as_deref() {
        cli::show_step(2, 4, "正在迁移旧版本数据...");
        match crate::legacy::migrate_data(old, &dest) {
            Ok(true) => println!("已从旧目录合并数据: {}", old.display()),
            Ok(false) => {}
            Err(e) => println!("[警告] 旧数据迁移失败: {e}"),
        }
    }

    cli::show_step(3, 4, "创建快捷方式...");
    let client_exe = dest.join("ShiJian.exe");
    let start_menu_dir = <() as Platform>::start_menu_dir();
    let start_menu_sc = start_menu_dir.join("ShiJian.lnk");

    if client_exe.exists() {
        <() as Platform>::create_shortcut(&client_exe, &start_menu_sc, "时见")?;
    }

    cli::show_step(4, 4, "注册开机启动...");
    let shell_exe = dest.join("shijian-shell.exe");
    if shell_exe.exists() {
        <() as Platform>::register_startup(&shell_exe, TASK_NAME)?;
    }

    match crate::browser_ext::install_firefox_policy(&dest) {
        Ok(true) => println!("已自动注册 Firefox 浏览器扩展（重启 Firefox 后生效）"),
        Ok(false) => {}
        Err(e) => println!("[警告] 注册 Firefox 浏览器扩展失败: {e}"),
    }

    // 启动 shijian-shell
    if shell_exe.exists() {
        let _ = <() as Platform>::start_process(&shell_exe);
    }

    save_install_location(&dest)?;

    cli::show_complete("安装完成!");
    println!("安装目录: {}", dest.display());
    let chrome_ext = crate::browser_ext::chrome_ext_dir(&dest);
    if chrome_ext.is_dir() {
        println!("\nChrome / Edge 浏览器扩展目录: {}", chrome_ext.display());
        println!("  1. 打开 chrome://extensions（或 edge://extensions）并开启「开发者模式」");
        println!("  2. 点击「加载未打包的扩展程序」并选择上述目录（后续升级会自动同步）");
    }
    cli::wait_exit();

    Ok(())
}

pub fn run_uninstall(install_dir: Option<PathBuf>, _silent: bool) -> Result<()> {
    let install_dir = if let Some(dir) = install_dir {
        dir
    } else {
        crate::platform::detect_install_dir()
    };

    if !install_dir.exists() {
        bail!("ShiJian 安装目录不存在");
    }

    cli::show_step(1, 4, "停止运行中的进程...");
    for proc_name in PROCESSES {
        <() as Platform>::stop_process(proc_name)?;
    }
    std::thread::sleep(std::time::Duration::from_secs(1));

    cli::show_step(2, 4, "删除快捷方式...");
    let start_menu_sc = <() as Platform>::start_menu_dir().join("ShiJian.lnk");
    let desktop_sc = <() as Platform>::desktop_dir().join("ShiJian.lnk");
    let _ = <() as Platform>::remove_shortcut(&start_menu_sc);
    let _ = <() as Platform>::remove_shortcut(&desktop_sc);

    cli::show_step(3, 4, "注销开机启动...");
    let _ = <() as Platform>::unregister_startup(TASK_NAME);

    // 清理旧版注册表项
    #[cfg(target_os = "windows")]
    {
        let reg_path = r"Software\Microsoft\Windows\CurrentVersion\Run";
        let old_keys = ["ShiJian", "ShiJianServer", "ShiJianMonitor", "ShiJianShell"];
        for key in old_keys {
            let _ = std::process::Command::new("reg")
                .args(["delete", &format!("HKCU\\{}", reg_path), "/v", key, "/f"])
                .output();
        }

        let legacy_tasks = ["ShiJianMonitor", "ShiJianServer"];
        for task in legacy_tasks {
            let _ = std::process::Command::new("schtasks")
                .args(["/DELETE", "/F", "/TN", task])
                .output();
        }
    }

    cli::show_step(4, 4, "删除程序文件...");
    let exe_files = [
        "ShiJian.exe",
        "shijian-shell.exe",
        "shijian-server.exe",
        "shijian-monitor-windows.exe",
        "libSkiaSharp.dll",
        "libHarfBuzzSharp.dll",
        "av_libglesv2.dll",
    ];

    for exe in exe_files {
        let path = install_dir.join(exe);
        if path.exists() {
            let _ = std::fs::remove_file(&path);
        }
    }

    let resources_dir = install_dir.join("resources");
    if resources_dir.exists() {
        let _ = std::fs::remove_dir_all(&resources_dir);
    }

    let browser_ext_dir = install_dir.join("browser-extension");
    if browser_ext_dir.exists() {
        let _ = std::fs::remove_dir_all(&browser_ext_dir);
    }
    let _ = crate::browser_ext::uninstall_firefox_policy();

    remove_install_location()?;

    cli::show_complete("卸载完成!");
    println!("注意: 用户数据已保留");
    cli::wait_exit();

    Ok(())
}

/// 删除旧版遗留的动态库文件
pub fn cleanup_legacy_dlls(dest: &std::path::Path) -> Result<()> {
    #[cfg(target_os = "windows")]
    {
        let legacy_dlls = ["libSkiaSharp.dll", "libHarfBuzzSharp.dll", "av_libglesv2.dll"];
        for dll in legacy_dlls {
            let path = dest.join(dll);
            if path.exists() {
                std::fs::remove_file(&path).map_err(|e| {
                    anyhow::anyhow!("删除 {} 失败: {}", path.display(), e)
                })?;
            }
        }
    }
    Ok(())
}
