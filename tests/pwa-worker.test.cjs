const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

const root = path.join(__dirname, '../src/PaperlessScanBridge.Web/wwwroot');
function worker(fetch) {
    const listeners = {};
    const self = { location: new URL('https://example.test/scanNotificationServiceWorker.js'),
        addEventListener: (type, listener) => { listeners[type] = listener; },
        skipWaiting: async () => {}, clients: { claim: async () => {} }, registration: { scope: 'https://example.test/' } };
    vm.runInNewContext(fs.readFileSync(path.join(root, 'scanNotificationServiceWorker.js'), 'utf8'), { self, fetch, Response, URL });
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
