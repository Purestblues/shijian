#Requires -Version 5.1

[CmdletBinding()]
param(
    [switch]$DesktopShortcut
)

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    try {
        $argList = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"")
        if ($PSBoundParameters.ContainsKey("DesktopShortcut")) {
            $argList += "-DesktopShortcut"
        }
        Start-Process -FilePath "powershell.exe" -Verb RunAs -ArgumentList $argList
        exit 0
    } catch {
        Write-Host "需要管理员权限才能安装 ShiJian，但提升请求被取消。" -ForegroundColor Red
        Read-Host "Press Enter to exit"
        exit 1
    }
}

$ErrorActionPreference = "Stop"

$InstallDir = $PSScriptRoot
if (-not $InstallDir) {
    $InstallDir = (Get-Location).Path
}

$Components = @(
    [pscustomobject]@{
        Name       = "Shell"
        ExeName    = "shijian-shell.exe"
        TaskName   = "ShiJianShell"
        InstallVia = "builtin"
    }
)

$requiredExes = @("shijian-shell.exe", "shijian-monitor-windows.exe", "shijian-server.exe", "ShiJian.exe")
$missing = @()
foreach ($exe in $requiredExes) {
    $p = Join-Path $InstallDir $exe
    if (-not (Test-Path $p)) {
        $missing += $exe
    }
}
if ($missing.Count -gt 0) {
    Write-Host "Error: the following required files are missing:" -ForegroundColor Red
    $missing | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
    Write-Host "`nPlease make sure you have extracted the full release package." -ForegroundColor Yellow
    Read-Host "Press Enter to exit"
    exit 1
}

$clientExe       = Join-Path $InstallDir "ShiJian.exe"
$StartMenuDir    = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$startMenuSc     = Join-Path $StartMenuDir "ShiJian.lnk"

$WshShell = New-Object -ComObject WScript.Shell
$sc = $WshShell.CreateShortcut($startMenuSc)
$sc.TargetPath       = $clientExe
$sc.WorkingDirectory = $InstallDir
$sc.Save()
[System.Runtime.Interopservices.Marshal]::ReleaseComObject($WshShell) | Out-Null
Write-Host "[+] Created Start Menu shortcut: $startMenuSc"

if ($DesktopShortcut) {
    $desktopSc = Join-Path $env:USERPROFILE "Desktop\ShiJian.lnk"
    $WshShell = New-Object -ComObject WScript.Shell
    $sc = $WshShell.CreateShortcut($desktopSc)
    $sc.TargetPath       = $clientExe
    $sc.WorkingDirectory = $InstallDir
    $sc.Save()
    [System.Runtime.Interopservices.Marshal]::ReleaseComObject($WshShell) | Out-Null
    Write-Host "[+] Created Desktop shortcut: $desktopSc"
}

# 插件系统（docs/plugin-plan/07-packaging.md §2.2）：目录兜底 + Toast AUMID 注册
New-Item -ItemType Directory -Force -Path (Join-Path $InstallDir "plugins") | Out-Null
if (Test-Path (Join-Path $InstallDir "webui")) {
    Write-Host "[+] Plugin webui present: webui/ (server hosts http://127.0.0.1:37091/ui/)"
}
try {
    # shijian-notify 的 Windows Toast 走此 AppUserModelId（与 shijian-notify/src/lib.rs 约定一致）
    $aumid = "ShiJian.Plugin"
    $aumidKey = "HKCU:\SOFTWARE\Classes\AppUserModelId\$aumid"
    New-Item -Path $aumidKey -Force | Out-Null
    New-ItemProperty -Path $aumidKey -Name "DisplayName" -Value "ShiJian Plugins" -PropertyType String -Force | Out-Null
    Write-Host "[+] Registered Toast AUMID: $aumid"
} catch {
    Write-Host "[*] Failed to register Toast AUMID: $_" -ForegroundColor Yellow
}


try {
    $defenderPref = Get-MpPreference -ErrorAction SilentlyContinue
    if ($defenderPref) {
        $existingExclusions = $defenderPref.ExclusionPath
        if ($existingExclusions -notcontains $InstallDir) {
            Add-MpPreference -ExclusionPath $InstallDir
            Write-Host "[+] Added Windows Defender exclusion: $InstallDir"
        } else {
            Write-Host "[*] Windows Defender exclusion already exists: $InstallDir"
        }
    } else {
        Write-Host "[*] Windows Defender not available, skipping exclusion" -ForegroundColor Yellow
    }
} catch {
    Write-Host "[*] Failed to add Windows Defender exclusion (requires admin privileges): $_" -ForegroundColor Yellow
}

foreach ($c in $Components) {
    $exePath = Join-Path $InstallDir $c.ExeName

    if ($c.InstallVia -eq "builtin" -and (Test-Path $exePath)) {
        Write-Host "[+] Registering $($c.TaskName) (via builtin install)..."
        $proc = Start-Process -FilePath $exePath -ArgumentList "install" `
            -WorkingDirectory $InstallDir -Wait -PassThru -NoNewWindow
        if ($proc.ExitCode -eq 0) {
            Write-Host "[+] $($c.TaskName) registered successfully"
        } else {
            Write-Host "Warning: $($c.TaskName) install returned exit code $($proc.ExitCode)" -ForegroundColor Yellow
        }
    }
}

$shellExe = Join-Path $InstallDir "shijian-shell.exe"
Write-Host "[+] Starting shijian-shell..."
Start-Process -FilePath $shellExe -WorkingDirectory $InstallDir

Start-Sleep -Seconds 2

$running = Get-Process -Name "shijian-shell" -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "[+] Verified shijian-shell is running"
} else {
    Write-Host "Warning: shijian-shell does not appear to be running" -ForegroundColor Yellow
}

$chromeExtDir = Join-Path $InstallDir "browser-extension\chrome"
$firefoxXpi   = Join-Path $InstallDir "browser-extension\firefox\shijian-web-sentry.xpi"
if (Test-Path $firefoxXpi) {
    try {
        $extId = "shijian-web-sentry@shijian.app"
        $installUrl = ([System.Uri]$firefoxXpi).AbsoluteUri
        $policyKey = "HKLM:\SOFTWARE\Policies\Mozilla\Firefox"
        if (-not (Test-Path $policyKey)) {
            New-Item -Path $policyKey -Force | Out-Null
        }
        $existingRaw = (Get-ItemProperty -Path $policyKey -Name "ExtensionSettings" -ErrorAction SilentlyContinue).ExtensionSettings
        $settings = @{}
        if ($existingRaw) {
            try {
                $parsed = $existingRaw | ConvertFrom-Json
                foreach ($prop in $parsed.PSObject.Properties) {
                    $settings[$prop.Name] = $prop.Value
                }
            } catch {}
        }
        $settings[$extId] = @{
            installation_mode = "normal_installed"
            install_url       = $installUrl
        }
        $json = $settings | ConvertTo-Json -Compress -Depth 8
        Set-ItemProperty -Path $policyKey -Name "ExtensionSettings" -Value $json -Type String
        Write-Host "[+] Registered Firefox extension policy ($extId). Restart Firefox to activate."
    } catch {
        Write-Host "[*] Failed to register Firefox extension policy: $_" -ForegroundColor Yellow
    }
}

Write-Host "`n========================================" -ForegroundColor Green
Write-Host "  ShiJian installation complete!"            -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green
Write-Host ""
Write-Host "Install directory: $InstallDir"
if (Test-Path $chromeExtDir) {
    Write-Host ""
    Write-Host "Chrome / Edge Browser Extension:" -ForegroundColor Cyan
    Write-Host "  Directory: $chromeExtDir"
    Write-Host "  1. Open chrome://extensions (or edge://extensions) and enable Developer mode"
    Write-Host "  2. Click 'Load unpacked' and select the directory above (auto-updated on upgrades)"
}
Write-Host ""
Write-Host "Auto-launch configuration:"
Write-Host "  - ShiJianShell  -> Task Scheduler (via shijian-shell install)"
Write-Host ""
if (-not $DesktopShortcut) {
    Write-Host "Tip: to also create a Desktop shortcut, run:" -ForegroundColor Cyan
    Write-Host "  .\install.ps1 -DesktopShortcut"               -ForegroundColor Cyan
}
Write-Host ""
Read-Host "Press Enter to exit"
