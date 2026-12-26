# US-039: Configurable scanner wake-up and sleep investigation

## User story

**As a** user scanning from a device that may enter sleep mode, **I want** to know whether Scan Bridge can wake or prepare my selected scanner and configure that behavior, **so that** my first scan uses the source I selected without unnecessary wake-up attempts.

## Problem description

- The user initially reported an apparent flatbed scan when the printer/scanner was sleeping or after the container restarted. After a further restart and test, the user reports that the restart fix appears to work and suspects the remaining issue is limited to scanner sleep. The actual acquisition source and cause have not been independently confirmed.
- US-018 addresses source selection on the first scan after container startup. US-033 separately proposes readiness and wake handling before scans, but currently does not offer a user-configurable choice. A wake attempt is not evidence that the ADF will be honored.
- Scanner and printer models differ: a standardized or backend-supported readiness probe may wake some devices, whereas an explicit wake command may be unsupported, require device-specific configuration, or have side effects. Do not assume Wake-on-LAN, SNMP, an eSCL request, or a particular vendor command is universally supported.

## Acceptance criteria

Implementation note: the saved-scanner setting defaults to off and issues an optional bounded eSCL ScannerCapabilities request when enabled. eSCL capability querying is already used to validate saved endpoints, but its power-management effect is device-specific and unknown; a successful response is not evidence that the unit woke or selected the ADF. No WoL, SNMP or vendor command is sent. Nonmatching/ambiguous SANE device IDs do not trigger a request. Failure continues to the usual source verification and acquisition path; source verification failure blocks capture. Target HP Color Laser MFP 178/179 firmware, sleep behavior, and physical paper path remain unverified. Hardware matrix and full acceptance remain open.

- Investigate and document which wake/readiness methods can be safely discovered or verified for supported scanner protocols and backends, including the target HP Color Laser MFP 178/179 where available. Record model, firmware, network/backend and method; explicitly distinguish supported, unsupported and unknown capabilities. Do not send undocumented or destructive commands merely to probe support.
- Provide a clearly labeled, persisted setting to enable or disable wake/readiness handling for the selected scanner, with a documented safe default. Explain unsupported or unknown support, and allow ordinary scanning when wake is disabled or unsupported. Changes must not expose credentials or affect other scanners unexpectedly.
- When enabled and supported, perform the bounded readiness/wake phase before page acquisition, show meaningful status, and respect cancellation and timeout. Handle failures without silently changing the selected source or initiating duplicate captures. Document whether normal scanning continues or is blocked on an unconfirmed wake and why.
- Investigate the reported ADF/flatbed behavior separately for an awake versus sleeping device, and before versus after a container restart. Record the displayed source, submitted backend source, scanner mode, device/backend behavior and physically observed paper path. A long ADF image or command-line source argument alone does not establish which physical source was used.
- With ADF selected, never silently substitute flatbed; if the selected source cannot be verified or honored, show an actionable error. Preserve the explicitly selected flatbed when it is requested. Apply the agreed behavior to simplex and both manual-duplex passes.
- Add automated coverage for setting persistence and both enabled/disabled paths, supported/unsupported/unknown devices, readiness failures and timeouts, cancellation, selected-source preservation and prevention of duplicate acquisition. Include restart-focused regression coverage alongside US-018 and US-033.
- Verify on the target scanner with an actual sleep/wake cycle and a loaded feeder, including the first scan after a container restart, and document results and limitations. Do not log document contents, private device identifiers or credentials. If hardware is unavailable, leave hardware acceptance explicitly open.

## Out of scope

- Powering on a physically switched-off or disconnected device without confirmed support.
- Assuming a wake command fixes every first-scan source defect, or silently retrying an uncertain acquisition.

## Dependencies and related stories

- US-018: first scan after container restart must honor the selected source; marked done at the user's request, with detailed target-hardware evidence still incomplete.
- US-033: scanner readiness/wake behavior; coordinate implementation to avoid duplicate wake phases. US-039 adds the configurable choice and investigation; reconcile US-033's unconditional wording before implementing.
- US-003 and US-004: simplex and manual-duplex capture.
