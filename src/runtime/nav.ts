/**
 * 在 app 裡換頁但不整頁重新載入:
 * 有同網址的原生連結就點它(走 app 自己的路由),沒有就試 Next.js router,最後才整頁跳轉。
 */
export function navigate(href: string) {
  const native = [...document.querySelectorAll<HTMLAnchorElement>(`a[href="${CSS.escape(href)}"]`)].find(
    (a) => !a.closest('.cs-pg, .cs-ab'),
  );
  if (native) {
    native.click();
    return;
  }
  const router = (window as any).next?.router;
  if (router?.push) {
    router.push(href);
    return;
  }
  location.assign(href);
}
