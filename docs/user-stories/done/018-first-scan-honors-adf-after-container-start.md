# US-018: First scan honors ADF after container start

## User story

**As a** user starting Scan Bridge after a container restart, **I want** the first scan to use the selected ADF source, **so that** pages are not unexpectedly scanned from the flatbed.

## Acceptance criteria

- When ADF is the selected and displayed source, the first scan after container startup passes that ADF source to the scanner backend instead of falling back to the flatbed.
- The source shown in the initial UI state is the source used by the scan request without requiring the user to change and reselect it.
- The regression is covered for simplex scanning and investigated for manual duplex scanning; if duplex is affected, the same fix and regression coverage apply, and if it is not affected, the verification evidence records why.
- Restart-focused automated coverage reproduces the initial-state path rather than relying on state left by an earlier scan.
- Existing source validation still blocks unavailable or stale ADF selections instead of silently substituting a different source.
- Verification on the target scanner records the container restart, displayed source, scan mode, backend source, and whether paper was acquired from the feeder.

## Out of scope

- Adding automatic duplex support or new scanner backends.
- Choosing ADF automatically when the user selected the flatbed.

## Dependencies

- US-003
- US-004

## Verification

- 2026-12-26: The user initially reported that flatbed capture might still occur with a sleeping device or after a container restart. After a further restart and test, the user reports that the restart fix appears to work and suspects the remaining issue occurs when the scanner sleeps. The physical source and exact cause were not independently observed by the agent. Sleep behavior remains open under US-033 and US-039.
- Status set to done at the user's request. The specific hardware evidence for every combination in the criteria, including simplex and manual duplex, is not recorded; the target-device results should not be inferred beyond the user's report.

- `HomePageTests` exercises a freshly rendered page with persisted defaults, without a source change event. It checks the exact saved ADF source in both scan modes and an explicitly saved flatbed for simplex. A separate refresh test removes the ADF from the capabilities and verifies that capture stays blocked until a replacement is explicitly chosen.
- `SaneSimplexScannerAdapterTests` and `SaneSimplexScannerAdapterIntegrationTests` verify that stale ADF sources prevent capture and that the first process invocation for capture receives the exact ADF value, including spaces, even when the reported backend default is the flatbed. Manual duplex uses the same adapter for both passes.
- Detailed target-hardware acceptance evidence remains incomplete: record scanner model/firmware, displayed source before any interaction, mode, backend source argument and physical paper path for cold-start simplex and manual duplex, and verify an unavailable ADF never triggers flatbed capture. Do not retain scan contents or private device identifiers in the verification record.
