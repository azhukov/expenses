# Tasks

## 1. Domain: revise and review a purchase

- [x] 1.0 Write failing tests in `Expenses.Domain.Tests` for `Purchase.Revise` and `Purchase.MarkReviewed` (specs: "A purchase can be revised as a whole": Revising lines and amount together, A revision that does not reconcile changes nothing, Receipt and fiscal identity survive a revision, Omitting the merchant removes it; "A person's review moves a purchase to Reviewed": all scenarios). Run them and see each fail on `NotImplementedException`
- [x] 1.1 Add `ExtractionState.Reviewed = 5` and stub `Revise` / `MarkReviewed` with XML docs stating the D2 behaviour (no behaviour; exempt from test-first). Verify the build is green
- [x] 1.2 Implement `Purchase.Revise` (validate before assigning; NeedsReview → Reviewed) and verify the 1.0 revise tests pass
- [x] 1.3 Implement `Purchase.MarkReviewed` (NeedsReview → Reviewed, Reviewed no-op, otherwise throws) and verify the 1.0 review tests pass

## 2. Application: revision use case

- [x] 2.0 Write failing `PurchaseService.Update` tests against the in-memory fakes (specs: "A purchase can be revised as a whole": Revising the occurrence, Revising the merchant, A fiscal-backed amount can be revised, Revising a purchase that does not exist, Repeating a revision; "A revision may not duplicate another purchase": both scenarios, including `conflictingPurchaseId` on the error). See them fail
- [x] 2.1 Add the `purchase.occurrence_conflict` and `purchase.review.not_awaiting` constants to `ApplicationErrors` and the update command DTO (no behaviour; exempt). Verify the build
- [x] 2.2 Implement `PurchaseService.Update` per D3 steps 1–6, including re-raising a `DuplicatePurchaseException` from save as the occurrence conflict. Verify the 2.0 tests pass
- [x] 2.3 Write failing tests for alias learning in a revision (specs: "A revision teaches only pairings the purchase did not carry": An unchanged pairing teaches nothing, A changed unit is learned; and the MODIFIED "Saving an expense line teaches a unit alias", now covering revisions). See them fail
- [x] 2.4 Extend `ExpenseAssembly.Build` with the already-carried pair set (D4), pass it from `Update`, and verify the 2.3 tests pass along with every existing alias-learning test

## 3. Application: delete, mark reviewed, filter, re-run

- [x] 3.0 Write failing tests for `PurchaseService.Delete` (specs: "A single purchase can be deleted": all scenarios; "Deleting a purchase disposes of its receipt under the sharing rule": all scenarios) and for `MarkReviewed` (specs: "A person's review moves a purchase to Reviewed": Marking a purchase that is not awaiting review reports its state). See them fail
- [x] 3.1 Move `ClearAll`'s receipt-disposal loop into a shared private helper, then verify the existing `ClearAll` tests still pass unchanged (refactor; covered by existing tests)
- [x] 3.2 Implement `Delete` (D3), using the helper and discarding candidates, and `MarkReviewed`. Verify the 3.0 tests pass
- [x] 3.3 Write a failing test for listing by state (specs: "Listings can be limited to purchases needing review": both scenarios) and for the Reviewed state surviving a re-run (spec: "A reviewed purchase stays reviewed through a re-run"). See them fail
- [x] 3.4 Add `State` to `PurchaseListQuery` and the `List` signature, and skip `TransitionExtraction` for Reviewed in `RerunExtraction` (D5, D6). Verify the 3.3 tests pass

## 4. Infrastructure: persistence against PostgreSQL

- [x] 4.0 Write failing integration tests (Testcontainers): a revision persists every field; a revision that collides at save time with the unique index yields the occurrence conflict; deleting a purchase removes its expenses and leaves categories, units, aliases and merchants intact; the duplicate guard and the invoice "already recorded" lookup no longer see a deleted purchase (specs: "The duplicate guard does not see a deleted purchase", "A deleted purchase's invoice is no longer reported as already recorded"); the state filter queries the database; Reviewed round-trips through `receipt_state`. See them fail
- [x] 4.1 Add repository `Remove` and the state filter in the `List` query, and verify the 4.0 tests pass. Confirm no migration is produced by running `dotnet ef migrations add Check --dry-run`, or by checking that the model snapshot is unchanged (D5)

## 5. HTTP interface

- [x] 5.0 Write failing integration tests for `PUT /purchases/{id}` (200 and the purchase; 404; 409 with `conflictingPurchaseId`; 400 when the lines do not reconcile), `DELETE /purchases/{id}` (204, then 404), `POST /purchases/{id}/reviewed` (200; 409 with `extractionState`), and `GET /purchases?state=NeedsReview` (specs: api-surface "Revising, deleting and reviewing are available over both interfaces": HTTP scenarios; the MODIFIED "HTTP interface for the browser client"). See them fail
- [x] 5.1 Add the three routes and the `state` query parameter to `PurchasesController`, add both new codes to `ErrorHandling`'s 409 list, and reject a reported outcome of `Reviewed` on capture confirmation (D5, D7). Verify the 5.0 tests pass and that `Expenses.Api.http` gains examples for the new routes

## 6. MCP tool surface

- [x] 6.0 Write failing MCP tests for `update_purchase`, `delete_purchase` (including the permanence statement in its description) and `mark_purchase_reviewed`, and for `list_purchases` with `state` (specs: api-surface "Revising, deleting and reviewing are available over both interfaces": MCP scenarios; MODIFIED "MCP tool surface": The delete tool says it cannot be undone). See them fail
- [x] 6.1 Add the three tools and the `state` argument in `PurchaseTools` per D8, with no logic of their own. Verify the 6.0 tests pass, and that `confirm_capture` rejects `Reviewed` as a reported outcome

## 7. FE: API client and form model

- [x] 7.0 Write failing vitest tests for `updatePurchase`, `deletePurchase`, `markPurchaseReviewed` and the review-count query in `api/`, and for `editsFromPurchase` / `revisionOf` in `capture/review.ts` (lines from a saved purchase carry no guess mark; a revision carries every field). See them fail. Run from the uppercase `C:\` path
- [x] 7.1 Implement the writes and queries, including query-key invalidation after each mutation, and split `review.ts` per D9. Verify the 7.0 tests pass and that the existing capture review tests still pass unchanged

## 8. FE: purchase screen, edit, delete, accept

- [x] 8.0 Write failing component tests for `PurchaseScreen` (specs: "A purchase can be opened from the list": all scenarios; "A purchase that cannot be read is reported on its screen": both scenarios; "A purchase needing review can be accepted unchanged": both scenarios; "A purchase can be deleted after confirmation": all scenarios). See them fail
- [x] 8.1 Implement `PurchaseScreen` with the receipt image, Looks right and the delete confirmation, and add the `/purchases/:id` route. Verify the 8.0 tests pass
- [x] 8.2 Write failing tests for `EditPurchase` (specs: "A saved purchase can be edited": all scenarios; "A rejected edit is reported in place": both scenarios). See them fail
- [x] 8.3 Give `CaptureReviewForm` an `onSubmit` prop and a submit label (D9), implement `EditPurchase` and the `/purchases/:id/edit` route, and verify the 8.2 tests and every existing `CaptureReviewForm` / `CaptureReview` test pass

## 9. FE: list links, banner and review queue

- [x] 9.0 Write failing tests for "Recent purchases are listed and open their purchase" (Entries open the purchase; it replaces the removed "Recent purchases are listed for recognition") and the MODIFIED "Receipts needing review are surfaced" (counts earlier months, opens the queue), and for "The review queue lists every purchase needing review" (all scenarios). Update the existing "Entries are not controls" test to the new scenario. See them fail
- [x] 9.1 Make `PurchaseRow` a `Link` and rewrite its doc comment, point `ReviewBanner` at the state-filtered count and make it a link, and add `ReviewQueue` at `/review`. Verify the 9.0 tests pass
- [x] 9.2 Run `npm run format`, `npm run lint` and `tsc`, and verify the `structure.config.json` rules pass for the new routes and components (use the fe-style-fix skill if any fail)

## 10. End-to-end check

- [x] 10.1 Add an e2e test that runs the path end to end: capture a receipt that ends in NeedsReview, open it from the banner through the queue, edit a line, save, and see the queue empty; then delete a purchase from its screen and see it gone from the home list. Verify with `./test-e2e.sh`
- [x] 10.2 Run `./test-be.sh` and `./test-fe.sh` and verify both suites are green

## Workflow follow-up

- Sync the delta specs and archive the change once it is reviewed and merged.
