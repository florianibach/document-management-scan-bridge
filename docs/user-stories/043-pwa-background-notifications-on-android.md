# US-043: PWA notifications on Android while the app is closed

## User story

**As a** Scan Bridge user who installs the PWA on Android, **I want** scan notifications to arrive even when the app is closed or in the background, **so that** I can return to a timeout decision, flip request or finished scan without keeping the app open.

## Problem

The user reported on 2026-12-27 that notifications in the installed Android PWA currently work only while the app is open. US-010, US-026 and US-037 deliver notifications from the open Blazor page through the shared service worker; neither the app nor the server currently sends a notification when the page or PWA is closed. On Android, the app being in the background or closed is a normal state during a longer scan, so the existing notifications do not reach the user when they are most useful.

## Acceptance criteria

- On a supported Android browser with Scan Bridge installed as a PWA, notifications for the events that need user attention (scan timeout decision, duplex fronts ready to flip, unequal pass counts, scan completed or failed) are delivered when the PWA is closed or in the background, as far as the browser and operating system allow. A notification for a closed PWA must not require an open Scan Bridge tab.
- Background delivery is explicitly opt-in. Enabling it asks for browser permission and creates a device subscription only after a user action; users can see which device/browser is subscribed and disable or remove it. Logout, profile change or disabling the feature must remove the association so another profile or user on the same browser does not receive the previous user's notifications.
- Delivery survives ordinary Blazor reconnects, PWA relaunches and duplicate state events without sending the same notification twice. A later timeout interval after choosing to keep waiting may notify again, as in US-026.
- Notification text contains only the minimum needed to explain the event. It must not include document content, filenames, Paperless metadata, API tokens, scanner identifiers, provider tokens or other sensitive data. Clicking a notification opens or focuses the existing Scan Bridge scan context; if authentication is required, normal sign-in is still enforced.
- Notifications never start, repeat or approve a scan, PDF creation or upload. Timeout cancellation, completion or a new scan invalidates the old notification decision; retrying or continuing remains an explicit action in the application.
- Expired, revoked or invalid push subscriptions are handled without breaking the scan workflow. Unsupported browsers, denied permissions and delivery failures show a clear state in the app and leave the in-app timeout and duplex controls usable.
- Notifications stay isolated to the affected profile, browser/device subscription and scan workflow. A test or diagnostic path must not expose subscription secrets, credentials or document data.
- Deployment documentation covers the required configuration, any new secrets or keys, backup/rotation implications, HTTPS requirements and the supported Android browser versions. The feature remains optional and does not force background notifications on deployments that do not configure it.
- Automated tests cover opt-in, denied and unsupported permission, subscription creation and removal, duplicate event suppression, timeout continuation, cancellation/completion invalidation, profile isolation, closed-page delivery through the server path, invalid subscription cleanup and deep-link focus. Manual verification on a representative Android device covers the installed PWA closed, backgrounded and with the screen locked, including permission revocation and reinstall.

## Out of scope

- Native Android or iOS apps, app-store distribution and background scanning or uploads.
- Extending background notification delivery to other platforms before the Android PWA behavior is verified; other platforms keep the existing in-app/open-page notifications until separately tested.
- Replacing the existing in-tab notification behavior or adding document content to notifications.
- Automatic approval, continuation, retry or cancellation of a scan or upload from a notification.

## Related stories

- US-010: browser notifications and isolation.
- US-026: notify users about scan timeout decisions.
- US-037: installable Progressive Web App.
- US-038: resumable scan sessions and the open-scans list.
