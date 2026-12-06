// ClaudeKeyFix(macOS 版)
//
// Claude 桌面 app 的「切換最近項目」在 Mac 上也是 Ctrl+Q,而且判斷時
// e.key 不是字母就改看 e.code === "KeyQ"。輸入法組字中按 Ctrl+Q,
// Claude 會跟輸入法一起反應,打開切換器搶走焦點。
//
// 這裡只在 Claude 是最前面的 app 時,把 Ctrl+Q 的實體鍵碼換成一個沒有對應按鍵的值。
// 按鍵事件裡的字元(q)不變,輸入法照樣收到;Chromium 算不出 e.code,切換器條件不成立。
// 不修改 Claude、不注入,其他 app 不受影響。
//
// 編譯:swiftc -O main.swift -o ClaudeKeyFix
// 需要在「系統設定 → 隱私權與安全性 → 輔助使用」允許這個程式。

import AppKit
import ApplicationServices

/// Claude 桌面 app 的 bundle ID 開頭(正式版是 com.anthropic.claudefordesktop)
let claudeBundlePrefix = "com.anthropic.claude"
let kVK_ANSI_Q: Int64 = 12

/// 換上去的鍵碼。預設 0xFF(沒有任何按鍵對應)。
/// 如果輸入法因此認不出 Ctrl+Q,可用 --keycode 改成別的值測試。
var replacementKeyCode: Int64 = 0xFF
/// 測試用:--bundle-id 改成攔指定 app
var targetBundleID: String?

var args = CommandLine.arguments.dropFirst().makeIterator()
while let a = args.next() {
    switch a {
    case "--keycode":
        if let v = args.next() {
            let n = v.hasPrefix("0x") ? Int64(v.dropFirst(2), radix: 16) : Int64(v)
            if let n { replacementKeyCode = n }
        }
    case "--bundle-id":
        if let v = args.next() { targetBundleID = v }
    default:
        break
    }
}

var frontIsClaude = false

func updateFront(_ app: NSRunningApplication?) {
    guard let id = app?.bundleIdentifier else { frontIsClaude = false; return }
    frontIsClaude = targetBundleID.map { id == $0 } ?? id.hasPrefix(claudeBundlePrefix)
}

updateFront(NSWorkspace.shared.frontmostApplication)
NSWorkspace.shared.notificationCenter.addObserver(
    forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main
) { note in
    updateFront(note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication)
}

var tap: CFMachPort?

let callback: CGEventTapCallBack = { _, type, event, _ in
    if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
        if let t = tap { CGEvent.tapEnable(tap: t, enable: true) }
        return Unmanaged.passUnretained(event)
    }
    guard frontIsClaude, type == .keyDown || type == .keyUp else {
        return Unmanaged.passUnretained(event)
    }
    let flags = event.flags
    if event.getIntegerValueField(.keyboardEventKeycode) == kVK_ANSI_Q,
       flags.contains(.maskControl),
       !flags.contains(.maskCommand),
       !flags.contains(.maskAlternate) {
        event.setIntegerValueField(.keyboardEventKeycode, value: replacementKeyCode)
    }
    return Unmanaged.passUnretained(event)
}

/// 修改按鍵事件需要「輔助使用」權限;還沒允許就跳出系統提示並等待
func waitForAccessibility() {
    let opts = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary
    if AXIsProcessTrustedWithOptions(opts) { return }
    FileHandle.standardError.write("等待「輔助使用」權限:系統設定 → 隱私權與安全性 → 輔助使用\n".data(using: .utf8)!)
    while !AXIsProcessTrusted() { Thread.sleep(forTimeInterval: 2) }
}

waitForAccessibility()

let mask = (1 << CGEventType.keyDown.rawValue) | (1 << CGEventType.keyUp.rawValue)
guard let t = CGEvent.tapCreate(
    tap: .cgSessionEventTap,
    place: .headInsertEventTap,
    options: .defaultTap,
    eventsOfInterest: CGEventMask(mask),
    callback: callback,
    userInfo: nil
) else {
    FileHandle.standardError.write("無法建立鍵盤事件攔截,請確認已允許「輔助使用」權限\n".data(using: .utf8)!)
    exit(1)
}
tap = t
let source = CFMachPortCreateRunLoopSource(kCFAllocatorDefault, t, 0)
CFRunLoopAddSource(CFRunLoopGetCurrent(), source, .commonModes)
CGEvent.tapEnable(tap: t, enable: true)

// 背景 app,不顯示在 Dock
NSApplication.shared.setActivationPolicy(.prohibited)
NSApplication.shared.run()
