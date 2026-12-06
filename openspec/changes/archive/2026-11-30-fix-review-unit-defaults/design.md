# Design

## Context

`CaptureReview` seeds its lines in a `useState` initialiser, which runs once on purpose so that a render never discards an edit. The initialiser resolves identifiers through `useUnits().data` and `useCategories().data`, and an unresolved one becomes `''`. Nothing on the capture route reads either list first, and React Query drops unobserved data after its default five minutes, so the list is often `undefined` at that moment. Both component suites mock the hooks with data that is ready synchronously, so they cannot see it.

The server infers units for extracted lines only (`default-unit-from-quantity`, D1). `emptyLine`, used by "Add a line" and by a failed capture, has no equivalent. See proposal.md for motivation.

## Goals / Non-Goals

**Goals:**
- The seed can only run with both lists present, enforced by types rather than by timing.
- Tests exercise late and failed reads through a real `QueryClient`.

**Non-Goals:**
- No change to the seed-once rule, and no inference for extracted lines in the client.
- No backend change, and no inference for direct recording.
- No re-guessing when a quantity changes.

## Decisions

**D1. `CaptureReview` becomes a gate around the form.** It reads both queries and renders the existing form, moved to its own component in the same directory, only when both `data` are defined. The form takes `units` and `categories` as required props, so it cannot be seeded without them.
*Alternative:* re-seed through an effect when the lists arrive. Rejected: it has to tell user edits from seeded values.
*Alternative:* hold unit identifiers in the lines and translate on submit. Rejected: the select, the PCS rule and the API are all addressed by code.

**D2. The gate looks at `data` first, not at `isPending` or `isError`.** Data read earlier satisfies it even when a background refresh fails. With `data` missing, an error shows the failure and a retry, and anything else shows the waiting state. Retry refetches only the queries with no data. The capture result lives in `Capture`, above the gate, so it survives.

**D3. Both lists block, although a category is optional.** Proceeding without categories would silently blank a candidate's category, the same fault as this one. No extractor sets a category today, so this costs only a wait that D4 normally hides. This differs from Home, where reference data degrades a row: there it is only a label, and here it is the form's values.

**D4. `Capture` calls `useUnits()` and `useCategories()`.** Observing them for the life of the screen starts the reads early and prevents the five-minute drop while the user scans. Their state is not used there, so a failure does not affect scanning.
*Alternative:* `prefetchQuery` on mount. Rejected: it leaves the data unobserved.

**D5. Hand-entered lines are guessed on blur, through a pure function in `review.ts`.** Typing 0.482 passes through "0", so a guess per keystroke would fix on PCS. `EditableLine` gains `unitGuessable`: true in `emptyLine`, false in `lineOf`, cleared by any unit choice (including none) and by the guess itself. The function takes the line and the active unit codes, and sets `unitCode` and `unitInferred`. It reuses `numberProblem` to decide whether the quantity is valid.

The flag is needed because an empty `unitCode` cannot tell a line never given a unit from one the user cleared or one extraction left empty. It is client state and is not sent.

**D6. Confirm does not guess.** A guess made while submitting would be recorded unseen. A line still without a unit is refused, as today.

**D7. The quantity rule exists twice.** The client's copy covers lines the server never saw. `UnitLookup.Infer` stays the only rule for extracted lines. A blank quantity differs: the server counts it as 1, while the form waits, because it requires a quantity anyway.

## Risks / Trade-offs

- [iOS Safari may not blur the quantity when Confirm is tapped, and Enter does not blur it] → the line is refused with "A unit is required". Moving to any other field fills the guess. Nothing is recorded with an unseen guess.
- [A units or categories outage now blocks review, where a form with empty dropdowns used to open] → that form could not be confirmed without units either. The capture is kept and can be retried.
- [Data up to an hour old may lack a unit activated since] → that line shows no unit, as today. Activation is not possible from the client.
- [The client and server copies of the rule drift apart] → both are covered by scenarios stating the same rule.

## Migration Plan

Deploy the FE alone. Rollback is the previous FE build. There is no data or API change.
