# US-041: Display timestamps in the browser's local time zone

## User story

**As a** Scan Bridge user, **I want** dates and times shown in my browser's local time zone, **so that** timestamps match my device rather than the server's time zone or UTC.

## Problem

The user reported that the time shown for an open scan did not match their browser/device time. The screenshot shows an **Open scans** card displaying `12/27/2026 00:11` while the device clock shows `1:11`. These values illustrate the reported mismatch; the screenshot alone does not establish that the scan was created at the exact moment shown by the device clock.

The server-rendered `Home.razor` currently uses `ToLocalTime()` for open-scan creation times and last scanner validation. In this server-side application that uses the server's local time zone, not necessarily the browser's. The discard button's accessible label also contains the open-scan time.

## Acceptance criteria

- Audit user-visible timestamps across the application, including open scans, scanner validation and accessible labels. Display actual instants in the viewing browser's configured time zone rather than the container/server time zone. The same instant must be correct for two browsers in different time zones.
- Use the browser's locale for readable date/time formatting, including 12- or 24-hour conventions where supported. Account for daylight-saving transitions, date changes, historical offsets and non-whole-hour time zones; do not hard-code an offset or infer it from server settings.
- Preserve the underlying instant, existing UTC/offset-aware storage, ordering, API values and audit records. Do not shift date-only values such as a document date, which are not instants. Do not change server-side scheduling or timeout durations.
- Handle server-side prerendering and unavailable or delayed browser interop safely: show a clearly identified UTC fallback or a loading placeholder until browser-local formatting is available, not an incorrectly labeled server-local time. Accessible names and visible labels must remain consistent.
- Formatting applies in both the regular browser and installed PWA. Reconnection or page reload must not trigger scanner operations or uploads. Define and document how a browser time-zone or locale change becomes visible.
- Add automated coverage for different client and server time zones, a daylight-saving boundary, a non-whole-hour offset, day rollover, date-only values and fallback behavior. Verify visible and accessible open-scan timestamps and last scanner validation, including after reload and for two browser time zones.
- Document any browser limitations and manually verify on a representative mobile browser/PWA and desktop browser. Do not expose scanner identifiers, document data or user information in diagnostics.

## Out of scope

- Changing the configured system/server time zone or migrating stored timestamps.
- Automatic scan or upload retries and offline document storage.

## Related stories

- US-017: settings, status and diagnostics.
- US-037: installed PWA.
- US-038: resumable scan sessions and the open-scans list.

## Implementation status (2026-12-28)

- `browserTime.js` formats instants with the browser's `Intl.DateTimeFormat` and locale/time-zone defaults; date-only values use a UTC calendar-date path so they never shift. `LocalTime.razor` renders a clearly labelled UTC fallback until browser interop returns and re-formats when its value changes.
- Open-scan headings, the discard button's accessible text and scanner `Last validated` use the component; stored UTC/offset-aware values, ordering and API responses are unchanged. Reload/reopen applies a changed browser time zone or locale.
- Node tests cover two browser time zones/locales, DST, non-whole-hour offsets, day rollover, historical offsets, date-only values and invalid input. Component tests cover UTC fallback, visible/accessible consistency, reload and parameter coverage. Representative Android/PWA and desktop browser manual verification remains open.
## Completion evidence (2026-12-28)

- Status set to done at the user's request after the user reported both story tests as successful. The exact device, browser versions and test script were not recorded by the agent; this done status relies on the user's confirmation.
- Automated evidence: Node tests cover two browser time zones/locales, DST, non-whole-hour offsets, day rollover, historical offsets, date-only values and invalid input; component tests cover UTC fallback, visible/accessible consistency, open-scan timestamps, scanner validation and reload. The full suite passed with 201 .NET tests across unit/integration/component projects plus 17 Node tests, and repository validation passed.
- Documented browser limitations remain: time-zone/locale changes become visible after reload or PWA relaunch, and browsers without `Intl.DateTimeFormat` keep the labelled UTC fallback. Stored instants and server scheduling were unchanged.
