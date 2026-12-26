# The MCP interface

What an assistant can do with the ledger, tool by tool. This is the *second* front door: a separate
process from the HTTP host, which it never talks to, over the same Application use cases — so a
capability here exists there and vice versa (D1). See [BE/README.md](../README.md) for running the
stack and [CLAUDE.md](CLAUDE.md) for the rules this adapter is held to.

## Server identity

The host advertises itself as `expenses` (`Personal expense ledger`, version `1.0`) and ships
instructions with the handshake, so a client that reads them starts out already knowing the three
things that otherwise cost a failed call each: a purchase is a container of lines whose amounts sum
exactly to its total, reference data is named by **code** and never by display name, and recording
is safe to repeat.

## Two transports

| | | |
| --- | --- | --- |
| **stdio** | the default | `dotnet run --project BE/Expenses.Mcp` — the natural local-assistant experience |
| **HTTP** | `EXPENSES_MCP_TRANSPORT=http` | the same tools over the network; <http://localhost:5083> under compose |

Both register the identical tool set from `ExpensesMcpServer.AddExpensesMcpServer`, and so do the
integration tests — a tool exercised in only one of the three would be a tool nobody has really
exercised. Under stdio nothing but protocol traffic may reach stdout, so the host logs to stderr.
Neither host applies migrations; that is the API's job (D15).

## Whom the tools act as

Every tool call acts as the user whose **MCP key** it carries, and sees that user's purchases, and
their family's where a tool is asked for them (add-users D9, add-families D3). Only the user's own can
be changed: another member's is refused with `purchase.not_owner`. A user generates their key in the browser client, under Settings → MCP key.

| Transport | Where the key comes from | Without a valid key |
| --- | --- | --- |
| stdio | `EXPENSES_MCP_KEY`, read at startup and checked again on every tool call | the host refuses to start; a key regenerated meanwhile fails the next call with `auth.mcp_key_invalid` |
| HTTP | `Authorization: Bearer exk_…` on every request | `401 auth.unauthenticated`, before any tool runs |

No tool manages users or families, or reveals a key: those are HTTP-only. The key never appears in a log or an
error.

Client configuration for stdio, and the HTTP alternative, are in
[BE/README.md § Connecting an MCP client](../README.md#connecting-an-mcp-client).

## The tools

Seventeen tools in four groups. Every one delegates to a use case and validates nothing itself.

### Purchases

| Tool | Arguments | Returns |
| --- | --- | --- |
| `record_purchase` | `occurredAt`, `amount`, `expenses[]`, `merchant?`, `notDuplicateOf?` | summary sentence, `alreadyRecorded`, `merchantNewlyAdded`, the purchase |
| `get_purchase` | `id` | one purchase with its lines, merchant, discounts and total saving |
| `list_purchases` | `from?`, `to?`, `skip`, `take?` (≤200), `state?`, `scope?` (`Mine`, the default, or `Family`) | purchases in an inclusive date range, most recent first, each with `recordedBy` and `isMine` |
| `count_purchases` | none | `count`: how many purchases the ledger holds, across every date |

**Clearing the ledger is not available over MCP.** HTTP can delete every purchase
(`DELETE /purchases?expectedCount=N`), but no tool does, by design: an assistant could read
`count_purchases` and hand the number straight back, so the expected-count guard would not stop one
that decided to clear (D5 of `add-clear-all-expenses`). `count_purchases` itself changes nothing.

**Exporting the ledger is not available over MCP.** HTTP serves the ledger as a CSV file
(`GET /purchases/export?from=&to=`), but no tool does. A file is of no use to an assistant, and
`list_purchases` already returns every value the file holds, in a shape it can reason about (D5 of
`add-csv-export`).

`record_purchase` is **idempotent by natural key**: a purchase whose date, time and amount match one
already recorded is returned as it stands rather than duplicated, and `alreadyRecorded` says so
(D3). That is a success, not an error — an assistant that retries after a timeout gets the original
purchase back, not a second one.

**A family records a receipt once** (add-families D5 to D7). Two refusals cover it, for `record_purchase`,
`confirm_capture` and `update_purchase`:

- `purchase.invoice_already_recorded`: a member recorded the same fiscal invoice. Nothing overrides it.
- `purchase.possible_duplicate`: it only looks the same, such as another member's purchase at the same
  time for the same amount. The assistant asks the user, and only if they say it is a different purchase
  calls again with that purchase's identifier in `notDuplicateOf`. Each refusal names one match, so a
  second one is asked about too. A revision is asked about only when its time or amount changes.

Both messages name the purchase, its amount and time, and who recorded it.

`occurredAt` is local wall-clock time; no timezone is applied. The line amounts must sum **exactly**
to `amount`, or the call fails with `purchase.reconciliation_mismatch`.

An expense line carries `description`, `amount` (what was actually paid — authoritative), `quantity`
(default 1), `unitCode`, `unitPrice` (descriptive: it need not multiply out to the amount),
`categoryCode`, `listUnitPrice` and `discountAmount` (a positive amount, never a percentage — a
percentage is rejected with `expense.discount_percentage_not_accepted`, and a half-specified
discount with `expense.discount_incomplete`).

A merchant is given as `text` — the shop as printed or as the user named it — plus an optional
`taxId`. It is matched against the learned merchant dictionary and added if new; the verbatim text
is kept on the purchase either way (D14, D18).

### Reference data

| Tool | Arguments | Returns |
| --- | --- | --- |
| `list_categories` | `includeInactive` | code, name, parent code, `isSystem`, `isActive` |
| `create_category` | `code`, `name`, `parentCode?` | the new category |
| `rename_category` | `code`, `name` | the renamed category |
| `deactivate_category` | `code` | the retired category |
| `list_units` | `includeInactive` | code, name, symbol, kind (mass / volume / count), `isActive` |

Codes are the contract: `GROCERIES` is unambiguous where "Groceries" is not (D8), and a display name
is not accepted anywhere — an assistant unsure which code to use lists first. A category code is
permanent; the name is not, and expenses keep their assignment across a rename because they
reference the code. Units are fixed, so there is deliberately no `create_unit`
(`unit.creation_not_supported`). A category with active children cannot be retired
(`category.has_active_children`).

### Merchants

| Tool | Arguments | Returns |
| --- | --- | --- |
| `list_merchants` | `includeInactive` | id, name, tax id, parent, `isActive` |
| `search_merchants` | `term` | matches, each with the merchant (or null), the text that matched and a `score` |
| `rename_merchant` | `id`, `name` | the renamed merchant |
| `set_merchant_parent` | `id`, `parentId?` | the merchant, re-parented or detached |
| `deactivate_merchant` | `id` | the retired merchant |

Merchants are **learned, not seeded**: one appears the first time a purchase names it. Search
tolerates accents and small misspellings, and also searches the verbatim merchant text kept on
purchases — so a hit can come back with `merchant: null` and a `purchaseId`, which is exactly the
shop that never made it into the dictionary and exactly the one a user searches for (D14).
Search also matches by meaning, so "pharmacy" finds "Apoteka BENU"; spelling and meaning matches
are ranked in one list. `set_merchant_parent` records that a branch belongs to a chain, so
reporting can roll a branch's spending up.

### Search

| Tool | Arguments | Returns |
| --- | --- | --- |
| `search_expenses` | `query`, `from?`, `to?`, `limit?` (1–100, default 20), `scope?` | `groups`: description (most frequent spelling), `score`, `matchedText`, `lineCount`, `total`, `categoryCodes`, `firstDate`, `lastDate` |
| `search_expenses` | `texts[]`, `from?`, `to?`, `scope?` | `lines`: purchase id, occurrence, merchant, description, amount, quantity, unit code, category code, `recordedBy`, `isMine` |
| `search_categories` | `query`, `includeInactive` | code, name, parent code, `score`, at most 10 |

Search matches **by meaning and by spelling at once** (add-semantic-expense-search): "coffee" finds
`KAFA BARCAFFE 200G`, and `jog.imlek` still finds `JOG.IMLEK 1,5L`. Lines with the same description,
ignoring case, accents and spacing, are one group, and the date range filters lines *before*
grouping, so a group's count and total are the range's. Most spend questions are answered by the
totals; `texts` fetches the lines behind the groups the assistant chose.

Results are ranked candidates with **no relevance cutoff**. A `score` is cosine similarity and
compares results only within one answer; `null` means a match by spelling alone — the model is not
loaded, or the background sweep has not reached a new line yet. The tool descriptions tell the
assistant to judge relevance from the text. Without the model every search still answers, by
spelling, and `/health/ready` reports meaning search as `Degraded`.

Errors: `search.query_required`, `search.limit_invalid`, `search.range_invalid`,
`search.texts_required`.

### Receipt extraction

| Tool | Arguments | Returns |
| --- | --- | --- |
| `get_extraction` | `purchaseId` | state, stages run, per-check outcomes, fiscal corroboration, `candidatesHeld`, the result |
| `rerun_extraction` | `purchaseId` | the same view, read back after requeueing |
| `confirm_candidates` | `purchaseId`, `expenses?` | the purchase, with the confirmed lines on it |
| `discard_candidates` | `purchaseId` | a sentence confirming the suggestion was withdrawn |

**Receipt images are not uploadable over MCP.** No tool accepts image bytes: uploading is HTTP-only,
and these tools reference images that are already stored. A receipt has no identifier of its own —
it is addressed by its purchase (D11).

Every result opens with a `summary` sentence written to be relayed to the user, naming whatever has
to be acted on: a failed arithmetic check, a fiscal identifier that two sources read differently, or
candidate lines that are no longer held.

State is one of `Pending`, `Extracting`, `Extracted`, `NeedsReview` or `Failed`. `checks` reports
the arithmetic decision by name and outcome, because whether the numbers were read correctly is
decidable rather than estimated (D20) — see
[BE/README.md § Extraction: the cascade](../README.md#extraction-the-cascade).

`candidatesHeld` matters more than it looks. Candidate lines are transient: they live until they are
confirmed, discarded, or the server restarts. So a receipt can report `Extracted` with no lines
beside it, and the flag is what stops an assistant reading that absence as an empty receipt instead
of offering a re-run (D12).

`confirm_candidates` accepts corrected `expenses` — which is both how a misread number is fixed and
how lines are recorded once the candidates are gone. Corrected or not, they must sum exactly to the
purchase amount. `rerun_extraction` replaces unconfirmed candidates and leaves expenses already
confirmed onto the purchase alone; it reads the state back from storage rather than reporting it
from the requeue, because extraction runs off the request path and may not have started yet.

## Errors

A use-case failure becomes a tool error in exactly one place — a call-tool filter in
`ExpensesMcpServer` — so no handler carries error wording of its own and the same failure over HTTP
says the same thing (D1, D22). The text is the message as written, followed by the stable code:

```
The purchase amount is 24.90 while its expenses sum to 23.40. [purchase.reconciliation_mismatch]
```

Codes are part of the contract and are not reworded casually; the full list is
[ApplicationErrors.cs](../Expenses.Application/Errors/ApplicationErrors.cs). The ones an assistant
meets most: `purchase.reconciliation_mismatch`, `purchase.not_found`, `purchase.not_owner`,
`purchase.invoice_already_recorded`, `purchase.possible_duplicate`, `category.not_found`,
`category.inactive`, `category.duplicate_code`, `unit.not_found`, `merchant.not_found`.
