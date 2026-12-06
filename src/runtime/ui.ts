/** 共用 DOM 工具;樣式只用 currentColor 和透明度,跟著 app 的亮暗主題走 */

export function el<K extends keyof HTMLElementTagNameMap>(
  tag: K,
  props: Partial<Record<string, string>> = {},
  ...children: (Node | string | null | undefined)[]
): HTMLElementTagNameMap[K] {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(props)) if (v !== undefined) e.setAttribute(k, v);
  for (const c of children) if (c != null) e.append(c);
  return e;
}

export function addStyle(id: string, css: string): () => void {
  document.getElementById(id)?.remove();
  const s = el('style', { id }, css);
  document.head.append(s);
  return () => s.remove();
}

/** 防抖的 MutationObserver,React 重繪後重新套用 */
export function observe(fn: () => void, delay = 150): () => void {
  let t: number | undefined;
  const mo = new MutationObserver(() => {
    clearTimeout(t);
    t = window.setTimeout(fn, delay);
  });
  mo.observe(document.body, { childList: true, subtree: true });
  fn();
  return () => {
    clearTimeout(t);
    mo.disconnect();
  };
}

export function relTime(iso: string): string {
  const d = new Date(iso);
  const diff = (Date.now() - d.getTime()) / 1000;
  if (diff < 3600) return `${Math.max(1, Math.round(diff / 60))} 分鐘前`;
  if (diff < 86400) return `${Math.round(diff / 3600)} 小時前`;
  if (diff < 86400 * 30) return `${Math.round(diff / 86400)} 天前`;
  return d.toLocaleDateString();
}
