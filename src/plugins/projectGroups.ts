import { isChatPage, type Plugin } from '../runtime/core';
import { listConversations, listProjects, projectOf, type Conversation } from '../runtime/api';
import { addStyle, el, observe } from '../runtime/ui';
import { navigate } from '../runtime/nav';

const STATE_KEY = 'claudeShell.projectGroups';
const PER_GROUP = 6;
const REFRESH_MS = 60_000;

interface State {
  grouped: boolean;
  collapsed: string[];
  expanded: string[];
}

function loadState(): State {
  try {
    const s = JSON.parse(localStorage.getItem(STATE_KEY) ?? '{}');
    return { grouped: s.grouped !== false, collapsed: s.collapsed ?? [], expanded: s.expanded ?? [] };
  } catch {
    return { grouped: true, collapsed: [], expanded: [] };
  }
}

const CSS = `
.cs-pg { margin: 4px 0 8px; font-size: 13px; }
.cs-pg-bar { display: flex; align-items: center; justify-content: space-between; padding: 4px 8px; opacity: .65; font-size: 12px; }
.cs-pg-bar button, .cs-pg-more { background: none; border: 0; color: inherit; cursor: pointer; font: inherit; padding: 2px 4px; border-radius: 4px; }
.cs-pg-bar button:hover, .cs-pg-more:hover { background: color-mix(in srgb, currentColor 10%, transparent); }
.cs-pg-head { display: flex; align-items: center; gap: 6px; width: 100%; padding: 5px 8px; background: none; border: 0; color: inherit; font: inherit; font-weight: 600; cursor: pointer; border-radius: 6px; text-align: left; }
.cs-pg-head:hover { background: color-mix(in srgb, currentColor 8%, transparent); }
.cs-pg-head .cs-pg-caret { width: 10px; opacity: .6; transition: transform .15s; }
.cs-pg-group.collapsed .cs-pg-caret { transform: rotate(-90deg); }
.cs-pg-group.collapsed .cs-pg-items { display: none; }
.cs-pg-count { margin-left: auto; opacity: .45; font-weight: 400; font-size: 11px; }
.cs-pg-items { list-style: none; margin: 0; padding: 0 0 4px 16px; }
.cs-pg-items a { display: block; padding: 4px 8px; border-radius: 6px; color: inherit; text-decoration: none; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.cs-pg-items a:hover { background: color-mix(in srgb, currentColor 8%, transparent); }
.cs-pg-items a.active { background: color-mix(in srgb, currentColor 14%, transparent); }
.cs-pg-more { margin-left: 16px; opacity: .55; font-size: 12px; }
.cs-pg-err { padding: 4px 8px; opacity: .6; font-size: 12px; }
.cs-pg-hidden { display: none !important; }
`;

/** 找到原生「最近的項目」清單:側邊欄裡包住所有 /chat/ 連結的最小容器 */
function findNativeList(): HTMLElement | null {
  const side = document.querySelector('[role="complementary"], aside, nav');
  if (!side) return null;
  const links = [...side.querySelectorAll<HTMLAnchorElement>('a[href^="/chat/"]')].filter((a) => !a.closest('.cs-pg'));
  if (links.length < 2) return null;
  let node: HTMLElement | null = links[0].parentElement;
  while (node && !links.every((a) => node!.contains(a))) node = node.parentElement;
  return node;
}

export const projectGroups: Plugin = {
  name: 'projectGroups',
  description: 'Chat 側邊欄的聊天室依 project 分組,沒有 project 的另成一組',
  match: isChatPage,
  start() {
    const state = loadState();
    const save = () => localStorage.setItem(STATE_KEY, JSON.stringify(state));
    const removeStyle = addStyle('cs-pg-style', CSS);
    const root = el('div', { class: 'cs-pg' });
    let convs: Conversation[] = [];
    let projectNames = new Map<string, string>();
    let error = '';
    let lastPath = location.pathname;

    const load = async () => {
      try {
        const [c, p] = await Promise.all([listConversations('', 600), listProjects()]);
        convs = c.filter((x) => !x.is_archived && !x.archived_at);
        projectNames = new Map(p.map((x) => [x.uuid, x.name]));
        error = '';
      } catch (e) {
        error = `無法載入聊天室:${(e as Error).message}`;
        console.warn('[ClaudeShell] projectGroups', e);
      }
      render();
    };

    const render = () => {
      const bar = el(
        'div',
        { class: 'cs-pg-bar' },
        el('span', {}, state.grouped ? '依專案分組' : '原本的清單'),
        el('button', { type: 'button', 'data-act': 'toggle' }, state.grouped ? '切回原本' : '依專案分組'),
      );
      const body = el('div');
      if (state.grouped) {
        if (error) body.append(el('div', { class: 'cs-pg-err' }, error));
        // 分組,組內依更新時間排序;組之間依最近一次活動排序,「未分類」放最後
        const groups = new Map<string, Conversation[]>();
        for (const c of convs) {
          const k = projectOf(c) ?? '';
          (groups.get(k) ?? groups.set(k, []).get(k)!).push(c);
        }
        const keys = [...groups.keys()].sort((a, b) => {
          if (!a) return 1;
          if (!b) return -1;
          return groups.get(b)![0].updated_at.localeCompare(groups.get(a)![0].updated_at);
        });
        for (const k of keys) {
          const list = groups.get(k)!.sort((a, b) => b.updated_at.localeCompare(a.updated_at));
          const name = k ? (projectNames.get(k) ?? groups.get(k)![0].project?.name ?? '(未知專案)') : '未分類';
          const id = k || '__none';
          const showAll = state.expanded.includes(id);
          const items = el('ul', { class: 'cs-pg-items' });
          for (const c of showAll ? list : list.slice(0, PER_GROUP)) {
            const href = `/chat/${c.uuid}`;
            items.append(el('li', {}, el('a', { href, title: c.name, class: location.pathname === href ? 'active' : '' }, c.name || '(未命名)')));
          }
          if (list.length > PER_GROUP) {
            items.append(el('button', { type: 'button', class: 'cs-pg-more', 'data-more': id }, showAll ? '收起' : `顯示全部 ${list.length} 個`));
          }
          body.append(
            el(
              'div',
              { class: `cs-pg-group${state.collapsed.includes(id) ? ' collapsed' : ''}` },
              el('button', { type: 'button', class: 'cs-pg-head', 'data-group': id }, el('span', { class: 'cs-pg-caret' }, '▾'), name, el('span', { class: 'cs-pg-count' }, String(list.length))),
              items,
            ),
          );
        }
      }
      root.replaceChildren(bar, body);
    };

    root.addEventListener('click', (e) => {
      const t = e.target as HTMLElement;
      const a = t.closest('a');
      if (a) {
        e.preventDefault();
        navigate(a.getAttribute('href')!);
        return;
      }
      const btn = t.closest('button');
      if (!btn) return;
      if (btn.dataset.act === 'toggle') state.grouped = !state.grouped;
      const g = btn.dataset.group;
      if (g) state.collapsed = state.collapsed.includes(g) ? state.collapsed.filter((x) => x !== g) : [...state.collapsed, g];
      const m = btn.dataset.more;
      if (m) state.expanded = state.expanded.includes(m) ? state.expanded.filter((x) => x !== m) : [...state.expanded, m];
      save();
      render();
      place();
    });

    // 放到原生清單前面;分組模式下把原生清單藏起來(不刪,切回就恢復)
    const place = () => {
      const native = findNativeList();
      if (!native) return;
      if (root.nextElementSibling !== native) native.before(root);
      native.classList.toggle('cs-pg-hidden', state.grouped);
      if (location.pathname !== lastPath) {
        lastPath = location.pathname;
        // 換頁(例如新建聊天室)時更新清單
        void load();
      }
    };

    render();
    void load();
    const stopObserve = observe(place);
    const timer = window.setInterval(load, REFRESH_MS);
    return () => {
      stopObserve();
      clearInterval(timer);
      document.querySelectorAll('.cs-pg-hidden').forEach((n) => n.classList.remove('cs-pg-hidden'));
      root.remove();
      removeStyle();
    };
  },
};
