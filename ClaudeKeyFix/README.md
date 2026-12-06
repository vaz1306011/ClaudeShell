# ClaudeKeyFix

讓 Claude 桌面 app 不再搶走輸入法(例如自然輸入法)的 Ctrl+Q 換候選字。Windows 和 macOS 都有。

## 原因

Claude 的「切換最近項目」快捷鍵在 Windows 和 Mac 上都寫死為 Ctrl+Q(只有 Linux 是 Alt+Q),設定裡不能改。它判斷按鍵時,`e.key` 不是字母就改看 `e.code === "KeyQ"`。輸入法組字中按 Ctrl+Q,`e.key` 是 `Process`,`e.code` 卻仍是由實體按鍵算出的 `KeyQ`。結果輸入法換候選字的同時,Claude 也打開切換器、搶走焦點,組字就斷了。

## 做法

背景常駐的小程式,**只在 Claude 桌面 app 是前景視窗時**,讓 Ctrl+Q 不帶實體按鍵資訊:

- 輸入法看的是按鍵本身(Q),照樣收到 Ctrl+Q,換候選字正常
- Chromium 算不出 `e.code`,Claude 切換器的條件不成立

不修改 Claude、不注入,其他程式完全不受影響。不顯示任何視窗或圖示。

## Windows

`publish\ClaudeKeyFix.exe` 是單一原生執行檔(Native AOT,約 800 KB),**不需要安裝 .NET**,可以直接複製到別台電腦用。

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1     # 編譯、開機自動執行、立即啟動
powershell -ExecutionPolicy Bypass -File uninstall.ps1   # 停止並移除
```

`install.ps1` 要在有 .NET 11 SDK 和 Visual Studio C++ 工具的電腦上跑。別台電腦只要把 `ClaudeKeyFix.exe` 放進「啟動」資料夾(Win+R 輸入 `shell:startup`)就好。

要停止:執行 `uninstall.ps1`,或在工作管理員結束 `ClaudeKeyFix`。

已知限制:沒在組字時按 Ctrl+Q,`e.key` 是字母 `q`,Claude 的切換器還是會打開。外部程式看不到輸入法是否正在組字,所以這部分無法區分。

## macOS

在 `mac/` 資料夾,需要 Xcode 命令列工具(`xcode-select --install`)。

```bash
./mac/install.sh     # 編譯、登入後自動執行、立即啟動
./mac/uninstall.sh   # 停止並移除
```

第一次執行會跳出「輔助使用」權限提示,到 **系統設定 → 隱私權與安全性 → 輔助使用** 允許 `ClaudeKeyFix` 後才會開始作用。

Mac 版的做法是把 Ctrl+Q 的實體鍵碼換成沒有對應按鍵的值(預設 `0xFF`),字元 `q` 不變。因為字元不變,沒在組字時 Claude 的切換器也可能不會再被觸發。

**尚未在 Mac 上實測。** 如果輸入法因此認不出 Ctrl+Q,可以試別的鍵碼:

```bash
"$HOME/Library/Application Support/ClaudeKeyFix/ClaudeKeyFix" --keycode 0x6C
```

記錄檔在 `~/Library/Application Support/ClaudeKeyFix/ClaudeKeyFix.log`。

## 測試用參數

- Windows:`ClaudeKeyFix.exe --test-target 程式.exe` 改成攔指定程式,而且連模擬按鍵也處理
- macOS:`ClaudeKeyFix --bundle-id <bundle id>` 改成攔指定 app
