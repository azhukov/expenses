# Design

## Context

See proposal.md for why. The state this design works from:

- `Purchase` is the only aggregate root. Its setters are private. `Record` builds and validates a
  whole purchase, and `ReplaceExpenses` swaps lines while keeping `Amount`. It is used only by
  `ReceiptService.ConfirmCandidates`. Nothing changes `OccurredAt`, `Amount` or the merchant after
  recording.
- The duplicate guard is the unique index `ix_purchases_occurred_at_amount`, with a query-first fast
  path. `ExpensesUnitOfWork.SaveChanges` turns a violation of that index into
  `DuplicatePurchaseException`, which recording treats as "already recorded" (D4 of the ledger
  design).
- The extraction state is stored in `receipt_state` as an integer. `ck_purchases_extraction_state_with_receipt`
  checks only whether a state is present, not which value it has.
- `PurchaseService.ClearAll` holds the deletion order this change reuses: delete the rows, discard
  candidates for the deleted ids, then remove each receipt file whose
  `CountByReceiptStorageKey` is zero, reporting rather than throwing on an I/O failure (D11).
- `ExpenseAssembly.Build` turns `ExpenseCommand`s into `Expense`s and learns aliases. Every save path
  goes through it.
- Search is a background sweep that embeds any text lacking a vector (`ISearchIndex.Refresh`).
  Result groups are built from the expense lines that currently exist.
- FE: `capture/review.ts` holds the form model (`Edits`, `validate`, `lineBalance`), and
  `CaptureReviewForm` renders it. Both are built from a `CaptureResult` and produce a
  `RecordPurchaseRequest` (`confirmationOf`). The home screen loads the current month. `ReviewBanner`
  counts NeedsReview purchases among those it already loaded.

## Goals / Non-Goals

**Goals:**

- One revision operation that replaces the whole purchase and reuses every rule recording applies.
- Delete one purchase with exactly the disposal guarantees clearing gives.
- The FE edit form is the capture review form, not a second form that drifts from it.

**Non-Goals:**

- Optimistic concurrency. One person uses this ledger, so the last write wins (decided during
  exploration).
- Editing the receipt image or fiscal identity through a revision. Removing an image keeps its
  existing route, and re-reading keeps `rerun_extraction`.
- Changing `confirm_candidates` / `discard_candidates`.
- Undo, soft delete or history of revisions.
- Bulk edit or bulk delete.

## Decisions

### D1: A revision is a full replacement, not a patch

`PUT /purchases/{id}` and `update_purchase` take the same shape as recording: occurrence, amount,
optional merchant and lines. They do not take `capture`. Any field that is omitted is empty, so an
omitted merchant means no merchant.

*Why:* amount and lines must change together to reconcile, so a patch would have to accept both at
once anyway. A full replacement can be repeated with the same result, which meets "Repeated tool
calls are safe" without a key. It also lets the FE send exactly what its form holds.

*Alternative considered:* a JSON Patch per field. Rejected because every useful edit touches
amount and lines together, and a patch has to state an order of operations.

### D2: `Purchase.Revise` in the domain

`Revise(occurredAt, amount, merchantId, merchantRaw, expenses)` runs the same `ValidateAmount` and
`Validated` checks as `Create`. It assigns nothing until every check has passed, so a rejected
revision leaves the entity untouched. `Receipt`, `Fiscal` and `Extraction` are not parameters.
`ReplaceExpenses` remains for `ConfirmCandidates`.

`MarkReviewed()` moves NeedsReview to Reviewed. When the state is already Reviewed it does nothing.
For any other state it throws `InvalidOperationException`, which the use case translates. `Revise`
calls `MarkReviewed()` only when the state is NeedsReview.

### D3: `PurchaseService.Update`, `Delete` and `MarkReviewed`

These live beside `Record` and `ClearAll` (as in D1 of add-clear-all-expenses), and each is one
transaction.

`Update(id, command)`:

1. `Require(id)` → `purchase.not_found`.
2. Resolve the merchant with `MerchantLookup`, exactly as `Record` does.
3. Find a different purchase with the same occurrence and amount → `purchase.occurrence_conflict`
   (409), with the field `conflictingPurchaseId`. This is the fast path. It is a port method of its
   own, `FindOtherByOccurrenceAndAmount(occurredAt, amount, exceptId)`, rather than
   `FindByOccurrenceAndAmount` filtered afterwards: after a save the index refused, the tracked
   purchase already holds the new values, and a lookup that could return the purchase itself would
   name it as its own conflict.
4. Build the lines through `ExpenseAssembly.Build`, passing the set of
   `(normalised UnitRaw, UnitId)` pairs the purchase holds before the revision. A line whose pair is
   in that set teaches nothing (D4).
5. `purchase.Revise(...)` → translate `InvalidOperationException` to the same reconciliation codes
   `Record` uses.
6. `SaveChanges`. A `DuplicatePurchaseException` here is the race the fast path missed. Re-query the
   winner and raise the same `purchase.occurrence_conflict`. Unlike in `Record`, it is never absorbed.

`Delete(id)`: `Require`, then remove the purchase, `SaveChanges`, discard its candidates, and dispose
of its receipt file if `CountByReceiptStorageKey` is zero. The disposal code from `ClearAll` moves
into one private helper that both callers use. A file that fails to delete is neither reported nor
logged: the delete has already happened, a single delete returns no body, and the Application ring
cannot log. The file is left unreferenced and safe to discard.

`MarkReviewed(id)`: `Require`, call `purchase.MarkReviewed()`, and save. If the purchase is in the
wrong state, raise `purchase.review.not_awaiting` (409), with the field `extractionState`.

*Alternative considered:* "Looks right" re-sends the unchanged purchase through `Update`. Rejected
because an assistant would then have to echo every line back just to accept them, and every echo is
a chance to alter one.

### D4: Alias learning in a revision compares against the purchase's own previous lines

`Expense` does not store whether its unit was inferred. Saving a purchase back unchanged could
therefore teach an alias that an inferred unit was never meant to teach. `ExpenseAssembly.Build`
gains an optional "already carried" set of pairs, and a line in that set is treated like an
inferred one: saved as given, teaching nothing.

*Alternative considered:* persisting the inferred mark on `Expense`. Rejected because it adds a
column only so the FE can echo the mark back. It would also make the edit form show a "guess" mark
on a line someone may already have checked.

### D5: `Reviewed` is a new enum value, appended

`ExtractionState.Reviewed = 5`. Because the column has no value constraint, no migration is needed.
`ExtractionCascade` and the capture paths never produce it. `confirm_capture` and the HTTP capture
confirmation reject `Reviewed` as a reported outcome, as they reject any unknown one.
`RerunExtraction` skips `TransitionExtraction` when the current state is Reviewed. It still stores
the new candidates. Because a reported outcome was never validated before, rejecting `Reviewed` on
confirmation is a rule of its own in `PurchaseService.Record`: `capture.state_invalid` (400).

### D6: Listing by state

`PurchaseListQuery` gains `ExtractionState? State`. `From` and `To` are already optional, so
`State` alone lists across all dates. HTTP: `GET /purchases?state=NeedsReview`. MCP:
`list_purchases` gains an optional `state` argument. Both surfaces already treat dates as optional,
and a listing with neither dates nor state still returns the most recent purchases, as now.

### D7: Error codes and status codes

New `ApplicationErrors`: `purchase.occurrence_conflict` and `purchase.review.not_awaiting`, both
added to `ErrorHandling`'s 409 list. `purchase.not_found` already maps to 404.
`DELETE /purchases/{id}` returns 204. `POST /purchases/{id}/reviewed` returns 200 with the purchase.
`PUT` returns 200 with the purchase.

### D8: MCP tools

`update_purchase(purchaseId, occurredAt, amount, expenses, merchant?)` uses the same argument types
as `record_purchase`. `delete_purchase(purchaseId)`'s description states that deletion is permanent
and that the purchase should first be checked with `get_purchase`. `mark_purchase_reviewed(purchaseId)`.
All three live in `PurchaseTools` and call the use cases with no logic of their own (D1 of the
ledger design).

### D9: FE: the form model is built from a source, not from a capture

`review.ts` splits `Edits` construction from its source: `editsFromCapture(capture)` (the existing
path) and `editsFromPurchase(purchase, units)`, which marks no line as guessed. It also splits
submission: `confirmationOf` (capture) and `revisionOf(edits)` → `UpdatePurchaseRequest`.
`CaptureReviewForm` already renders `Edits`. It gains an `onSubmit` prop and a submit label, so the
capture-specific reasons and the duplicate-invoice notice are shown only when a capture is passed.

New routes: `/purchases/:id` (`PurchaseScreen`), `/purchases/:id/edit` (`EditPurchase`) and
`/review` (`ReviewQueue`). Receipt images load from the existing `GET /purchases/{id}/receipt/content`.
The delete confirmation follows the pattern of `ClearLedgerDialog`. After a mutation, the query keys
for purchase lists, the single purchase and the review count are invalidated, so returning to a list
shows the change without a manual reload.

`PurchaseRow` becomes a `Link`. Its doc comment, which argues it must not be pressable, is replaced.
`ReviewBanner` reads its count from `GET /purchases?state=NeedsReview` rather than from the month's
purchases, and becomes a link to `/review`.

### D10: Saving deletes a line a purchase dropped

`expenses.purchase_id` is nullable, so EF treats the relationship as optional: a line removed from
`Purchase.Expenses` had its key nulled and stayed as a row no purchase owns. This predates the
change (`ConfirmCandidates` → `ReplaceExpenses` left orphans the same way) and a revision exposes it
on every save. `ExpensesUnitOfWork.SaveChanges` now marks any tracked expense whose `purchase_id`
became null as deleted. Making the column `NOT NULL` instead would need a migration that fails on
orphans already in a database. Existing orphans are not removed: every read joins expenses to
purchases, so they are never shown.

### D11: An edit keeps its merchant by tax number

The merchant is resolved by tax number first and by name only without one, and the text a receipt
printed is rarely the dictionary's name. Sending the printed text alone on an unchanged save would
add a second merchant for the same shop. `revisionOf` therefore sends the purchase's merchant's tax
number while the merchant text is unchanged, and the text alone once the user edits it.

### D12: Search needs nothing

The sweep embeds any text without a vector, so a revised line is picked up as a newly recorded one
is. A deleted or rewritten line is absent from the result groups because groups come from current
lines. Its vector stays behind until a model change removes it, which is harmless.

## Risks / Trade-offs

- [Last write wins: an assistant revises a purchase from a stale read while the user is editing it]
  → Accepted for one person. A revision returns the whole purchase, so the overwrite is visible
  immediately.
- [A revised amount disagrees with the fiscal invoice total and nothing says so] → Accepted as
  decided. The fiscal identity is kept, so the original total can still be read.
- [`delete_purchase` called by an assistant on the wrong id] → The tool description asks for a
  `get_purchase` first. The receipt file goes only when it is unshared. There is no undo; this
  matches clearing.
- [A conflict-check race between two revisions] → The unique index decides, and the loser gets the
  same conflict error (D3 step 6).
- [The banner's count was the current month, and is now the whole ledger] → This is the intent: work
  from earlier months stays visible until it is done.

## Migration Plan

No schema migration. Deploy BE before FE, because the FE's new routes call endpoints the old BE
lacks. To roll back, redeploy the previous FE first. A purchase left in `Reviewed` after a BE
rollback would hold an enum value the old code cannot read, so before rolling the BE back, run
`update purchases set receipt_state = 2 where receipt_state = 5` (Reviewed → Extracted).
