#!/bin/bash
# 編譯 ClaudeKeyFix(macOS 版),設成登入後自動執行
set -euo pipefail
cd "$(dirname "$0")"

DEST="$HOME/Library/Application Support/ClaudeKeyFix"
PLIST="$HOME/Library/LaunchAgents/local.claudekeyfix.plist"
LABEL="local.claudekeyfix"

command -v swiftc >/dev/null || { echo "需要 Xcode 命令列工具:xcode-select --install"; exit 1; }

mkdir -p "$DEST" "$HOME/Library/LaunchAgents"
swiftc -O main.swift -o "$DEST/ClaudeKeyFix"
# 臨時簽章,讓「輔助使用」權限認得同一個程式
codesign -s - -f "$DEST/ClaudeKeyFix" >/dev/null

cat > "$PLIST" <<PL
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$LABEL</string>
  <key>ProgramArguments</key><array><string>$DEST/ClaudeKeyFix</string></array>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
  <key>StandardErrorPath</key><string>$DEST/ClaudeKeyFix.log</string>
</dict>
</plist>
PL

launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
launchctl bootstrap "gui/$(id -u)" "$PLIST"

echo "已安裝並啟動:$DEST/ClaudeKeyFix"
echo "第一次會跳出「輔助使用」權限提示,請到 系統設定 → 隱私權與安全性 → 輔助使用 允許 ClaudeKeyFix。"
echo "允許後就會開始作用,不用重新執行這個腳本。"
