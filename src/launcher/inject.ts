import { appendFileSync } from 'node:fs';
import type { Cdp } from './cdp.js';

const AUTO_ATTACH = { autoAttach: true, waitForDebuggerOnStart: true, flatten: true };
const SCRIPT_TARGETS = new Set(['page', 'iframe', 'webview']);

export interface InjectOptions {
  payload: string;
  log: (msg: string) => void;
  /** 探查模式:記錄 API 請求和頁面上的全域物件,寫到這個檔案 */
  discoverFile?: string;
}

/**
 * 自動附加到每個 renderer,注入 payload。
 * payload 本身會檢查網址,只在 Claude 自己的頁面上動作,第三方 iframe 會直接略過。
 */
export async function setupInjection(cdp: Cdp, opts: InjectOptions): Promise<void> {
  const { payload, log } = opts;

  cdp.on('Target.attachedToTarget', async (p: any) => {
    const sid: string = p.sessionId;
    const info = p.targetInfo;
    try {
      if (SCRIPT_TARGETS.has(info.type)) {
        await cdp.send('Page.enable', {}, sid).catch(() => {});
        await cdp.send('Page.addScriptToEvaluateOnNewDocument', { source: payload }, sid);
        if (!p.waitingForDebugger) {
          await cdp.send('Runtime.evaluate', { expression: payload }, sid).catch(() => {});
        }
        // 讓跨程序的 iframe 也會被附加
        await cdp.send('Target.setAutoAttach', AUTO_ATTACH, sid).catch(() => {});
        log(`注入 ${info.type}: ${info.url || '(空白)'}`);
        if (opts.discoverFile) await discover(cdp, sid, opts.discoverFile);
      }
    } catch (e) {
      log(`注入失敗 ${info.type} ${info.url}: ${(e as Error).message}`);
    } finally {
      if (p.waitingForDebugger) await cdp.send('Runtime.runIfWaitingForDebugger', {}, sid).catch(() => {});
    }
  });

  await cdp.send('Target.setAutoAttach', AUTO_ATTACH);
}

/** 探查模式:只記錄方法、網址、回應內容(截斷),不記錄任何 header 或 cookie */
async function discover(cdp: Cdp, sid: string, file: string): Promise<void> {
  const write = (obj: object) => appendFileSync(file, JSON.stringify({ t: new Date().toISOString(), sid, ...obj }) + '\n');
  const reqs = new Map<string, { method: string; url: string; body?: string }>();

  cdp.on('Network.requestWillBeSent', (p: any, s?: string) => {
    if (s !== sid) return;
    const url: string = p.request.url;
    if (!/\/api\/|^app:|^claude:|ipc|bridge/i.test(url) || /\.(js|css|png|svg|woff2?)(\?|$)/.test(url)) return;
    reqs.set(p.requestId, { method: p.request.method, url, body: p.request.postData?.slice(0, 2000) });
  });
  cdp.on('Network.loadingFinished', async (p: any, s?: string) => {
    if (s !== sid) return;
    const r = reqs.get(p.requestId);
    if (!r) return;
    reqs.delete(p.requestId);
    let body = '';
    try {
      const res = await cdp.send('Network.getResponseBody', { requestId: p.requestId }, sid);
      body = res.base64Encoded ? '(binary)' : String(res.body).slice(0, 4000);
    } catch {}
    write({ kind: 'request', ...r, response: body });
  });
  await cdp.send('Network.enable', {}, sid).catch(() => {});

  // 頁面載入後列出非標準的全域物件和它們的方法(找 preload 暴露的 bridge)
  const probe = `(() => {
    const f = document.createElement('iframe'); f.style.display = 'none'; document.documentElement.appendChild(f);
    const std = new Set(Object.getOwnPropertyNames(f.contentWindow)); f.remove();
    const out = { url: location.href, globals: {} };
    for (const k of Object.getOwnPropertyNames(window)) {
      if (std.has(k) || k.startsWith('__claudeShell') || k.startsWith('webpack')) continue;
      const v = window[k];
      if (v && typeof v === 'object') {
        const sub = {};
        for (const k2 of Object.keys(v).slice(0, 80)) {
          const v2 = v[k2];
          sub[k2] = typeof v2 === 'object' && v2 ? Object.keys(v2).slice(0, 60) : typeof v2;
        }
        out.globals[k] = sub;
      } else out.globals[k] = typeof v;
    }
    return JSON.stringify(out);
  })()`;
  const runProbe = async () => {
    try {
      const r = await cdp.send('Runtime.evaluate', { expression: probe, returnByValue: true }, sid);
      write({ kind: 'globals', data: JSON.parse(r.result.value) });
    } catch {}
  };
  cdp.on('Page.loadEventFired', (_p: any, s?: string) => {
    if (s === sid) setTimeout(runProbe, 3000);
  });
  setTimeout(runProbe, 3000);
}
