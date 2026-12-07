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

「登入時自動啟動」用 SMAppService 註冊,系統可能會要求在 **系統設定 → 一般 → 登入項目** 允許。舊版 `install.sh` 裝的背景程式,`build.sh` 會順便移除。

Mac 版的做法是把 Ctrl+Q 的實體鍵碼換成沒有對應按鍵的值(`0xFF`)。換鍵碼時系統會用新鍵碼重算字元(變成空的),所以要把原本的字元 `q` 放回去,輸入法(自然輸入法只看字元)才收得到。沒在組字時 `e.key` 是 `q`,Claude 的切換器還是會打開,和 Windows 一樣。

**尚未在 Mac 上實測。**

## 測試用參數

Windows:`ClaudeKeyFix.exe --test-target 程式.exe` 改成攔指定程式,而且連模擬按鍵也處理。
