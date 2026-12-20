# Proposal

## Why

Once a purchase is saved, it can be read but not corrected. Nothing changes a purchase's date, amount,
merchant or lines afterwards, and nothing deletes one except clearing the whole ledger. The home
screen counts receipts that need review, but there is nowhere to review them, and nothing ever
clears the state behind that count. Mistakes found after confirming, such as a misread line, a wrong
category, the wrong day or a duplicate, can only be fixed by clearing everything.

## What Changes

- A saved purchase can be **revised** as a whole: occurrence, amount, merchant and expense lines are
  replaced together in one operation, under the same reconciliation rule as recording. This includes
  purchases backed by a fiscal invoice. Their receipt image and fiscal identity stay as they are.
- A revision that would give the purchase the same occurrence and amount as a different purchase is
  rejected, and the error names that other purchase.
- A revision teaches unit aliases as recording does, but only from pairings of printed unit text and
  unit that the purchase did not already carry. Saving a purchase back unchanged teaches nothing.
- A new extraction state, **Reviewed**, records that a person has checked a purchase the extractor
  was unsure of. Revising a purchase in NeedsReview moves it to Reviewed. So does marking it reviewed
  without changing anything ("Looks right").
- A single purchase can be **deleted**. Its receipt file is removed only when no other purchase uses
  it, its unconfirmed candidates are discarded, and its invoice and occurrence stop counting as
  already recorded.
- Purchase listings can be filtered to those needing review, over any dates.
- HTTP: `PUT /purchases/{id}`, `DELETE /purchases/{id}`, `POST /purchases/{id}/reviewed`, and an
  extraction-state filter on `GET /purchases`.
- MCP: `update_purchase`, `delete_purchase` and `mark_purchase_reviewed` tools, and the same filter on
  `list_purchases`.
- Browser client: rows in the recent list become links to a **purchase screen** that shows the
  receipt image and lines and offers Edit, Looks right and Delete. Edit reuses the capture review
  form. The review banner links to a **review queue** of every purchase needing review, from any
  month.
- No version token: one person uses this ledger, so the last write wins.
- `confirm_candidates` / `discard_candidates` and their HTTP routes are unchanged.

## Capabilities

### New Capabilities

_None._ Every behaviour here extends a capability that already exists.

### Modified Capabilities

- `purchase-recording`: purchases can be revised and deleted one at a time. The duplicate guard
  applies to revisions and ignores deleted purchases. Alias learning covers revisions. Listings can
  be filtered by extraction state.
- `receipt-ingestion`: the extraction lifecycle gains the Reviewed state and how a purchase reaches
  it. Deleting one purchase disposes of its receipt under the sharing rule, and its invoice is no
  longer reported as already recorded.
- `api-surface`: the HTTP interface and the MCP tool surface cover revising, deleting, marking
  reviewed and filtering by extraction state, with the same behaviour on both.
- `browser-client`: the recent-list requirement is replaced by one whose entries are links (its old
  "not controls" rule is removed). New requirements cover the purchase screen,
  editing a saved purchase, deleting one, and the review queue. The review banner counts every
  purchase needing review and leads to the queue.

## Impact

- **Domain**: `Purchase` gains a whole-purchase revision and a `Reviewed` extraction state. The
  state is persisted as a plain integer with no constraint on its values, so the new value needs no
  migration.
- **Application**: `PurchaseService` gains update, delete, mark-reviewed and a state filter on
  `List`. Receipt disposal and candidate discard, which clearing already does, are reused for a
  single delete. New `ApplicationErrors` code for an occurrence conflict.
- **Infrastructure**: repository delete-by-id; `PurchaseListQuery` gains an extraction-state filter;
  translate a unique-index (occurred_at, amount) violation on update.
- **Api / Mcp**: three new HTTP routes and three new MCP tools; the list filter on both.
- **Search**: no code change. The background sweep already embeds new text. A deleted or rewritten
  line simply stops appearing in result groups.
- **FE**: new routes `/purchases/:id`, `/purchases/:id/edit` and `/review`. `PurchaseRow` and
  `ReviewBanner` become links. The review form model in `capture/review.ts` is generalised so it can
  be built from a saved purchase as well as from a capture result.
