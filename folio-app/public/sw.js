/*
 * The admin's service worker, and all it does: show a web push notice, and open what the notice is
 * about when it is clicked. It caches nothing and intercepts no request - the site is server
 * rendered and works without it - so it is registered only by the notifications screen, scoped
 * to /admin/, when the owner subscribes a browser.
 *
 * The push arrives encrypted to this browser (RFC 8291); by the time the event fires the browser
 * has decrypted it, and the data is the server's JSON: { title, body, url }. The url is the
 * notice's own place - the feedback, the share link, a failed run - and /admin when it names none.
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
    // The brand tile (the mark every email carries), and its letter alone for the status bar,
    // which draws only a shape.
    icon: '/sw-icon.png',
    badge: '/sw-badge.png',
    lang: /[Ⴀ-ჿ]/.test(notice.title + notice.body) ? 'ka' : 'en',
    // One notice per thing: a second press on the same feedback replaces the first, and two
    // people writing are two notices rather than the second hiding the first.
    tag: notice.url || notice.title,
    renotify: true
  }));
});

self.addEventListener('notificationclick', event => {
  event.notification.close();
  const target = new URL(event.notification.data?.url || '/admin', self.location.origin);

  event.waitUntil((async () => {
    // A place outside the site - a build's run - opens on its own, and the admin stays where it is.
    if (target.origin !== self.location.origin) {
      await self.clients.openWindow(target.href);
      return;
    }
    const open = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
    // An admin tab already open is brought forward and taken there, rather than a second one opened.
    const tab = open.find(c => new URL(c.url).pathname.startsWith('/admin'));
    // A tab this worker does not control cannot be navigated; then the notice opens its own.
    if (tab && 'navigate' in tab) {
      try {
        await tab.focus();
        await tab.navigate(target.href);
        return;
      } catch { /* not ours to steer */ }
    }
    await self.clients.openWindow(target.href);
  })());
});
