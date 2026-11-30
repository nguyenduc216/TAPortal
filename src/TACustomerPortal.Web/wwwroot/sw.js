// Service worker of "Hóa đơn tự động" (operator 2026-11-30): makes the portal installable and shows push notifications
// (money on an order, a transaction to handle). It caches nothing: every page comes from the server, signed in.
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));

self.addEventListener('push', event => {
    let data = {};
    try { data = event.data ? event.data.json() : {}; } catch { data = { body: event.data && event.data.text() }; }
    const title = data.title || 'Hóa đơn tự động';
    // Open pages of the portal also show it inside the page (operator 2026-11-30), whatever Windows / the phone does with
    // system notifications. The system notification is still shown (browsers require it for every push).
    const toPages = self.clients.matchAll({ type: 'window', includeUncontrolled: true })
        .then(list => list.forEach(c => c.postMessage({ type: 'cp-push', title, body: data.body || '', url: data.url || '/' })));
    event.waitUntil(Promise.all([toPages, self.registration.showNotification(title, {
        body: data.body || '',
        tag: data.tag || undefined,
        renotify: !!data.tag,
        icon: '/images/app-192.png',
        badge: '/images/favicon-32x32.png',
        data: { url: data.url || '/' }
    })]));
});

// Tap: focus an open window of the portal and go to the page, or open one.
self.addEventListener('notificationclick', event => {
    event.notification.close();
    const url = new URL((event.notification.data && event.notification.data.url) || '/', self.location.origin).href;
    event.waitUntil((async () => {
        const all = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
        const open = all.find(c => new URL(c.url).origin === self.location.origin);
        if (open) { await open.focus(); return open.navigate ? open.navigate(url) : undefined; }
        return self.clients.openWindow(url);
    })());
});
