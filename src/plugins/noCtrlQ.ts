import { isClaudePage, type Plugin } from '../runtime/core';

/**
 * 攔下 Ctrl+Q,不讓 app 的選單快捷鍵(結束 app)吃掉它。
 * Electron 的選單快捷鍵只處理畫面沒 preventDefault 的按鍵,所以在 capture 階段攔下就好。
 * 輸入法在 OS 層先拿到按鍵,不受影響;選字中(isComposing)的按鍵完全不碰。
 */
export const noCtrlQ: Plugin = {
  name: 'noCtrlQ',
  description: '停用 Ctrl+Q,讓輸入法快捷鍵恢復作用',
  match: isClaudePage,
  start() {
    const onKey = (e: KeyboardEvent) => {
      if (e.isComposing) return;
      if (e.ctrlKey && !e.altKey && !e.shiftKey && !e.metaKey && e.code === 'KeyQ') {
        e.preventDefault();
        e.stopImmediatePropagation();
      }
    };
    window.addEventListener('keydown', onKey, true);
    return () => window.removeEventListener('keydown', onKey, true);
  },
};
