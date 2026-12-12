import AppKit
import Foundation

/// 系统应用 bundle identifiers，这些应用不追踪
private let excludedBundleIdentifiers: Set<String> = [
    "com.apple.screensaver",           // 屏幕保护程序
    "com.apple.ScreenSaver.Engine",    // 屏幕保护引擎
    "com.apple.loginwindow",           // 登录窗口
    "com.apple.SecurityAgent",         // 安全代理（锁屏时的认证对话框）
    "com.apple.lockscreen",            // 锁屏界面
]

actor AppObserver {
    private let eventBus: EventBus
    private let iconExtractor: IconExtractor
    private let sleepWatch: Bool
    private var frontmostApp: NSRunningApplication?
    private var observation: Any?
    private var titlePollTask: Task<Void, Never>?
    private var titleThrottle = WindowTitleThrottle()
    private var lastEmittedApp: AppInfo?
    private var lastEmittedPID: pid_t?

    init(eventBus: EventBus, iconExtractor: IconExtractor, sleepWatch: Bool) {
        self.eventBus = eventBus
        self.iconExtractor = iconExtractor
        self.sleepWatch = sleepWatch
    }

    /// 系统界面（锁屏/屏保/登录窗）接管前台时，是否立即结束统计会话
    static func shouldSuspendForFrontmost(bundleIdentifier: String?, sleepWatch: Bool) -> Bool {
        guard sleepWatch, let bundleIdentifier else { return false }
        return excludedBundleIdentifiers.contains(bundleIdentifier)
    }

    func start() {
        observation = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didActivateApplicationNotification,
            object: nil,
            queue: .main
        ) { [weak self] notification in
            guard let app = notification.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication else { return }
            Task {
                await self?.handle(application: app)
            }
        }

        if let app = NSWorkspace.shared.frontmostApplication {
            Task {
                await handle(application: app)
            }
        }

        titlePollTask?.cancel()
        titlePollTask = Task { [weak self] in
            while !Task.isCancelled, let self = self {
                try? await Task.sleep(nanoseconds: 2_000_000_000)
                await self.pollFrontmostWindowTitle()
            }
        }
    }

    func stop() {
        titlePollTask?.cancel()
        titlePollTask = nil
        if let observation {
            NSWorkspace.shared.notificationCenter.removeObserver(observation)
            self.observation = nil
        }
    }

    private func handle(application: NSRunningApplication) async {
        let previous = frontmostApp?.localizedName ?? "nil"
        frontmostApp = application

        // 锁屏/屏保等系统界面接管前台：按 sleepWatch 决定是否结束会话
        if Self.shouldSuspendForFrontmost(
            bundleIdentifier: application.bundleIdentifier,
            sleepWatch: sleepWatch
        ) {
            titleThrottle.reset()
            Logger.debug("App ignored (system): \(application.localizedName ?? "Unknown") [\(application.bundleIdentifier ?? "no-bundle-id")]")
            let idle = MonitorEvent(
                kind: .idleDetected,
                timestamp: Date(),
                app: nil,
                duration: nil,
                window: nil,
                sessionId: nil
            )
            await eventBus.publish(idle)
            return
        }
        guard !isExcluded(application) else {
            Logger.debug("App ignored (system, sleepWatch off): \(application.localizedName ?? "Unknown") [\(application.bundleIdentifier ?? "no-bundle-id")]")
            return
        }

        let path = application.bundleURL?.path ?? ""
        let iconPath = await iconExtractor.iconPath(for: path)

        let displayName = getDisplayName(from: application.bundleURL)

        let appInfo = AppInfo(
            name: application.localizedName ?? "Unknown",
            bundleIdentifier: application.bundleIdentifier,
            executablePath: path,
            iconPath: iconPath,
            displayName: displayName
        )

        let initialTitle = WindowTitleReader.focusedWindowTitle(for: application.processIdentifier) ?? ""
        let windowInfo = WindowInfo(
            title: initialTitle,
            windowClass: ""
        )

        Logger.info("App switched: \(previous) → \(appInfo.name) [\(appInfo.bundleIdentifier ?? "no-bundle-id")]")

        lastEmittedApp = appInfo
        lastEmittedPID = application.processIdentifier
        if !initialTitle.isEmpty {
            _ = titleThrottle.shouldEmit(process: appInfo.name, title: initialTitle, now: Date())
        }

        let event = MonitorEvent(
            kind: .foregroundChanged,
            timestamp: Date(),
            app: appInfo,
            duration: nil,
            window: windowInfo,
            sessionId: UUID().uuidString
        )

        await eventBus.publish(event)
    }

    func currentTrackedApp() async -> AppInfo? {
        guard let app = NSWorkspace.shared.frontmostApplication, !isExcluded(app) else { return nil }
        if let last = lastEmittedApp, let pid = lastEmittedPID, pid == app.processIdentifier {
            return last
        }
        let path = app.bundleURL?.path ?? ""
        let display = getDisplayName(from: app.bundleURL)
        return AppInfo(
            name: app.localizedName ?? "Unknown",
            bundleIdentifier: app.bundleIdentifier,
            executablePath: path,
            iconPath: nil,
            displayName: display
        )
    }

    private func pollFrontmostWindowTitle() async {
        guard WindowTitleReader.isAccessibilityTrusted(),
              let appInfo = lastEmittedApp,
              let pid = lastEmittedPID,
              let front = NSWorkspace.shared.frontmostApplication,
              front.processIdentifier == pid,
              !isExcluded(front)
        else {
            return
        }

        guard let title = WindowTitleReader.focusedWindowTitle(for: pid) else {
            return
        }

        let now = Date()
        guard titleThrottle.shouldEmit(process: appInfo.name, title: title, now: now) else {
            return
        }

        let event = MonitorEvent(
            kind: .windowTitleChanged,
            timestamp: now,
            app: appInfo,
            duration: nil,
            window: WindowInfo(title: title, windowClass: ""),
            sessionId: nil
        )
        await eventBus.publish(event)
    }

    private func isExcluded(_ application: NSRunningApplication) -> Bool {
        guard let bundleId = application.bundleIdentifier else { return false }
        return excludedBundleIdentifiers.contains(bundleId)
    }

    private func getDisplayName(from bundleURL: URL?) -> String? {
        guard let bundleURL else { return nil }
        let infoPlistURL = bundleURL.appendingPathComponent("Contents/Info.plist")
        guard let info = NSDictionary(contentsOf: infoPlistURL) else { return nil }

        if let displayName = info["CFBundleDisplayName"] as? String, !displayName.isEmpty {
            return displayName
        }
        if let bundleName = info["CFBundleName"] as? String, !bundleName.isEmpty {
            return bundleName
        }
        return nil
    }
}
