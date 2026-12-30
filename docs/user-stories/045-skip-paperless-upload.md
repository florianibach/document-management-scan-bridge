# US-045: Skip Paperless upload for a document

## User story

**As a** user reviewing a scanned document, **I want** to choose **Skip upload** in the Send step, **so that** I can keep the PDF and finish the workflow without sending the document to Paperless-ngx.

## Acceptance criteria

- The Send step offers a **Skip upload** action for a document whose upload is not running, not accepted, and not in an unknown outcome state; this also works for the single-document Send view.
- Skipping requires an explicit confirmation, never calls Paperless, and does not depend on Paperless connectivity or successfully loaded metadata.
- A skipped document is marked `Skipped`, cannot be uploaded or edited afterward, counts as completed for batch progress and completion, is not offered again as an outstanding document, and keeps its PDF downloadable for the session.
- Skipping a document lets a split batch continue with the next outstanding document; skipping the final outstanding document finishes the batch like a completed upload, including the existing workflow reset behavior.
- A running upload cannot be skipped, an accepted upload cannot be skipped, and a skipped document is never silently uploaded or regenerated later.
- Skipped state is persisted with the scan session, survives reconnects and server restarts without retrying an upload, and still isolates access by profile.

## Out of scope

- Restoring a skipped document to upload later or keeping a document history after a completed batch resets.
- Deleting the generated PDF or source pages when skipping.
- Changing Paperless permissions or the existing retry behavior for failed uploads.

## Dependencies

- US-016
- US-019
- US-029

## Verification record

- `ScanBatchWorkflowTests` cover skipping without an upload call, idempotent skipping, skipped documents not being uploaded or regenerated after reload, skipped state invalidation when page membership changes, completion counts, and preventing skip during an active upload.
- `PaperlessUploadWorkflowTests` cover the legacy single-document skipped state, no upload call after skipping, and accepted uploads not being overwritten by a skip.
- `ScanSessionRecoveryTests` cover skipped completion, no Paperless call, PDF document access remaining available, and hidden completed session after restart recovery.
- `HomePageTests` cover confirmation, continuing a split batch and finishing after the final skipped document, and skipping when Paperless metadata loading fails.
- Manual browser check at representative mobile and desktop viewports and hardware-dependent checks are not affected by this UI-only change; the target-device check remains a release follow-up.
