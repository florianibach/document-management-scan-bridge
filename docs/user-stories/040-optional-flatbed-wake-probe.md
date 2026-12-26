# US-040: Optional experimental flatbed wake job

## User story

**As a** user with a scanner that does not reliably wake for an ADF scan, **I want** an optional, device-specific wake attempt that creates and cancels a flatbed scan job, **so that** a later requested feeder scan may start only after the scanner is ready.

## Status and rationale

Proposed, not implemented or hardware-validated. The [HP device notes](../supported-devices/hp-color-laser-mfp-178-179.md) describe a paper-insertion workaround. The capability-only experiment in [US-033](wont-implement/033-wake-sleeping-scanner-before-scan.md) and [US-039](wont-implement/039-configurable-scanner-wake-and-sleep-investigation.md) did not wake the device reliably. A separate fake job may or may not help and should only be implemented after safe device testing.

## Acceptance criteria

- First verify on representative hardware whether creating a flatbed eSCL job **without retrieving an image** wakes the device, whether cancellation of that specific job is acknowledged and releases the scanner, and whether the following first ADF scan actually feeds the paper. Record model, firmware, backend, connection, timing and physical result; do not log document contents or private identifiers.
- Only proceed when cancellation and readiness are reliably confirmed. A local process exit, an HTTP response without validated job identity, or an `Idle` status alone is not proof of device cancellation or wake. On timeout, unsupported operation, uncertain outcome, cancellation or error, do not start a subsequent ADF capture; provide an actionable message, including manual wake guidance.
- The feature is explicitly opt-in per device, disabled by default, with a clear UI explanation that it creates and cancels a flatbed job, may activate the scanner or make noise, has device-dependent behavior and might not work. Saving the setting follows the normal unsaved-changes workflow.
- No image is requested, stored, uploaded or used as a wake result. Do not select or substitute a different input source for the real scan. Never replay a possibly accepted capture or cancel jobs belonging to other clients. Validate job URLs and restrict cancellation to the selected device and the job created by this attempt.
- Bound all operations, prevent concurrent interference, honor user cancellation, handle device busy and unknown states, and clearly distinguish the wake phase from acquisition in UI and diagnostics. Do not expose credentials or response payloads.
- Automated tests cover enabled/disabled paths, unsupported devices, job creation and identity validation, cancellation confirmation and ambiguity, timeouts, user cancellation, concurrency and selected-source preservation. Hardware acceptance remains open until the physical ADF path is observed on the target device across sleep cycles.

## Related stories

- US-018: preserve the selected source after container startup.
- US-033 and US-039: closed without implementation; see their historical decision notes.
