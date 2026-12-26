// No Cache Storage: never persist application responses, authentication, documents or scans.
self.addEventListener("install", event => event.waitUntil(self.skipWaiting()));
self.addEventListener("activate", event => event.waitUntil(self.clients.claim()));

self.addEventListener("fetch", event => {
    const request = event.request;
    if (request.method !== "GET" || request.mode !== "navigate" || new URL(request.url).origin !== self.location.origin) return;
    event.respondWith((async () => {
        try { return await fetch(request); }
        catch {
            return new Response(`<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Scan Bridge offline</title></head><body style="font-family:system-ui;max-width:38rem;margin:3rem auto;padding:0 1rem"><h1>Scan Bridge is offline</h1><p>The server cannot be reached. Check your connection and try again.</p><p>Scanning, documents and uploads require the server. Nothing is queued or retried automatically.</p><button onclick="location.reload()">Try again</button></body></html>`, {
                status: 503, headers: { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-store" }
            });
        }
    })());
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    const targetUrl = event.notification.data?.url ?? self.registration.scope;
    event.waitUntil((async () => {
        const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
        const existing = windows.find(client => new URL(client.url).origin === new URL(targetUrl).origin);
        if (existing) {
            await existing.focus();
            if ("navigate" in existing) await existing.navigate(targetUrl);
            return;
        }
        await self.clients.openWindow(targetUrl);
    })());
});
