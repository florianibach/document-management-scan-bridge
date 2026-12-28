const storageKey = "paperless-scan-bridge.backgroundNotifications.v1";
const serviceWorkerPath = "scanNotificationServiceWorker.js";

function apiPath(path) {
    return new URL(path, document.baseURI).pathname;
}

function readStored() {
    try {
        const raw = localStorage.getItem(storageKey);
        const value = raw ? JSON.parse(raw) : null;
        return value && typeof value.profileToken === "string" && typeof value.subscriptionId === "string" ? value : null;
    } catch {
        return null;
    }
}

function clearStored() {
    try { localStorage.removeItem(storageKey); } catch { /* storage can be unavailable */ }
}

function base64UrlToBytes(value) {
    const base64 = value.replace(/-/g, "+").replace(/_/g, "/") + "=".repeat((4 - value.length % 4) % 4);
    const binary = atob(base64);
    const bytes = new Uint8Array(binary.length);
    for (let index = 0; index < binary.length; index++) bytes[index] = binary.charCodeAt(index);
    return bytes;
}

function keyMatches(subscription, expected) {
    const current = subscription.options?.applicationServerKey;
    if (!current) return false;
    const bytes = new Uint8Array(current);
    if (bytes.length !== expected.length) return false;
    return bytes.every((value, index) => value === expected[index]);
}

function supportReason() {
    if (!window.isSecureContext) return "insecure";
    if (!("serviceWorker" in navigator) || !("PushManager" in window) || !("Notification" in window)) return "unsupported";
    return null;
}

function deviceLabel() {
    const userAgent = navigator.userAgent || "";
    const platform = /Android/i.test(userAgent) ? "Android"
        : /iPhone|iPad|iPod/i.test(userAgent) ? "iOS"
        : /Windows/i.test(userAgent) ? "Windows"
        : /Mac OS X|Macintosh/i.test(userAgent) ? "macOS"
        : /Linux/i.test(userAgent) ? "Linux" : "Unknown platform";
    const browser = /Edg\//.test(userAgent) ? "Edge"
        : /Firefox\//.test(userAgent) ? "Firefox"
        : /Chrome\//.test(userAgent) ? "Chrome"
        : /Safari\//.test(userAgent) ? "Safari" : "Unknown browser";
    return `${platform} ${browser}`;
}

async function fetchStatus() {
    const response = await fetch(apiPath("api/background-notifications/status"), {
        cache: "no-store", credentials: "same-origin", headers: { Accept: "application/json" }
    });
    if (!response.ok) throw new Error(`status-${response.status}`);
    return await response.json();
}

async function ensureRegistration() {
    await navigator.serviceWorker.register(apiPath(serviceWorkerPath), { updateViaCache: "none" });
    return await navigator.serviceWorker.ready;
}

async function existingRegistration() {
    if (!("serviceWorker" in navigator)) return null;
    try { return await navigator.serviceWorker.getRegistration(); } catch { return null; }
}

async function existingSubscription(registration) {
    if (!registration?.pushManager) return null;
    try { return await registration.pushManager.getSubscription(); } catch { return null; }
}

async function syncStoredWithServer(server) {
    const stored = readStored();
    if (!stored || !server || typeof server.profileToken !== "string") return;
    if (stored.profileToken !== server.profileToken) {
        const subscription = await existingSubscription(await existingRegistration());
        if (subscription) {
            try {
                await fetch(apiPath("api/background-notifications/forget-device"), {
                    method: "POST", credentials: "same-origin", headers: { "Content-Type": "application/json" },
                    body: JSON.stringify({ endpoint: subscription.endpoint, profileToken: stored.profileToken })
                });
            } catch { /* best effort cleanup */ }
            try { await subscription.unsubscribe(); } catch { /* best effort cleanup */ }
        }
        clearStored();
        return;
    }
    const subscriptions = Array.isArray(server.subscriptions) ? server.subscriptions : [];
    if (!subscriptions.some(item => item.id === stored.subscriptionId)) {
        const subscription = await existingSubscription(await existingRegistration());
        if (subscription) { try { await subscription.unsubscribe(); } catch { /* best effort cleanup */ } }
        clearStored();
    }
}

async function collectState(error = null) {
    const support = supportReason();
    let server = null;
    let serverError = null;
    try { server = await fetchStatus(); }
    catch (failure) { serverError = failure instanceof Error ? failure.message : "server-unreachable"; }
    if (server) await syncStoredWithServer(server);
    const stored = readStored();
    const subscriptions = Array.isArray(server?.subscriptions) ? server.subscriptions : [];
    const current = stored && server && stored.profileToken === server.profileToken
        ? subscriptions.find(item => item.id === stored.subscriptionId) ?? null : null;
    return {
        supported: support === null,
        supportReason: support,
        permission: "Notification" in window ? Notification.permission : "unsupported",
        serverReachable: server !== null,
        serverError,
        enabledOnServer: !!server?.enabled,
        available: !!server?.available && !!server?.publicKey,
        profileToken: server?.profileToken ?? null,
        subscriptions,
        subscribed: !!current,
        currentSubscriptionId: current?.id ?? null,
        error
    };
}

function result(state, error = null) {
    return JSON.stringify({ state, error });
}

export async function getState() {
    return JSON.stringify(await collectState());
}

export async function enable() {
    const support = supportReason();
    if (support) return result(await collectState(), support === "insecure" ? "insecure-context" : "unsupported");
    let server;
    try { server = await fetchStatus(); }
    catch { return result(await collectState("server-unreachable"), "server-unreachable"); }
    if (!server.available || !server.publicKey) return result(await collectState("not-configured"), "not-configured");

    const permission = Notification.permission === "default" ? await Notification.requestPermission() : Notification.permission;
    if (permission !== "granted")
        return result(await collectState(), permission === "denied" ? "permission-denied" : "permission-not-granted");

    let subscription = null;
    try {
        const registration = await ensureRegistration();
        const applicationServerKey = base64UrlToBytes(server.publicKey);
        subscription = await registration.pushManager.getSubscription();
        if (subscription && !keyMatches(subscription, applicationServerKey)) {
            await subscription.unsubscribe();
            subscription = null;
        }
        subscription ??= await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey });
        const raw = subscription.toJSON();
        const response = await fetch(apiPath("api/background-notifications/subscriptions"), {
            method: "POST", credentials: "same-origin", headers: { "Content-Type": "application/json", Accept: "application/json" },
            body: JSON.stringify({
                endpoint: subscription.endpoint,
                keys: { p256dh: raw.keys?.p256dh ?? "", auth: raw.keys?.auth ?? "" },
                deviceLabel: deviceLabel()
            })
        });
        if (!response.ok) {
            let message = "subscription-rejected";
            try { const body = await response.json(); if (body?.error) message = body.error; } catch { /* use generic message */ }
            try { await subscription.unsubscribe(); } catch { /* best effort */ }
            return result(await collectState(), message);
        }
        const saved = await response.json();
        const id = saved?.subscription?.id;
        if (!id) {
            try { await subscription.unsubscribe(); } catch { /* best effort */ }
            return result(await collectState(), "subscription-rejected");
        }
        try { localStorage.setItem(storageKey, JSON.stringify({ profileToken: server.profileToken, subscriptionId: id })); }
        catch { return result(await collectState(), "storage-unavailable"); }
        return result(await collectState(), null);
    } catch {
        if (subscription) { try { await subscription.unsubscribe(); } catch { /* best effort */ } }
        return result(await collectState(), "enable-failed");
    }
}

export async function disable() {
    const stored = readStored();
    let serverToken = stored?.profileToken ?? null;
    try { serverToken = (await fetchStatus()).profileToken; } catch { /* use stored token if offline */ }
    const subscription = await existingSubscription(await existingRegistration());
    if (subscription) {
        if (serverToken) {
            try {
                await fetch(apiPath("api/background-notifications/forget-device"), {
                    method: "POST", credentials: "same-origin", headers: { "Content-Type": "application/json" },
                    body: JSON.stringify({ endpoint: subscription.endpoint, profileToken: serverToken })
                });
            } catch { /* best effort cleanup */ }
        }
        try { await subscription.unsubscribe(); } catch { /* best effort cleanup */ }
    }
    if (stored?.subscriptionId) {
        try {
            await fetch(apiPath(`api/background-notifications/subscriptions/${encodeURIComponent(stored.subscriptionId)}`),
                { method: "DELETE", credentials: "same-origin" });
        } catch { /* best effort cleanup */ }
    }
    clearStored();
    return result(await collectState(), null);
}

export async function removeSubscription(id) {
    const stored = readStored();
    let removed = false;
    try {
        const response = await fetch(apiPath(`api/background-notifications/subscriptions/${encodeURIComponent(id)}`),
            { method: "DELETE", credentials: "same-origin" });
        removed = response.ok || response.status === 404;
    } catch { /* state refresh below reports the current view */ }
    if (stored?.subscriptionId === id) {
        const subscription = await existingSubscription(await existingRegistration());
        if (subscription) { try { await subscription.unsubscribe(); } catch { /* best effort cleanup */ } }
        clearStored();
    }
    return result(await collectState(), removed ? null : "remove-failed");
}

export async function syncOnLoad() {
    try {
        const server = await fetchStatus();
        await syncStoredWithServer(server);
    } catch { /* signed-out, offline or feature disabled */ }
}
