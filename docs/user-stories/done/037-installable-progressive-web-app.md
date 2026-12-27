# US-037: Installable Progressive Web App

## User story

**As a** frequent Scan Bridge user, **I want** to install Scan Bridge from my browser and launch it from my home screen or desktop, **so that** I can open the scan workflow without finding a browser tab or bookmark.

## Acceptance criteria

Implementation note (2026-12-27): marked done at the user's request following their successful PWA test. The manifest and icons use the existing notification worker, which provides a network-only navigation fallback and does not cache application data. Automated worker checks and an isolated Chromium online/offline/recovery smoke test passed; the user reported that the deployed PWA worked. The specific browser/version and scope of their test were not recorded. Full authenticated workflow, scanner hardware, and representative mobile/desktop browser and installation verification remain open and are not implied by the done status.

- Scan Bridge is installable on documented, supported mobile and desktop browsers over HTTPS. Installation shows a recognizable name and icon and launches the scan workflow in a standalone window where supported. The regular website remains usable without installation.
- The installed app respects the existing sign-in, sign-out, profile isolation, and access controls. Scanner actions, document access, and Paperless uploads still require a live connection to the server.
- When the server is unreachable, users receive a clear offline or reconnect indication. Restoring connectivity allows normal use without reinstalling or automatically replaying scanner actions or uploads.
- Browser-managed offline storage does not cache credentials, authentication responses, profile data, scanner API responses, scans, or PDFs. Any service worker coexists with existing notification behavior and does not leave users stuck on old app versions after an update.
- Deployment documentation explains HTTPS, installation and removal on supported browsers, and offline limitations. Verification covers installation, launch, connectivity loss and recovery, and a normal authenticated scan workflow on representative mobile and desktop browsers.

## Out of scope

- Native app-store distribution, offline scanning or document storage, and queued or background uploads.
- Replacing the server-side scan workflow or authentication model.

## Dependencies

- US-010 for browser notifications
- US-011 for authenticated profiles
- US-013 for the mobile-first workflow shell
