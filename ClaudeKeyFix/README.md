# ClaudeKeyFix

讓 Claude 桌面 app 不再搶走輸入法(例如自然輸入法)的 Ctrl+Q 換候選字。Windows 和 macOS 都有。

## 原因

Claude 的「切換最近項目」快捷鍵在 Windows 和 Mac 上都寫死為 Ctrl+Q(只有 Linux 是 Alt+Q),設定裡不能改。它判斷按鍵時,`e.key` 不是字母就改看 `e.code === "KeyQ"`。輸入法組字中按 Ctrl+Q,`e.key` 是 `Process`,`e.code` 卻仍是由實體按鍵算出的 `KeyQ`。結果輸入法換候選字的同時,Claude 也打開切換器、搶走焦點,組字就斷了。

## 做法

小程式在背景作用,**只在 Claude 桌面 app 是前景視窗時**,讓 Ctrl+Q 不帶實體按鍵資訊:

- 輸入法看的是按鍵本身(Q),照樣收到 Ctrl+Q,換候選字正常
- Chromium 算不出 `e.code`,Claude 切換器的條件不成立

不修改 Claude、不注入,其他程式完全不受影響。

打開程式會出現一個小視窗,只有兩個開關:

- **啟用**:開始或停止作用
- **開機(登入)時自動啟動**:開機後直接在背景執行,不開視窗

關掉視窗時,工具開著就留在背景繼續作用(不顯示系統匣或 Dock 圖示);工具關著就整個結束。在背景時再打開一次程式,視窗就會回來。

## Windows

`publish\ClaudeKeyFix.exe` 是單一原生執行檔(Native AOT,約 900 KB),**不需要安裝 .NET**,放在哪裡都能直接執行。視窗是 Win11 風格(Mica 背景、跟著系統深淺色和強調色)。

自己編譯需要 .NET 11 SDK 和 Visual Studio C++ 工具:

```powershell
dotnet publish -c Release -o publish
```

開機自動啟動寫在 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`。exe 搬了位置的話,打開一次新位置的 exe,開機啟動就會改指向那裡。

已知限制:沒在組字時按 Ctrl+Q,`e.key` 是字母 `q`,Claude 的切換器還是會打開。外部程式看不到輸入法是否正在組字,所以這部分無法區分。

## macOS

需要 macOS 13 以上和 Xcode 命令列工具(`xcode-select --install`)。

```bash
./mac/build.sh
```

編好的 `mac/build/ClaudeKeyFix.app` 拖進「應用程式」資料夾後打開。視窗是系統設定風格的表單。第一次會要求「輔助使用」權限,到 **系統設定 → 隱私權與安全性 → 輔助使用** 允許 `ClaudeKeyFix` 後就會開始作用(不用重開)。重新編譯後簽章會變,要再允許一次。

按 Cmd+Q 跟關掉視窗一樣,工具開著就留在背景。要完全結束,把「啟用」關掉再關視窗,或在視窗開著時從 Dock 圖示選「結束」。

「登入時自動啟動」用 SMAppService 註冊,系統可能會要求在 **系統設定 → 一般 → 登入項目** 允許。舊版 `install.sh` 裝的背景程式,`build.sh` 會順便移除。

Mac 版的做法是在 Claude 裡幫 Ctrl+Q 補上 Option(鍵碼不動)。自然輸入法把 Ctrl+Option+Q 當成 Ctrl+Q 換候選字,Claude 的切換器只認沒按 Option 的 Ctrl+Q,所以不會打開。Mac 的輸入法只認實體鍵碼,改鍵碼(像 Windows 版拿掉掃描碼那樣)輸入法就收不到,所以不能用 Windows 的做法。

已知限制:工具開著時,Claude 裡按 Ctrl+Q 一律不會打開最近項目切換器(外部程式看不到輸入法是否正在組字),需要時把開關關掉。

已在 macOS 搭配自然輸入法實測。

## 測試用參數

Windows:`ClaudeKeyFix.exe --test-target 程式.exe` 改成攔指定程式,而且連模擬按鍵也處理。
