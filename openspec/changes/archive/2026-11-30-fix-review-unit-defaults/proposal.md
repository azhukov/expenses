# Proposal

## Why

The review screen often shows every line's unit as "None" although the ledger sent one. The screen builds its lines once, as it opens, and translates each unit identifier to a code through a units list that has usually not loaded yet. The user then has to choose units the ledger already knew, and each choice clears the line's guess mark, so an unknown printed spelling can become a permanent alias that nobody meant to teach. Separately, a line the user enters by hand gets no unit at all, although its quantity says which one is likely.

## What Changes

- The review screen does not present a capture's lines until the units and categories have been read. While they load it says so. If either cannot be read it says that and offers to try again, without losing the capture.
- Reading the units and categories starts when the capture screen opens, so the review normally appears without a wait.
- A line entered by hand whose unit is still empty is given one when the user leaves its quantity: PCS for a whole number, KG otherwise, marked as guessed. This happens once per line. Later quantity edits do not change it, and a unit the user chose or cleared is never replaced.
- Unchanged: how extraction matches and infers units, the rule that editing a quantity does not change an inferred unit, and direct recording over the API and MCP, which still rejects a line without a unit.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `browser-client`: three added requirements: review waits for reference data, a reference data failure at review can be retried, and a line entered by hand is given a unit from its quantity. No existing requirement changes.

## Impact

- **FE**: `routes/Capture.tsx` (early reads), `routes/CaptureReview.tsx` (loading, failure and leaving the quantity), `capture/review.ts` (the guess for hand-entered lines), and their tests.
- **BE, API, MCP**: no code changes; the scenario coverage document is updated.
- **Data**: none. No recorded expense lacks a unit, since neither the screen nor the ledger accepts one without.
