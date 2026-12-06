import { spawn, execFileSync } from 'node:child_process';
import { mkdirSync, readdirSync } from 'node:fs';
import { createServer } from 'node:net';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { Readable, Writable } from 'node:stream';
import { Cdp, pipeTransport, wsTransport, type Transport } from './cdp.js';
import { setupInjection } from './inject.js';

declare const __PAYLOAD__: string;

const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..');
const ALIAS_DIR = join(process.env.LOCALAPPDATA ?? '', 'Microsoft', 'WindowsApps');
const ALIAS = join(ALIAS_DIR, 'claude-desktop.exe');

/** 執行別名是特殊的重新導向點,existsSync / lstat 都看不到,只能從目錄清單確認 */
function aliasExists(): boolean {
  try {
    return readdirSync(ALIAS_DIR).some((n) => n.toLowerCase() === 'claude-desktop.exe');
  } catch {
    return false;
  }
}
const args = new Set(process.argv.slice(2));
const usePort = args.has('--port');
const discoverMode = args.has('--discover');

const log = (msg: string) => console.log(`[ClaudeShell ${new Date().toLocaleTimeString()}] ${msg}`);

/** 只認 WindowsApps 裡的桌面 app,不會誤判 Claude Code CLI(也叫 claude.exe) */
function desktopAppRunning(): boolean {
  try {
    const out = execFileSync(
      'powershell.exe',
      ['-NoProfile', '-Command', "@(Get-Process claude -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '*\\WindowsApps\\Claude_*' }).Count"],
      { encoding: 'utf8' },
    );
    return Number(out.trim()) > 0;
  } catch {
    return false;
  }
}

function freePort(): Promise<number> {
  return new Promise((res, rej) => {
    const s = createServer();
    s.listen(0, '127.0.0.1', () => {
      const port = (s.address() as { port: number }).port;
      s.close(() => res(port));
    });
    s.on('error', rej);
  });
}

async function waitFor<T>(fn: () => Promise<T>, ms: number): Promise<T> {
  const end = Date.now() + ms;
  for (;;) {
    try {
      return await fn();
    } catch (e) {
      if (Date.now() > end) throw e;
      await new Promise((r) => setTimeout(r, 300));
    }
  }
}

async function launch(): Promise<Transport> {
  if (usePort) {
    const port = await freePort();
    log(`以連接埠模式啟動(127.0.0.1:${port})`);
    spawn(ALIAS, [`--remote-debugging-port=${port}`], { stdio: 'ignore', detached: false });
    const ver = await waitFor(async () => {
      const r = await fetch(`http://127.0.0.1:${port}/json/version`);
      return (await r.json()) as { webSocketDebuggerUrl: string };
    }, 30_000);
    return wsTransport(ver.webSocketDebuggerUrl);
  }
  log('以 pipe 模式啟動');
  const child = spawn(ALIAS, ['--remote-debugging-pipe'], { stdio: ['ignore', 'ignore', 'ignore', 'pipe', 'pipe'] });
  child.on('exit', (code) => log(`app 程序結束(代碼 ${code})`));
  child.on('error', (e) => {
    log(`無法啟動 app:${e.message}`);
    process.exit(1);
  });
  return pipeTransport(child.stdio[3] as Writable, child.stdio[4] as Readable);
}

async function main() {
  if (!aliasExists()) {
    log(`找不到 Claude 的執行別名:${ALIAS}`);
    process.exit(1);
  }
  if (desktopAppRunning()) {
    log('Claude 桌面 app 正在執行。請先從系統匣完全結束它(正在跑的 Code session 會中斷),再重新執行 ClaudeShell。');
    process.exit(1);
  }

  const cdp = new Cdp(await launch());
  try {
    const v = await Promise.race([
      cdp.send('Browser.getVersion'),
      new Promise<never>((_, rej) => setTimeout(() => rej(new Error('逾時')), 20_000)),
    ]);
    log(`已連上 ${v.product}`);
  } catch (e) {
    log(`連不上 app 的除錯通道:${(e as Error).message}`);
    if (!usePort) log('pipe 模式可能無法經過執行別名傳遞,請在原本的指令後面加上 -- --port 再試一次');
    process.exit(1);
  }
  cdp.onClose(() => {
    log('app 已關閉,ClaudeShell 結束');
    process.exit(0);
  });

  let discoverFile: string | undefined;
  if (discoverMode) {
    mkdirSync(join(ROOT, 'logs'), { recursive: true });
    discoverFile = join(ROOT, 'logs', `discover-${Date.now()}.jsonl`);
    log(`探查模式:記錄寫入 ${discoverFile}`);
  }
  await setupInjection(cdp, { payload: __PAYLOAD__, log, discoverFile });
  log('注入完成,保持這個視窗開著(可以最小化)');
}

main().catch((e) => {
  log(`錯誤:${e?.stack ?? e}`);
  process.exit(1);
});
