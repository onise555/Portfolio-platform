/*
 * The admin's service worker, and all it does: show a web push notice, and open the admin when
 * the notice is clicked. It caches nothing and intercepts no request - the site is server
 * rendered and works without it - so it is registered only by the notifications screen, scoped
 * to /admin/, when the owner subscribes a browser.
 *
 * The push arrives encrypted to this browser (RFC 8291); by the time the event fires the browser
 * has decrypted it, and the data is the server's JSON: { title, body, url }.
 */

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));

self.addEventListener('push', event => {
  let notice = { title: 'Folio', body: 'Something happened on the site.', url: '/admin' };
  try {
    if (event.data) notice = { ...notice, ...event.data.json() };
  } catch {
    if (event.data) notice.body = event.data.text();
  }

  event.waitUntil(self.registration.showNotification(notice.title, {
    body: notice.body,
    data: { url: notice.url || '/admin' },
    icon: '/favicon.ico',
    badge: '/favicon.ico',
    // One notice per subject: a second "New feedback" replaces the first rather than stacking.
    tag: notice.title,
    renotify: true
  }));
});

self.addEventListener('notificationclick', event => {
  event.notification.close();
  const target = new URL(event.notification.data?.url || '/admin', self.location.origin).href;

  event.waitUntil((async () => {
    const open = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
    // An admin tab already open is brought forward and taken there, rather than a second one opened.
    const tab = open.find(c => new URL(c.url).pathname.startsWith('/admin'));
    if (tab) {
      await tab.focus();
      if ('navigate' in tab) await tab.navigate(target);
      return;
    }
    await self.clients.openWindow(target);
  })());
});
