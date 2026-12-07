// ClaudeKeyFix(macOS 版)
//
// Claude 桌面 app 的「切換最近項目」在 Mac 上也是 Ctrl+Q,而且判斷時
// e.key 不是字母就改看 e.code === "KeyQ"。輸入法組字中按 Ctrl+Q,
// Claude 會跟輸入法一起反應,打開切換器搶走焦點。
//
// 這裡只在 Claude 是最前面的 app 時,幫 Ctrl+Q 補上 Option(鍵碼不動)。
// 自然輸入法把 Ctrl+Option+Q 當成 Ctrl+Q 換候選字;Claude 的切換器只認沒按 Option 的 Ctrl+Q,
// 所以不會打開。Mac 的輸入法只認實體鍵碼,不能像 Windows 版那樣拿掉按鍵資訊。
// 不修改 Claude、不注入,其他 app 不受影響。
//
// 視窗是系統設定風格的表單,兩個開關:「啟用」和「登入時自動啟動」。
// 關掉視窗或按 Cmd+Q 時工具開著就留在背景(不佔 Dock);再打開 app 會把視窗叫回來。
// 用 build.sh 編成 ClaudeKeyFix.app。

import AppKit
import ApplicationServices
import ServiceManagement
import SwiftUI

/// Claude 桌面 app 的 bundle ID 開頭(正式版是 com.anthropic.claudefordesktop)
let claudeBundlePrefix = "com.anthropic.claude"
let kVK_ANSI_Q: Int64 = 12
/// 登入時由 launchd 帶這個參數啟動,只在背景作用、不開視窗
let autoStartArg = "--autostart"
let loginAgentPlist = "local.claudekeyfix.login.plist"
let showWindowNote = Notification.Name("local.claudekeyfix.show")

// MARK: - 攔鍵

var frontIsClaude = false
var tap: CFMachPort?
var tapWanted = false
/// 上一次按下的 Q 有沒有補上 Option,放開時要跟著補
var qRewritten = false

func updateFront(_ app: NSRunningApplication?) {
    frontIsClaude = app?.bundleIdentifier?.hasPrefix(claudeBundlePrefix) ?? false
}

let tapCallback: CGEventTapCallBack = { _, type, event, _ in
    if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
        if tapWanted, let t = tap { CGEvent.tapEnable(tap: t, enable: true) }
        return Unmanaged.passUnretained(event)
    }
    guard frontIsClaude, type == .keyDown || type == .keyUp else {
        return Unmanaged.passUnretained(event)
    }
    guard event.getIntegerValueField(.keyboardEventKeycode) == kVK_ANSI_Q else {
        return Unmanaged.passUnretained(event)
    }
    let flags = event.flags
    let isCtrlQ = flags.contains(.maskControl)
        && !flags.contains(.maskCommand)
        && !flags.contains(.maskAlternate)
    let rewrite: Bool
    if type == .keyDown {
        rewrite = isCtrlQ
        qRewritten = isCtrlQ
    } else {
        // 先放開 Ctrl 再放開 Q 時,放開的 Q 也要補,才會跟按下時成對
        rewrite = isCtrlQ || qRewritten
        qRewritten = false
    }
    if rewrite {
        event.flags = flags.union(.maskAlternate)
    }
    return Unmanaged.passUnretained(event)
}

enum KeyFix {
    /// 沒有「輔助使用」權限時建立不了攔截,回傳 false
    static func start() -> Bool {
        tapWanted = true
        if let t = tap {
            CGEvent.tapEnable(tap: t, enable: true)
            return true
        }
        guard AXIsProcessTrusted() else { return false }
        let mask = (1 << CGEventType.keyDown.rawValue) | (1 << CGEventType.keyUp.rawValue)
        guard let t = CGEvent.tapCreate(
            tap: .cgSessionEventTap,
            place: .headInsertEventTap,
            options: .defaultTap,
            eventsOfInterest: CGEventMask(mask),
            callback: tapCallback,
            userInfo: nil
        ) else { return false }
        tap = t
        CFRunLoopAddSource(CFRunLoopGetMain(), CFMachPortCreateRunLoopSource(kCFAllocatorDefault, t, 0), .commonModes)
        CGEvent.tapEnable(tap: t, enable: true)
        return true
    }

    static func stop() {
        tapWanted = false
        if let t = tap { CGEvent.tapEnable(tap: t, enable: false) }
    }
}

// MARK: - 狀態

@MainActor
final class Model: ObservableObject {
    /// 使用者想不想開(開關顯示的值);實際有沒有在作用還要看權限
    @Published private(set) var wantEnabled = true
    @Published private(set) var trusted = AXIsProcessTrusted()
    @Published private(set) var loginStatus = SMAppService.Status.notRegistered

    private var poll: Timer?
    private var login: SMAppService { SMAppService.agent(plistName: loginAgentPlist) }

    var loginOn: Bool { loginStatus == .enabled || loginStatus == .requiresApproval }

    func start(prompt: Bool) {
        if prompt { requestAccess() }
        refreshLogin()
        apply()
    }

    /// 沒有權限時,先清掉舊簽章留下的失效項目(重新編譯後簽章會變,舊項目開著也沒用),
    /// 再請系統把自己加進「輔助使用」清單並跳出提示,使用者只要打開開關
    func requestAccess() {
        guard !AXIsProcessTrusted() else { return }
        if let id = Bundle.main.bundleIdentifier {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/tccutil")
            p.arguments = ["reset", "Accessibility", id]
            p.standardOutput = FileHandle.nullDevice
            p.standardError = FileHandle.nullDevice
            try? p.run()
            p.waitUntilExit()
        }
        let opts = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary
        _ = AXIsProcessTrustedWithOptions(opts)
    }

    func setEnabled(_ on: Bool) {
        wantEnabled = on
        apply()
    }

    private func apply() {
        trusted = AXIsProcessTrusted()
        var running = false
        if wantEnabled { running = KeyFix.start() } else { KeyFix.stop() }
        // 還沒拿到權限:每 2 秒檢查一次,允許後自動開始作用
        if wantEnabled && !running {
            if poll == nil {
                poll = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { _ in
                    Task { @MainActor in self.apply() }
                }
            }
        } else {
            poll?.invalidate()
            poll = nil
        }
    }

    func refreshLogin() {
        loginStatus = login.status
    }

    func setLogin(_ on: Bool) {
        do {
            if on { try login.register() } else { try login.unregister() }
        } catch {
            let alert = NSAlert()
            alert.messageText = "無法變更登入時自動啟動"
            alert.informativeText = error.localizedDescription
            alert.runModal()
        }
        refreshLogin()
    }
}

// MARK: - 視窗

struct SettingsView: View {
    @ObservedObject var model: Model

    var body: some View {
        Form {
            Section {
                Toggle(isOn: Binding(get: { model.wantEnabled }, set: { model.setEnabled($0) })) {
                    Text("啟用")
                    Text("Claude 在最前面時，Ctrl+Q 交給輸入法換候選字")
                }
                Toggle(isOn: Binding(get: { model.loginOn }, set: { model.setLogin($0) })) {
                    Text("登入時自動啟動")
                    Text(model.loginStatus == .requiresApproval
                         ? "需要在「系統設定 → 一般 → 登入項目」允許"
                         : "登入後在背景執行")
                }
            }
            if model.wantEnabled && !model.trusted {
                Section {
                    HStack {
                        Label("需要「輔助使用」權限才能作用", systemImage: "exclamationmark.triangle.fill")
                            .foregroundStyle(.orange)
                        Spacer()
                        Button("打開設定") {
                            model.requestAccess()
                            NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
                        }
                    }
                }
            }
        }
        .formStyle(.grouped)
        .toggleStyle(.switch)
        .scrollDisabled(true)
        .frame(width: 440, height: model.wantEnabled && !model.trusted ? 196 : 132)
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    let model = Model()
    var window: NSWindow?
    let autoStarted = CommandLine.arguments.contains(autoStartArg)

    func applicationDidFinishLaunching(_ notification: Notification) {
        // 只留一份:已經在執行就請那一份把視窗叫出來
        let me = ProcessInfo.processInfo.processIdentifier
        let others = NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "")
            .filter { $0.processIdentifier != me }
        if !others.isEmpty {
            if !autoStarted {
                DistributedNotificationCenter.default().postNotificationName(showWindowNote, object: nil, userInfo: nil, deliverImmediately: true)
            }
            NSApp.terminate(nil)
            return
        }
        DistributedNotificationCenter.default().addObserver(forName: showWindowNote, object: nil, queue: .main) { _ in
            Task { @MainActor in self.showWindow() }
        }

        updateFront(NSWorkspace.shared.frontmostApplication)
        NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main
        ) { note in
            updateFront(note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication)
        }

        buildMenu()
        model.start(prompt: !autoStarted)
        if !autoStarted { showWindow() }
    }

    /// 在 Finder 或 Dock 再打開一次
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showWindow()
        return true
    }

    func showWindow() {
        if window == nil {
            let host = NSHostingController(rootView: SettingsView(model: model))
            host.sizingOptions = [.preferredContentSize]
            let w = NSWindow(contentViewController: host)
            w.title = "ClaudeKeyFix"
            w.styleMask = [.titled, .closable, .miniaturizable]
            w.isReleasedWhenClosed = false
            w.delegate = self
            w.center()
            window = w
        }
        model.refreshLogin()
        NSApp.setActivationPolicy(.regular)
        window?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    func windowWillClose(_ notification: Notification) {
        // 工具開著:留在背景繼續作用,不佔 Dock;關著:整個結束
        if model.wantEnabled {
            NSApp.setActivationPolicy(.accessory)
        } else {
            NSApp.terminate(nil)
        }
    }

    /// Cmd+Q 跟關掉視窗一樣,工具開著就留在背景。
    /// Dock 的「結束」和登出、關機走 terminate,照常結束
    @objc func quitFromMenu(_ sender: Any?) {
        window?.close()
    }

    private func buildMenu() {
        let main = NSMenu()
        let appItem = NSMenuItem()
        let appMenu = NSMenu()
        let quit = appMenu.addItem(withTitle: "結束 ClaudeKeyFix", action: #selector(quitFromMenu(_:)), keyEquivalent: "q")
        quit.target = self
        appItem.submenu = appMenu
        main.addItem(appItem)
        let winItem = NSMenuItem()
        let winMenu = NSMenu(title: "視窗")
        winMenu.addItem(withTitle: "關閉", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        winMenu.addItem(withTitle: "縮到最小", action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m")
        winItem.submenu = winMenu
        main.addItem(winItem)
        NSApp.mainMenu = main
    }
}

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.setActivationPolicy(.accessory)
    app.run()
}
