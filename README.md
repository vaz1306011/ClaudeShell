# ClaudeShell

Claude 桌面 app(Windows)的使用者端注入工具,類似 Vencord。**不修改 app 的任何檔案**:用除錯 pipe 啟動 app,再透過 Chrome DevTools Protocol 把外掛注入畫面。

## 外掛

| 名稱 | 功能 |
| --- | --- |
| `noCtrlQ` | 停用 Ctrl+Q,讓輸入法快捷鍵恢復作用 |
| `projectGroups` | Chat 側邊欄的聊天室依 project 分組,沒有 project 的歸到「未分類」;側邊欄上方可切回原本清單 |

在 app 裡開 DevTools 不方便,所以外掛開關暫時用主控台:`__claudeShell.list()`、`__claudeShell.disable('名稱')`、`__claudeShell.enable('名稱')`。

## 使用

```powershell
npm install
npm run build
powershell -ExecutionPolicy Bypass -File scripts/install-shortcut.ps1   # 建立開始選單捷徑(選用)
```

1. **先從系統匣完全結束 Claude**。正在執行時啟動器會拒絕啟動,因為強制關掉會中斷正在跑的 Code session
2. `npm start`,或點開始選單的「Claude (ClaudeShell)」
3. 啟動器視窗要保持開著(可以最小化),app 關掉時它會跟著結束

### 啟動選項

- `npm start -- --port`:pipe 連不上時改用本機連接埠(隨機埠、只綁 127.0.0.1)。開著的期間,本機其他程式也能透過這個埠控制 app,所以只在 pipe 不能用時才用
- `npm run discover`:探查模式,把 API 請求和頁面全域物件記錄到 `logs/`,用來開發新外掛。只記錄網址和回應內容,不記錄 header 或 cookie,但內容可能包含聊天室標題

## 注意

- app 偵測到除錯參數時會自行停用部分敏感功能(例如密碼管理器自動填入),這是 app 的安全機制,ClaudeShell 不會繞過
- 外掛依賴 claude.ai 的內部 API 和畫面結構,官方改版後可能失效
- 從原本的捷徑啟動 Claude 完全不受影響
