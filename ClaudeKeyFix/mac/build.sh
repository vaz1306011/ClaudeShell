#!/bin/bash
# 編譯 ClaudeKeyFix.app(macOS 13 以上,需要 Xcode 命令列工具:xcode-select --install)
# 編好的 app 在 build/ClaudeKeyFix.app,拖進「應用程式」資料夾後打開即可。
set -euo pipefail
cd "$(dirname "$0")"

xcrun -f swiftc >/dev/null 2>&1 || { echo "需要 Xcode 命令列工具:xcode-select --install"; exit 1; }

ID="local.claudekeyfix"
APP="build/ClaudeKeyFix.app"
rm -rf build
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources" "$APP/Contents/Library/LaunchAgents"

# 圖示:由 AppIcon.png(1024×1024)產生各尺寸的 icns
ICONSET="build/AppIcon.iconset"
mkdir -p "$ICONSET"
for s in 16 32 128 256 512; do
  sips -z $s $s AppIcon.png --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
  sips -z $((s * 2)) $((s * 2)) AppIcon.png --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"
rm -rf "$ICONSET"

# Apple 晶片和 Intel 都能跑。用 xcrun 指定 Xcode 的編譯器,避免 PATH 上其他版本的 swiftc(例如 swiftly)和 SDK 不相容
for arch in arm64 x86_64; do
  xcrun swiftc -O -target "$arch-apple-macos13" main.swift -o "build/ClaudeKeyFix-$arch"
done
xcrun lipo -create build/ClaudeKeyFix-arm64 build/ClaudeKeyFix-x86_64 -output "$APP/Contents/MacOS/ClaudeKeyFix"
rm build/ClaudeKeyFix-arm64 build/ClaudeKeyFix-x86_64

cat > "$APP/Contents/Info.plist" <<PL
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleIdentifier</key><string>$ID</string>
  <key>CFBundleName</key><string>ClaudeKeyFix</string>
  <key>CFBundleExecutable</key><string>ClaudeKeyFix</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>CFBundleDevelopmentRegion</key><string>zh_TW</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PL

# 「登入時自動啟動」用的 LaunchAgent(由 app 裡的開關透過 SMAppService 註冊)
cat > "$APP/Contents/Library/LaunchAgents/$ID.login.plist" <<PL
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$ID.login</string>
  <key>BundleProgram</key><string>Contents/MacOS/ClaudeKeyFix</string>
  <key>ProgramArguments</key><array><string>Contents/MacOS/ClaudeKeyFix</string><string>--autostart</string></array>
  <key>RunAtLoad</key><true/>
  <key>AssociatedBundleIdentifiers</key><array><string>$ID</string></array>
</dict>
</plist>
PL

# 臨時簽章,讓「輔助使用」權限認得這個 app(重新編譯後要再允許一次)
codesign -s - -f --deep "$APP" >/dev/null

# 清掉舊版 install.sh 裝的 LaunchAgent 和執行檔
OLD="$HOME/Library/LaunchAgents/$ID.plist"
if [ -f "$OLD" ]; then
  launchctl bootout "gui/$(id -u)/$ID" 2>/dev/null || true
  rm -f "$OLD"
  rm -rf "$HOME/Library/Application Support/ClaudeKeyFix"
  echo "已移除舊版的背景程式"
fi

echo "完成:$(pwd)/$APP"
echo "拖進「應用程式」資料夾後打開。第一次會要求「輔助使用」權限。"
