// Reuse the notification worker at the same scope; never request notification permission here.
if ("serviceWorker" in navigator && window.isSecureContext) {
    window.addEventListener("load", () => {
        navigator.serviceWorker.register(new URL("scanNotificationServiceWorker.js", document.baseURI).pathname, { updateViaCache: "none" })
            .catch(() => console.warn("Document Scan Bridge offline indication is unavailable."));
        import(new URL("backgroundNotifications.js", document.baseURI).pathname)
            .then(module => module.syncOnLoad())
            .catch(() => { /* the feature is optional and may be disabled */ });
    });
}
