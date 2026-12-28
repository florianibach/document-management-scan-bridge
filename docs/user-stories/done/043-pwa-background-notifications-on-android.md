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

## Implementation status (2026-12-28)

- Optional server-originated Web Push is implemented behind `BACKGROUND_NOTIFICATIONS_ENABLED` (default `false`). VAPID keys come from environment variables or a generated persistent key file under the data directory. SQLite stores profile-owned subscriptions and per-event deduplication rows through a versioned EF migration; logout, profile changes, disabled-feature startup, invalid push responses and user removal clean up associations.
- Server-side scan workflow state changes dispatch generic, secret-free notifications for timeout decisions, duplex flip requests, pass-count mismatches, completion, failure and cancellation without requiring an open browser. The service worker shows them while the installed PWA is closed, focuses/navigates to the same-origin scan context on click and deduplicates the same event key across push and in-tab paths.
- Settings provides explicit opt-in, permission/error states, subscribed-device list with local times, delivery-failure warnings and disable/remove controls. Automated coverage includes protocol encryption/VAPID signature tests, dispatcher deduplication and continuation, invalid-subscription cleanup, profile isolation, closed-page server delivery, key file persistence/permissions, request construction/status mapping, logout cleanup, component states and JavaScript client/worker behavior.
- Manual verification on a representative Android device (installed PWA closed, backgrounded, screen locked, permission revocation and reinstall) and deployment-specific HTTPS/VAPID configuration validation remain open; the feature stays optional and this story is not marked done until those checks are recorded.
## Completion evidence (2026-12-28)

- Status set to done at the user's request after the user reported both story tests as successful. The exact Android device, browser version, OS battery settings and manual test timing were not recorded by the agent; this done status relies on the user's confirmation.
- Automated evidence: protocol encryption/VAPID signature tests, dispatcher deduplication and timeout-continuation tests, invalid-subscription cleanup, profile isolation, closed-page server delivery, VAPID key persistence/permissions, request construction/status mapping, logout cleanup, component permission/denied/unsupported/removal states and JavaScript client/worker behavior. The full suite passed with 201 .NET tests across unit/integration/component projects plus 17 Node tests, and repository validation passed.
- Deployment documentation covers `BACKGROUND_NOTIFICATIONS_ENABLED` (default `false`), `BACKGROUND_NOTIFICATIONS_VAPID_SUBJECT`, optional VAPID key variables or generated `./app/data/background-notifications-vapid.json` (mode `0600`), HTTPS requirements, backup/rotation implications, Android Chrome/Edge support scope and the separate in-tab notification behavior. The dev instance was additionally verified with runtime manifest/page titles and notification status endpoints; no live push delivery was triggered by the agent.
