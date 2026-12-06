# ClaudeKeyFix

讓 Claude 桌面 app 不再搶走輸入法(例如自然輸入法)的 Ctrl+Q 換候選字。

## 原因

Claude 的「切換最近項目」快捷鍵在 Windows 上寫死為 Ctrl+Q,設定裡不能改。它判斷按鍵時,`e.key` 不是字母就改看 `e.code === "KeyQ"`。輸入法組字中按 Ctrl+Q,`e.key` 是 `Process`,`e.code` 卻仍是由實體掃描碼算出的 `KeyQ`。結果輸入法換候選字的同時,Claude 也打開切換器、搶走焦點,組字就斷了。

## 做法

背景常駐的小程式,**只在 Claude 桌面 app 是前景視窗時**,把實體的 Ctrl+Q 換成一個掃描碼為 0 的 Q:

- 輸入法看虛擬鍵,照樣收到 Ctrl+Q,換候選字正常
- Chromium 算不出 `e.code`,Claude 切換器的條件不成立

不修改 Claude、不注入,其他程式完全不受影響。

## 已知限制

沒在組字時按 Ctrl+Q,`e.key` 是字母 `q`,Claude 的切換器還是會打開。外部程式看不到輸入法是否正在組字,所以這部分無法區分。

## 安裝

需要 .NET 11 SDK。

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1     # 編譯、開機自動執行、立即啟動
powershell -ExecutionPolicy Bypass -File uninstall.ps1   # 停止並移除
```

在背景執行,不顯示系統匣圖示。要停止就執行 `uninstall.ps1`,或在工作管理員結束 `ClaudeKeyFix`。

`ClaudeKeyFix.exe --test-target 程式.exe` 是測試用:改成攔指定程式,而且連模擬按鍵也處理。
