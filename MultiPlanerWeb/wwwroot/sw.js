self.addEventListener('install', () => {
    self.skipWaiting();
});

self.addEventListener('activate', (event) => {
    event.waitUntil(self.clients.claim());
});

self.addEventListener('push', (event) => {
    let data = { title: 'MultiPlaner', body: 'You have a new notification.', actionUrl: '/dashboard' };
    if (event.data) {
        try {
            data = Object.assign(data, event.data.json());
        } catch {
            data.body = event.data.text();
        }
    }

    event.waitUntil(
        self.registration.showNotification(data.title || 'MultiPlaner', {
            body: data.body || '',
            icon: '/_content/MultiPlanerSharedUI/images/icon.svg',
            badge: '/_content/MultiPlanerSharedUI/images/icon.svg',
            data: { actionUrl: data.actionUrl || '/dashboard' }
        })
    );
});

self.addEventListener('notificationclick', (event) => {
    event.notification.close();
    const targetPath = (event.notification.data && event.notification.data.actionUrl) || '/dashboard';
    const targetUrl = new URL(targetPath, self.location.origin).href;

    event.waitUntil(
        self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then((clients) => {
            for (const client of clients) {
                if (client.url.startsWith(self.location.origin) && 'focus' in client) {
                    if ('navigate' in client) {
                        client.navigate(targetUrl);
                    }
                    return client.focus();
                }
            }
            return self.clients.openWindow(targetUrl);
        })
    );
});
