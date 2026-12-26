# US-022: Scanner operation loading states

## User story

**As a** user interacting with scanner setup, **I want** visible loading feedback while scanner or network operations are pending, **so that** I know my action was accepted and do not submit conflicting actions.

## Acceptance criteria

- Scanner discovery, capability loading or refresh, selection and validation, forgetting, and other scanner actions that call the application API or interact with the operating-system scanner backend expose an immediate indeterminate loading state.
- Loading feedback identifies the action in progress with user-facing text and an accessible busy state; it does not use artificial percentage progress.
- While an operation can mutate or invalidate scanner selection, the entire scanner-selection control group is disabled to prevent conflicting requests and repeated taps.
- Read-only content that is safe to retain remains visible while loading, but stale values are not presented as newly validated results.
- Success, empty, cancellation, timeout, and failure outcomes replace the loading state deterministically and restore valid controls.
- Losing and restoring the browser connection does not leave controls permanently busy or allow a duplicate backend operation to be presented as a new one.
- Automated component and integration tests cover each operation category, duplicate-action prevention, accessibility state, timeout or cancellation, and recovery after errors.

## Out of scope

- Fabricated progress percentages or estimates from scanner operations that expose no measurable progress.
- A global page blocker for unrelated document review or administrative actions.

## Dependencies

- US-014
- US-017
- US-021 for the forget-scanner loading state

## Verification

- 2026-12-26: Status set to done at the user's request. The individual deployment-network disconnect/reconnect scenarios below were not independently verified as part of this status change.

- Component tests cover pending discovery, selection and backend inspection, activation, refresh, and forgetting. They verify accessible feedback, disabled scanner controls, readiness only after a valid response, and recovery after empty results, timeout or cancellation, and retry.
- A separate component instance simulates a fresh view while discovery is pending; the shared gate rejects the duplicate. `ScannerSetupOperationGateTests` verifies that the gate stays held while a cancelled backend process unwinds and permits a fresh request afterward.
- A local Chromium smoke check verified the Scanner Setup layout at 390×844 and 1440×900. An interactive search announced progress, a simultaneous HTTP discovery request returned 409, and the controls became usable again after the search completed.
- Complete release acceptance still requires Compose startup and verification on the deployment network, including an actual disconnect/reconnect during scanner setup. While an operation is pending, disconnect and reconnect the same tab, then repeat with a page reload or new tab; confirm there is no replay, a concurrent request is rejected, and an explicit later retry succeeds.
