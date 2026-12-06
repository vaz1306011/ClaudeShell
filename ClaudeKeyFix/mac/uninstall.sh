#!/bin/bash
# 停止 ClaudeKeyFix(macOS 版)並移除自動執行
LABEL="local.claudekeyfix"
launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
rm -f "$HOME/Library/LaunchAgents/$LABEL.plist"
rm -rf "$HOME/Library/Application Support/ClaudeKeyFix"
echo "已停止並移除。「輔助使用」清單裡的 ClaudeKeyFix 可以自行刪掉。"
