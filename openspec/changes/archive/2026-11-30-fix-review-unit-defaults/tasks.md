# Tasks

Run FE tests from PowerShell in `C:\Projects\expenses\FE` (uppercase drive letter), or every suite fails to load.

## 1. Review waits for units and categories

- [x] 1.0 Write failing tests in a new `FE/src/routes/CaptureReview.loading.test.tsx`, with a real `QueryClient` and `../api/reads` mocked by promises the test settles, so the hooks are not mocked: "Units arrive after the capture", "Categories arrive after the capture", "Units and categories are already read", "A later refresh does not discard edits", "The units cannot be read", "The categories cannot be read", "Trying again succeeds" and "A failed refresh keeps the review". Run them; see the late-arrival and failure ones fail because lines are shown without their unit or category. Record which of the others pass at once as guards of existing behaviour.
- [x] 1.1 Move the form into its own component with required `units` and `categories` props, and make `CaptureReview` the gate with waiting, failure and retry states (design D1-D3). Verify that 1.0 and the existing `CaptureReview.test.tsx` pass.
- [x] 1.2 Write failing tests in the same new file, rendering `Capture`: "Reading starts before the capture", and for "Trying again succeeds" that the capture call was made once. Run them; see the first fail because nothing is requested, and record whether the second already passes as a guard.
- [x] 1.3 Observe both queries in `Capture` (design D4). Verify that 1.2 and the existing `Capture.test.tsx` pass.
- [x] 1.4 List this section's scenarios and their tests under a `fix-review-unit-defaults` heading in `BE/tests/SCENARIO-COVERAGE.md`. Documentation, so no test; verify that every scenario of the first two requirements in the delta is listed.

## 2. A line entered by hand is given a unit

- [x] 2.0 Write failing tests in `FE/src/capture/review.test.ts` for the guess: "A whole quantity entered by hand", "A fractional quantity entered by hand", "A blank or invalid quantity is not guessed from", "A unit chosen first is kept", "Editing the quantity again does not re-guess", "A cleared unit is not restored", "A proposed line is never guessed on this screen" and "The unit to guess is not active". Introduce the function as a stub that returns the line unchanged, run them, see the positive ones fail on the assertion, and record which negative ones pass at once as guards.
- [x] 2.1 Add `unitGuessable` to `EditableLine` and implement the guess (design D5). Verify that 2.0 passes.
- [x] 2.2 Write failing component tests in `FE/src/routes/CaptureReview.test.tsx`: "A whole quantity entered by hand" and "A fractional quantity entered by hand" through "Add a line", "Nothing is guessed while typing", and "A failed capture's empty line". Run them; see all but "Nothing is guessed while typing" fail.
- [x] 2.3 Apply the guess when the quantity input is left (design D5, D6). Verify that 2.2 passes and that the existing "A missing unit is refused" tests still pass unaltered.
- [x] 2.4 Add this section's scenarios and tests to the `fix-review-unit-defaults` heading in `BE/tests/SCENARIO-COVERAGE.md`. Documentation, so no test; verify that every scenario of the third requirement in the delta is listed.

## 3. Integration checks

- [x] 3.1 Run `npm test` and `npm run style` in `FE` and confirm both are clean (use the `fe-style-fix` skill if style is not). Report the output.
- [x] 3.2 Run `./test-e2e.sh` and confirm the capture specs pass.
- [x] 3.3 In the running app with network throttling, reload on the capture screen, capture a receipt and confirm that every extracted line shows its unit. Then block the units request, reload, repeat, unblock it, and confirm that the retry presents the same capture.

## Workflow follow-up

- Archive with `/opsx:archive fix-review-unit-defaults` after implementation, which syncs the delta into `openspec/specs/browser-client`.
