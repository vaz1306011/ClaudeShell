/** 一個外掛:在符合的頁面上啟動,回傳的函式用來停止 */
export interface Plugin {
  name: string;
  description: string;
  /** 只在回傳 true 的頁面啟動 */
  match(loc: Location): boolean;
  start(): void | (() => void);
}

const SETTINGS_KEY = 'claudeShell.settings';

interface Settings {
  disabled: string[];
}

function loadSettings(): Settings {
  try {
    const s = JSON.parse(localStorage.getItem(SETTINGS_KEY) ?? '{}');
    return { disabled: Array.isArray(s.disabled) ? s.disabled : [] };
  } catch {
    return { disabled: [] };
  }
}

function saveSettings(s: Settings) {
  localStorage.setItem(SETTINGS_KEY, JSON.stringify(s));
}

/** 只在 Claude 自己的頁面動作,第三方 iframe(付款、登入供應商等)一律不碰 */
export function isClaudePage(loc: Location): boolean {
  if (loc.protocol === 'http:' || loc.protocol === 'https:') {
    return /(^|\.)claude\.(ai|com)$/.test(loc.hostname);
  }
  return loc.protocol !== 'about:' && loc.protocol !== 'data:' && loc.protocol !== 'blob:';
}

export function isChatPage(loc: Location): boolean {
  return /(^|\.)claude\.(ai|com)$/.test(loc.hostname);
}

export function runPlugins(plugins: Plugin[]) {
  const settings = loadSettings();
  const stops = new Map<string, () => void>();

  const startOne = (p: Plugin) => {
    if (stops.has(p.name) || settings.disabled.includes(p.name) || !p.match(location)) return;
    try {
      const stop = p.start();
      stops.set(p.name, stop ?? (() => {}));
      console.info(`[ClaudeShell] 啟動 ${p.name}`);
    } catch (e) {
      console.error(`[ClaudeShell] ${p.name} 啟動失敗`, e);
    }
  };
  const stopOne = (name: string) => {
    try {
      stops.get(name)?.();
    } catch (e) {
      console.error(`[ClaudeShell] ${name} 停止失敗`, e);
    }
    stops.delete(name);
  };

  plugins.forEach(startOne);

  // 主控台用:__claudeShell.list() / enable('name') / disable('name')
  (window as any).__claudeShell = {
    list: () => plugins.map((p) => ({ name: p.name, description: p.description, running: stops.has(p.name), enabled: !settings.disabled.includes(p.name) })),
    enable(name: string) {
      settings.disabled = settings.disabled.filter((n) => n !== name);
      saveSettings(settings);
      const p = plugins.find((x) => x.name === name);
      if (p) startOne(p);
    },
    disable(name: string) {
      if (!settings.disabled.includes(name)) settings.disabled.push(name);
      saveSettings(settings);
      stopOne(name);
    },
  };
}

/** 等 DOM 有東西再跑;payload 可能在 document 還是空的時候就執行 */
export function onReady(fn: () => void) {
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', fn, { once: true });
  else fn();
}
