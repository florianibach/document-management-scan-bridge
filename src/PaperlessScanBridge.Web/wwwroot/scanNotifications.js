const enabledKey = "paperless-scan-bridge.notifications.enabled";
const deliveredPrefix = "paperless-scan-bridge.notifications.delivered.";
let registrationPromise;

function serviceWorkerUrl() {
    return new URL("scanNotificationServiceWorker.js", document.baseURI).pathname;
}

function notificationTag(eventKey) {
    const session = eventKey.split(":", 1)[0];
    return session ? `scan-${session}` : eventKey;
}

async function ensureServiceWorker() {
    if (!("serviceWorker" in navigator)) return null;
    registrationPromise ??= navigator.serviceWorker.register(serviceWorkerUrl(), { updateViaCache: "none" }).catch(error => {
        console.warn("Notification service worker could not be registered; using the browser fallback.", error);
        return null;
    });
    return registrationPromise;
}

export function getState() {
    if (!("Notification" in window)) return "unsupported";
    if (Notification.permission === "denied") return "denied";
    if (Notification.permission === "granted" && sessionStorage.getItem(enabledKey) === "true") return "enabled";
    return "disabled";
}

export async function enable() {
    if (!("Notification" in window)) return "unsupported";
    const permission = Notification.permission === "default"
        ? await Notification.requestPermission()
        : Notification.permission;
    const enabled = permission === "granted";
    sessionStorage.setItem(enabledKey, enabled ? "true" : "false");
    if (enabled) await ensureServiceWorker();
    return enabled ? "enabled" : permission === "denied" ? "denied" : "disabled";
}

export function disable() {
    sessionStorage.setItem(enabledKey, "false");
    return getState();
}

async function alreadyShown(registration, tag, eventKey) {
    if (!registration?.getNotifications) return false;
    try {
        const notifications = await registration.getNotifications({ tag });
        return notifications.some(notification => notification.data?.eventKey === eventKey);
    } catch {
        return false;
    }
}

export async function show(title, message, eventKey) {
    if (getState() !== "enabled") return false;
    const deliveredKey = `${deliveredPrefix}${eventKey}`;
    if (sessionStorage.getItem(deliveredKey) === "true") return false;
    const tag = notificationTag(eventKey);
    const options = { body: message, tag, data: { url: document.baseURI, eventKey } };
    try {
        const registration = await ensureServiceWorker();
        if (registration && await alreadyShown(registration, tag, eventKey)) {
            sessionStorage.setItem(deliveredKey, "true");
            return false;
        }
        if (registration) await registration.showNotification(title, options);
        else {
            const notification = new Notification(title, options);
            notification.onclick = () => { window.focus(); notification.close(); };
        }
        sessionStorage.setItem(deliveredKey, "true");
        return true;
    } catch (error) {
        console.warn("Browser notification could not be delivered.", error);
        return false;
    }
}
