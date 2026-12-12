import ApplicationServices
import Foundation

enum WindowTitleReader {
    /// 静默检测 Accessibility 权限，不主动弹窗打扰用户；未授权时返回 false 并安全降级为应用级记录。
    static func isAccessibilityTrusted() -> Bool {
        AXIsProcessTrusted()
    }

    static func focusedWindowTitle(for pid: pid_t) -> String? {
        guard pid > 0, isAccessibilityTrusted() else {
            return nil
        }

        let appElement = AXUIElementCreateApplication(pid)

        if let window = copyWindowElement(appElement, attribute: kAXFocusedWindowAttribute as CFString),
           let title = copyStringAttribute(window, attribute: kAXTitleAttribute as CFString) {
            return title
        }

        if let mainWindow = copyWindowElement(appElement, attribute: kAXMainWindowAttribute as CFString),
           let title = copyStringAttribute(mainWindow, attribute: kAXTitleAttribute as CFString) {
            return title
        }

        return nil
    }

    private static func copyWindowElement(_ element: AXUIElement, attribute: CFString) -> AXUIElement? {
        var value: CFTypeRef?
        let result = AXUIElementCopyAttributeValue(element, attribute, &value)
        guard result == .success, let cfValue = value, CFGetTypeID(cfValue) == AXUIElementGetTypeID() else {
            return nil
        }
        return (cfValue as! AXUIElement)
    }

    private static func copyStringAttribute(_ element: AXUIElement, attribute: CFString) -> String? {
        var value: CFTypeRef?
        let result = AXUIElementCopyAttributeValue(element, attribute, &value)
        guard result == .success, let raw = value as? String else {
            return nil
        }
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? nil : trimmed
    }
}

struct WindowTitleThrottle: Sendable {
    private var lastProcess: String = ""
    private var lastTitle: String = ""
    private var lastEmitAt: Date?

    mutating func shouldEmit(
        process: String,
        title: String,
        now: Date = Date(),
        minInterval: TimeInterval = 2.0
    ) -> Bool {
        let trimmedProcess = process.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedTitle = title.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmedProcess.isEmpty, !trimmedTitle.isEmpty else {
            return false
        }

        let sameProcess = trimmedProcess == lastProcess
        let sameTitle = trimmedTitle == lastTitle
        if sameProcess && sameTitle {
            return false
        }

        if sameProcess, let lastEmit = lastEmitAt, now.timeIntervalSince(lastEmit) < minInterval {
            return false
        }

        lastProcess = trimmedProcess
        lastTitle = trimmedTitle
        lastEmitAt = now
        return true
    }

    mutating func reset() {
        lastProcess = ""
        lastTitle = ""
        lastEmitAt = nil
    }
}
