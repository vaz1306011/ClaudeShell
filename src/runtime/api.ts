/**
 * claude.ai 的同源 API(和 app 畫面自己用的是同一組,帶使用者本來的登入)。
 * 只讀取或做使用者按下按鈕時要求的動作,不外傳任何資料。
 */

export interface Conversation {
  uuid: string;
  name: string;
  updated_at: string;
  created_at: string;
  project_uuid?: string | null;
  project?: { uuid: string; name: string } | null;
  is_archived?: boolean;
  archived_at?: string | null;
}

export interface Project {
  uuid: string;
  name: string;
  archived_at?: string | null;
}

function cookie(name: string): string | undefined {
  return document.cookie
    .split('; ')
    .find((c) => c.startsWith(name + '='))
    ?.slice(name.length + 1);
}

let orgPromise: Promise<string> | undefined;

export function orgId(): Promise<string> {
  return (orgPromise ??= (async () => {
    const c = cookie('lastActiveOrg');
    if (c) return decodeURIComponent(c);
    const orgs = await getJson<{ uuid: string }[]>('/api/organizations');
    if (!Array.isArray(orgs) || !orgs[0]) throw new Error('找不到組織 ID');
    return orgs[0].uuid;
  })().catch((e) => {
    orgPromise = undefined;
    throw e;
  }));
}

export async function getJson<T>(path: string, init?: RequestInit): Promise<T> {
  const r = await fetch(path, { credentials: 'include', ...init });
  if (!r.ok) throw new Error(`${init?.method ?? 'GET'} ${path} → ${r.status}`);
  return r.json() as Promise<T>;
}

/** 分頁抓到底(上限 maxItems) */
export async function listConversations(extraQuery = '', maxItems = 2000): Promise<Conversation[]> {
  const org = await orgId();
  const out: Conversation[] = [];
  const page = 200;
  for (let offset = 0; offset < maxItems; offset += page) {
    const batch = await getJson<Conversation[]>(
      `/api/organizations/${org}/chat_conversations?limit=${page}&offset=${offset}${extraQuery}`,
    );
    if (!Array.isArray(batch)) break;
    out.push(...batch);
    if (batch.length < page) break;
  }
  return out;
}

export async function listProjects(): Promise<Project[]> {
  const org = await orgId();
  const r = await getJson<Project[] | { data: Project[] }>(`/api/organizations/${org}/projects?limit=500`);
  return Array.isArray(r) ? r : (r.data ?? []);
}

export function projectOf(c: Conversation): string | null {
  return c.project_uuid ?? c.project?.uuid ?? null;
}
