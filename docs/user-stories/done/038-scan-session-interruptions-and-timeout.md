# US-038: Scan session interruptions and timeout decisions

## User story

**As a** user working with scanned documents across browser interruptions and devices, **I want** my open scan sessions and their status to remain understandable and accessible, **so that** I do not lose track of an unfinished scan or have to repeat work unnecessarily.

## Problem description

- On a phone, switching tabs or apps briefly can work, but after the screen has been locked or the app has been in the background for several minutes, Scan Bridge can show a server-reconnection message and return to the Prepare step. The user can no longer find the scan session they were working on. This has been observed both during a scan or its timeout decision and after scanned images or PDFs had already been displayed.
- The scanner process runs on the server, while the current interactive workflow is associated with a browser connection. A failed reconnection or a new browser session can therefore leave the user uncertain whether a scan is still running, was cancelled, completed, or can be recovered. The precise cause of the reported connection loss has not been established.
- There is no general way for a user to find their open scan sessions and continue work on a different browser or device. Authenticated users need their work associated with their own profile; in anonymous mode all users share the same profile. The implications of simultaneous access to a shared session need consideration.
- When the scan timeout is reached, the user is asked to select **Continue**. The current workflow can leave the scanner process running while it waits for that decision, and a result that finishes during the wait is not processed until the user continues. The actual scanner behavior during long operations, empty feeders, failures, and interruptions needs investigation. It is not clear to the user what the timeout means or what happens if they do not respond.
- In-progress changes, scans, PDFs, metadata, document boundaries, and upload outcomes can be difficult to account for after an interruption. In particular, an uncertain upload result creates a risk of duplicate submissions if the user retries without knowing what happened.

## Acceptance criteria

- The reported cases are investigated, including a mobile screen lock or app switch lasting several minutes during a scan, at the timeout decision, and after images or PDFs are available. Findings distinguish observed behavior from assumptions and record any relevant browser, device, server, and scanner conditions.
- The experience of returning to unfinished work and identifying its current status is evaluated for the same browser and across browsers or devices, including both authenticated and anonymous profiles. The user can understand when work is unavailable, incomplete, or interrupted rather than mistaking it for a new scan.
- The timeout and **Continue** behavior is investigated and documented, including whether the scanner continues, completes, fails, or remains active while a decision is pending, and how the user learns the actual outcome.
- The evaluation addresses profile isolation, shared anonymous-profile access, concurrent actions, preservation of unfinished work, and the risk of duplicate scans or uploads. It considers server or container restarts and the limitations of recovering an interrupted physical scan.
- Any proposed behavior is testable and accessible, and includes appropriate automated coverage, operational documentation, and representative real-device and target-scanner verification. No particular technical design or timeout interaction is prescribed by this story.

## Out of scope

- Offline scanning, offline document storage, or automatic replay of scans or uploads.
- Introducing a new login provider solely for this story.

## Dependencies and related stories

- US-010 and US-026 describe the existing browser-isolated workflow and timeout notifications; their current behavior must be considered when evaluating any changes.
- US-011 and US-012 cover authenticated profiles and profile-specific configuration.
- US-019 and US-029 cover split batches and completion/reset behavior. US-029's browser-isolation wording must be reconciled with any agreed cross-device behavior.
- US-037 covers installation as a PWA; its existing restrictions on offline storage and replay remain applicable.

## Implementation and verification

- 2026-12-26: Status set to done at the user's request following initial testing. This status does not establish that every mobile lock, OIDC, physical scanner, or real Paperless upload scenario below has been tested.

- **Open scans** lists sessions for the current profile, including the shared anonymous profile. Anonymous mode is intended for a trusted single-user deployment without an identity provider; anyone who can reach the app in that mode acts as that user, including on another device. Restrict access at the network or proxy when needed. In OIDC mode other profiles cannot list, open, or act on those sessions.
- The server owns the capture; a reconnect or page reload reopens the same URL. SQLite stores ownership, capture state, the page edits, document boundaries and upload outcomes; the existing temporary storage contains the scan images and PDFs. Keep both bind mounts across container replacement. Existing in-flight work created by older versions is not imported. This replaces per-circuit ownership in US-010 and the browser part of US-029 for new sessions. Multiple browsers can view the same profile's session; overlapping commands and stale edits are rejected.
- A long-running simplex scan no longer waits for **Continue** (supersedes the decision behavior in US-026). The elapsed-time notification is opt-in and does not change the SANE process deadline. A completed or failed capture is recorded without the browser. Manual duplex still needs the operator to flip and confirm the stack. A stopped server never replays running captures or uploads. A saved duplex flip prompt can be reopened if its first-pass files still exist; check the physical stack before confirming.
- An ambiguous Paperless submission is not retried. Check Paperless manually; a returned task ID means Paperless accepted the job, not that ingestion succeeded. Completed batches no longer appear in Open scans. No automatic document deletion or distributed execution is introduced; run a single app instance per database/scanner deployment.
- Open scans can be discarded after explicit confirmation when no capture, PDF creation, upload, or other session action is active. Discard hides the session from all browsers of that profile and prevents further edits; it does not delete local files or any Paperless documents. Cancel an active scan before discarding it.
- Local, simulated verification covers background completion after a timeout, profile separation, concurrent or stale commands, persistence of edits and uncertain uploads after restart. Before rollout, repeat on the target mobile browser and real scanner: lock the phone for several minutes during capture, during a long-scan warning and after review/PDF; use a second browser in anonymous mode and two distinct profiles in OIDC mode. Verify empty feeder/failure, both duplex passes, no duplicate Paperless requests, notification behavior, and container replacement with both mounts retained. The original disconnect cause is not confirmed.
