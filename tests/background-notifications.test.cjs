const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const source = fs.readFileSync(path.join(__dirname, '../src/PaperlessScanBridge.Web/wwwroot/backgroundNotifications.js'), 'utf8');
const modulePromise = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));
const keyBytes = Buffer.from([1, 2, 3]);
const publicKey = keyBytes.toString('base64url');

function jsonResponse(status, body) {
    return { ok: status >= 200 && status < 300, status, json: async () => body };
}

function setup(options = {}) {
    let subscriptionActive = options.subscriptionActive ?? false;
    const state = {
        fetches: [], permission: options.permission ?? "default", permissionRequests: 0,
        subscribeCalls: [], unsubscribeCalls: 0, registerCalls: 0, storage: new Map(),
        serverStatus: {
            enabled: true, available: true, publicKey, profileToken: "profile-token", subscriptions: [],
            ...(options.serverStatus ?? {})
        },
        secure: options.secure ?? true,
        pushSupported: options.pushSupported ?? true
    };
    if (options.stored) state.storage.set("paperless-scan-bridge.backgroundNotifications.v1", JSON.stringify(options.stored));

    function makeSubscription() {
        return {
            endpoint: "https://push.example.test/device",
            options: { applicationServerKey: keyBytes.buffer.slice(0) },
            toJSON() { return { endpoint: this.endpoint, keys: { p256dh: "p256dh-value", auth: "auth-value" } }; },
            unsubscribe: async () => { state.unsubscribeCalls++; subscriptionActive = false; return true; }
        };
    }
    let subscription = subscriptionActive ? makeSubscription() : null;
    const registration = {
        pushManager: {
            getSubscription: async () => subscription,
            subscribe: async subscribeOptions => {
                state.subscribeCalls.push(subscribeOptions);
                subscriptionActive = true;
                subscription = makeSubscription();
                return subscription;
            }
        }
    };

    globalThis.window = {
        isSecureContext: state.secure,
        PushManager: state.pushSupported ? function PushManager() {} : undefined,
        Notification: undefined
    };
    if (!state.pushSupported) delete globalThis.window.PushManager;
    function NotificationMock() {}
    NotificationMock.permission = state.permission;
    NotificationMock.requestPermission = async () => {
        state.permissionRequests++;
        if (options.permissionAfterRequest) {
            NotificationMock.permission = options.permissionAfterRequest;
            state.permission = options.permissionAfterRequest;
        }
        return NotificationMock.permission;
    };
    globalThis.Notification = NotificationMock;
    globalThis.window.Notification = NotificationMock;
    Object.defineProperty(globalThis, "navigator", {
        configurable: true,
        value: {
            userAgent: "Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36",
            serviceWorker: {
                register: async () => { state.registerCalls++; return registration; },
                ready: Promise.resolve(registration),
                getRegistration: async () => registration
            }
        }
    });
    globalThis.document = { baseURI: "https://scan.example.test/" };
    globalThis.localStorage = {
        getItem: key => state.storage.has(key) ? state.storage.get(key) : null,
        setItem: (key, value) => state.storage.set(key, String(value)),
        removeItem: key => state.storage.delete(key)
    };
    globalThis.atob = value => Buffer.from(value, "base64").toString("binary");
    globalThis.fetch = async (input, init = {}) => {
        const url = typeof input === "string" ? input : input.url;
        const method = init.method ?? "GET";
        const body = init.body ? JSON.parse(init.body) : null;
        state.fetches.push({ url, method, body });
        if (method === "GET" && url.endsWith("/api/background-notifications/status"))
            return jsonResponse(200, state.serverStatus);
        if (method === "POST" && url.endsWith("/api/background-notifications/subscriptions")) {
            state.serverStatus.subscriptions = [{ id: "sub-1", label: body.deviceLabel, createdAt: "2026-12-27T00:11:00Z", lastDeliveryFailed: false }];
            return jsonResponse(200, { subscription: state.serverStatus.subscriptions[0] });
        }
        if (method === "POST" && url.endsWith("/api/background-notifications/forget-device")) return jsonResponse(204, null);
        if (method === "DELETE" && url.includes("/api/background-notifications/subscriptions/")) {
            state.serverStatus.subscriptions = [];
            return jsonResponse(204, null);
        }
        throw new Error(`Unexpected request ${method} ${url}`);
    };
    return state;
}

test('getState reports unsupported and denied states without requesting permission', async () => {
    const { getState } = await modulePromise;
    setup({ secure: false });
    let state = JSON.parse(await getState());
    assert.equal(state.supported, false);
    assert.equal(state.supportReason, "insecure");

    const environment = setup({ permission: "denied" });
    state = JSON.parse(await getState());
    assert.equal(state.supported, true);
    assert.equal(state.permission, "denied");
    assert.equal(environment.permissionRequests, 0);
});

test('enable requests permission only on explicit action and creates a device subscription', async () => {
    const { enable } = await modulePromise;
    const environment = setup({ permission: "default", permissionAfterRequest: "granted", subscriptionActive: false });
    const result = JSON.parse(await enable());
    assert.equal(result.error, null);
    assert.equal(result.state.subscribed, true);
    assert.equal(result.state.currentSubscriptionId, "sub-1");
    assert.equal(environment.permissionRequests, 1);
    assert.equal(environment.subscribeCalls.length, 1);
    assert.equal(Buffer.from(environment.subscribeCalls[0].applicationServerKey).toString("base64url"), publicKey);
    const posted = environment.fetches.find(request => request.method === "POST" && request.url.endsWith("/subscriptions"));
    assert.equal(posted.body.endpoint, "https://push.example.test/device");
    assert.deepEqual(posted.body.keys, { p256dh: "p256dh-value", auth: "auth-value" });
    assert.match(posted.body.deviceLabel, /Android Chrome/);
    assert.deepEqual(JSON.parse(environment.storage.get("paperless-scan-bridge.backgroundNotifications.v1")), { profileToken: "profile-token", subscriptionId: "sub-1" });
});

test('enable with denied permission does not create or store a subscription', async () => {
    const { enable } = await modulePromise;
    const environment = setup({ permission: "default", permissionAfterRequest: "denied", subscriptionActive: false });
    const result = JSON.parse(await enable());
    assert.equal(result.error, "permission-denied");
    assert.equal(result.state.subscribed, false);
    assert.equal(environment.subscribeCalls.length, 0);
    assert.equal(environment.storage.size, 0);
});

test('disable removes the server association for this browser and unsubscribes', async () => {
    const { disable } = await modulePromise;
    const environment = setup({
        permission: "granted", subscriptionActive: true,
        stored: { profileToken: "profile-token", subscriptionId: "sub-1" },
        serverStatus: { subscriptions: [{ id: "sub-1", label: "Android Chrome", createdAt: "2026-12-27T00:11:00Z", lastDeliveryFailed: false }] }
    });
    const result = JSON.parse(await disable());
    assert.equal(result.error, null);
    const forget = environment.fetches.find(request => request.url.endsWith("/forget-device"));
    assert.equal(forget.body.endpoint, "https://push.example.test/device");
    assert.equal(forget.body.profileToken, "profile-token");
    assert.equal(environment.unsubscribeCalls, 1);
    assert.equal(environment.storage.size, 0);
    assert.equal(result.state.subscribed, false);
});

test('profile change removes the previous profile subscription association on page load', async () => {
    const { syncOnLoad } = await modulePromise;
    const environment = setup({
        permission: "granted", subscriptionActive: true,
        stored: { profileToken: "old-profile-token", subscriptionId: "old-sub" },
        serverStatus: { profileToken: "new-profile-token", subscriptions: [] }
    });
    await syncOnLoad();
    const forget = environment.fetches.find(request => request.url.endsWith("/forget-device"));
    assert.equal(forget.method, "POST");
    assert.equal(forget.body.profileToken, "old-profile-token");
    assert.equal(forget.body.endpoint, "https://push.example.test/device");
    assert.equal(environment.unsubscribeCalls, 1);
    assert.equal(environment.storage.size, 0);
});

test('a subscription removed on the server is cleaned up in the browser without exposing secrets in state', async () => {
    const { syncOnLoad, getState, removeSubscription } = await modulePromise;
    let environment = setup({
        permission: "granted", subscriptionActive: true,
        stored: { profileToken: "profile-token", subscriptionId: "missing" },
        serverStatus: { subscriptions: [] }
    });
    await syncOnLoad();
    assert.equal(environment.unsubscribeCalls, 1);
    assert.equal(environment.storage.size, 0);

    environment = setup({
        permission: "granted", subscriptionActive: true,
        stored: { profileToken: "profile-token", subscriptionId: "sub-1" },
        serverStatus: { subscriptions: [{ id: "sub-1", label: "Android Chrome", createdAt: "2026-12-27T00:11:00Z", lastDeliveryFailed: true }] }
    });
    const stateJson = await getState();
    assert.doesNotMatch(stateJson, /p256dh-value|auth-value|push\.example\.test/);
    const state = JSON.parse(stateJson);
    assert.equal(state.subscriptions[0].lastDeliveryFailed, true);
    const result = JSON.parse(await removeSubscription("sub-1"));
    assert.equal(result.error, null);
    assert.ok(environment.fetches.some(request => request.method === "DELETE" && request.url.endsWith("/subscriptions/sub-1")));
    assert.equal(environment.unsubscribeCalls, 1);
    assert.equal(environment.storage.size, 0);
    assert.equal(result.state.subscriptions.length, 0);
});
