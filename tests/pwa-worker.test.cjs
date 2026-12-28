const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

const root = path.join(__dirname, '../src/PaperlessScanBridge.Web/wwwroot');
function worker(fetch, options = {}) {
    const listeners = {};
    const shown = [];
    const registration = {
        scope: 'https://example.test/',
        getNotifications: options.getNotifications ?? (async () => []),
        showNotification: options.showNotification ?? (async (title, settings) => { shown.push({ title, ...settings }); })
    };
    const clients = options.clients ?? { claim: async () => {} };
    const self = { location: new URL('https://example.test/scanNotificationServiceWorker.js'),
        addEventListener: (type, listener) => { listeners[type] = listener; },
        skipWaiting: async () => {}, clients, registration };
    vm.runInNewContext(fs.readFileSync(path.join(root, 'scanNotificationServiceWorker.js'), 'utf8'), { self, fetch, Response, URL });
    listeners.shown = shown;
    return listeners;
}

test('manifest points to real icons and scan workflow', () => {
    const manifest = JSON.parse(fs.readFileSync(path.join(root, 'manifest.webmanifest')));
    assert.equal(manifest.start_url, '/');
    assert.equal(manifest.display, 'standalone');
    for (const icon of manifest.icons) {
        const content = fs.readFileSync(path.join(root, icon.src));
        assert.deepEqual([...content.subarray(0, 8)], [137, 80, 78, 71, 13, 10, 26, 10]);
        const [width, height] = icon.sizes.split('x').map(Number);
        assert.equal(content.readUInt32BE(16), width);
        assert.equal(content.readUInt32BE(20), height);
    }
});

test('navigation passes through online and gives a no-store offline response on failure', async () => {
    let attempts = 0;
    const request = { method: 'GET', mode: 'navigate', url: 'https://example.test/settings' };
    let result;
    const online = new Response('online', { status: 200 });
    worker(async () => { attempts++; return online; }).fetch({ request, respondWith(p) { result = p; } });
    assert.equal(await result, online);
    worker(async () => { attempts++; throw new TypeError('network'); }).fetch({ request, respondWith(p) { result = p; } });
    const offline = await result;
    assert.equal(offline.status, 503);
    assert.equal(offline.headers.get('cache-control'), 'no-store');
    assert.match(await offline.text(), /Nothing is queued or retried automatically/);
    assert.equal(attempts, 2);
});

test('worker does not intercept APIs, uploads, credentials or other origins', () => {
    let intercepted = 0;
    const w = worker(() => { throw new Error('must not fetch'); });
    for (const request of [
        { method: 'POST', mode: 'cors', url: 'https://example.test/api/upload' },
        { method: 'GET', mode: 'cors', url: 'https://example.test/api/scanners' },
        { method: 'GET', mode: 'navigate', url: 'https://identity.test/signin' }
    ]) w.fetch({ request, respondWith() { intercepted++; } });
    assert.equal(intercepted, 0);
    assert.equal(typeof w.notificationclick, 'function');
});


test('push shows server payload and suppresses duplicate event keys with the same tag', async () => {
    const shown = [];
    let existing = [];
    const w = worker(() => { throw new Error('must not fetch'); }, {
        getNotifications: async ({ tag }) => shown.filter(item => item.tag === tag && existing.some(key => key === item.data.eventKey)),
        showNotification: async (title, options) => { shown.push({ title, ...options }); }
    });
    async function push(payload, data) {
        let pending;
        w.push({ data: { json: () => payload }, waitUntil(value) { pending = value; } });
        await pending;
    }
    const payload = { title: 'Flip the stack', body: 'The front sides are ready.', tag: 'scan-abc', url: '/scan/abc', eventKey: 'abc:AwaitingFlipConfirmation' };
    await push(payload);
    assert.equal(shown.length, 1);
    assert.equal(shown[0].title, 'Flip the stack');
    assert.equal(shown[0].tag, 'scan-abc');
    assert.equal(shown[0].data.url, 'https://example.test/scan/abc');
    assert.equal(shown[0].data.eventKey, payload.eventKey);

    // Simulate a duplicate event arriving after the notification already exists.
    existing = [payload.eventKey];
    await push(payload);
    assert.equal(shown.length, 1);

    // A later timeout decision has a new event key but replaces the same session notification via tag.
    const later = { ...payload, title: 'Scan needs a decision', eventKey: 'abc:AwaitingUserDecision:2' };
    existing = [];
    await push(later);
    assert.equal(shown.length, 2);
    assert.equal(shown[1].tag, 'scan-abc');
    assert.equal(shown[1].title, 'Scan needs a decision');
});

test('push rejects cross-origin deep links and notification click focuses the scan context', async () => {
    const calls = [];
    const windowClient = {
        url: 'https://example.test/settings',
        focus: async () => { calls.push('focus'); },
        navigate: async url => { calls.push(url); }
    };
    const w = worker(() => { throw new Error('must not fetch'); }, {
        clients: { claim: async () => {}, matchAll: async () => [windowClient], openWindow: async url => { calls.push('open:' + url); } }
    });
    let pending;
    w.push({ data: { json: () => ({ title: 'Scan completed', body: 'The scan finished.', tag: 'scan-abc', url: 'https://evil.example/steal', eventKey: 'abc:Completed' }) }, waitUntil(value) { pending = value; } });
    await pending;
    assert.equal(w.shown[0].data.url, 'https://example.test/');

    const notification = { close: () => calls.push('close'), data: { url: 'https://example.test/scan/abc' } };
    w.notificationclick({ notification, waitUntil(value) { pending = value; } });
    await pending;
    assert.deepEqual(calls, ['close', 'focus', 'https://example.test/scan/abc']);
});
