import type { Readable, Writable } from 'node:stream';

/** 傳輸層:pipe(fd 3/4,NUL 分隔)或 WebSocket */
export interface Transport {
  send(msg: string): void;
  onMessage(cb: (msg: string) => void): void;
  onClose(cb: () => void): void;
}

export function pipeTransport(toBrowser: Writable, fromBrowser: Readable): Transport {
  let buf = '';
  let handler: (msg: string) => void = () => {};
  fromBrowser.setEncoding('utf8');
  fromBrowser.on('data', (chunk: string) => {
    buf += chunk;
    let i: number;
    while ((i = buf.indexOf('\0')) >= 0) {
      const msg = buf.slice(0, i);
      buf = buf.slice(i + 1);
      handler(msg);
    }
  });
  return {
    send: (msg) => void toBrowser.write(msg + '\0'),
    onMessage: (cb) => void (handler = cb),
    onClose: (cb) => void fromBrowser.on('close', cb),
  };
}

export async function wsTransport(url: string): Promise<Transport> {
  const ws = new WebSocket(url);
  await new Promise<void>((res, rej) => {
    ws.addEventListener('open', () => res(), { once: true });
    ws.addEventListener('error', () => rej(new Error(`WebSocket 連線失敗: ${url}`)), { once: true });
  });
  return {
    send: (msg) => ws.send(msg),
    onMessage: (cb) => ws.addEventListener('message', (e) => cb(String(e.data))),
    onClose: (cb) => ws.addEventListener('close', () => cb()),
  };
}

type Listener = (params: any, sessionId?: string) => void;

/** 極簡 CDP 用戶端,支援 flatten 模式的 sessionId */
export class Cdp {
  private nextId = 1;
  private pending = new Map<number, { resolve: (v: any) => void; reject: (e: Error) => void; method: string }>();
  private listeners = new Map<string, Set<Listener>>();

  constructor(private t: Transport) {
    t.onMessage((raw) => {
      let msg: any;
      try {
        msg = JSON.parse(raw);
      } catch {
        return;
      }
      if (typeof msg.id === 'number') {
        const p = this.pending.get(msg.id);
        if (!p) return;
        this.pending.delete(msg.id);
        if (msg.error) p.reject(new Error(`${p.method}: ${msg.error.message}`));
        else p.resolve(msg.result);
      } else if (msg.method) {
        this.listeners.get(msg.method)?.forEach((l) => l(msg.params, msg.sessionId));
      }
    });
    t.onClose(() => {
      for (const p of this.pending.values()) p.reject(new Error('CDP 連線已關閉'));
      this.pending.clear();
      this.listeners.get('__close')?.forEach((l) => l(undefined));
    });
  }

  send<T = any>(method: string, params: object = {}, sessionId?: string): Promise<T> {
    const id = this.nextId++;
    return new Promise<T>((resolve, reject) => {
      this.pending.set(id, { resolve, reject, method });
      this.t.send(JSON.stringify(sessionId ? { id, method, params, sessionId } : { id, method, params }));
    });
  }

  on(method: string, l: Listener): void {
    let set = this.listeners.get(method);
    if (!set) this.listeners.set(method, (set = new Set()));
    set.add(l);
  }

  onClose(cb: () => void): void {
    this.on('__close', cb);
  }
}
