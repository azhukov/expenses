# purchase-recording Specification

## Purpose

Defines how a purchase and the expense lines it contains are recorded, where a purchase was made, what a line cost before any discount, how their monetary amounts must reconcile, and how repeated submissions of the same purchase are absorbed without creating duplicate ledger entries.

## Requirements

### Requirement: Purchase is a container of expenses

A purchase SHALL represent a single act of paying, and SHALL contain one or more expenses. An expense SHALL NOT exist outside a purchase. A manually entered expense SHALL be recorded as a purchase containing exactly one expense.

#### Scenario: Manual single-line entry

- **WHEN** a user records "Lunch, 12.40, on 2026-08-19"
- **THEN** the system creates one purchase with amount 12.40 occurring on 2026-08-19
- **AND** that purchase contains exactly one expense described as "Lunch" with amount 12.40

#### Scenario: Itemised entry

- **WHEN** a user records a purchase of 80.00 with lines of 60.00, 18.50 and 1.50
- **THEN** the system creates one purchase with amount 80.00 containing three expenses

#### Scenario: Purchase with no expenses is rejected

- **WHEN** a purchase is submitted with an empty list of expenses
- **THEN** the system rejects the request and reports that at least one expense is required
- **AND** no purchase is created

### Requirement: Purchase amount reconciles with its expenses

The sum of the amounts of the expenses within a purchase SHALL equal the purchase amount exactly. The system SHALL reject any purchase where these disagree, and the rejection SHALL state both the purchase amount and the computed sum.

#### Scenario: Amounts reconcile

- **WHEN** a purchase of 80.00 is submitted with expenses of 60.00, 18.50 and 1.50
- **THEN** the purchase is accepted

#### Scenario: Amounts do not reconcile

- **WHEN** a purchase of 80.00 is submitted with expenses of 60.00 and 18.50
- **THEN** the system rejects the request
- **AND** the error states that the purchase amount is 80.00 while its expenses sum to 78.50

#### Scenario: Reconciliation is exact, not approximate

- **WHEN** a purchase of 10.00 is submitted with expenses of 3.33, 3.33 and 3.33
- **THEN** the system rejects the request because the expenses sum to 9.99

### Requirement: Monetary amounts are exact

All monetary amounts SHALL be stored and returned as exact decimal values with two decimal places of precision, and SHALL NOT be subject to binary floating-point rounding. Amounts SHALL be returned with the same precision they were accepted with.

#### Scenario: Precision is preserved

- **WHEN** an expense with unit price 1.7190 is recorded
- **THEN** reading that expense back returns unit price 1.7190

#### Scenario: Amounts cannot be negative

- **WHEN** a purchase or expense is submitted with a negative amount
- **THEN** the system rejects the request

### Requirement: Purchase time defaults to the start of the day

A purchase SHALL record the wall-clock date and time printed on the receipt or supplied by the user, without any timezone conversion. When the time of day is unknown, the system SHALL record 00:00:00 on the given date.

#### Scenario: Date and time supplied

- **WHEN** a purchase is recorded as occurring on 2026-08-19 at 14:03
- **THEN** the stored occurrence is 2026-08-19 14:03:00

#### Scenario: Only a date supplied

- **WHEN** a purchase is recorded as occurring on 2026-08-19 with no time
- **THEN** the stored occurrence is 2026-08-19 00:00:00

#### Scenario: No timezone conversion is applied

- **WHEN** a purchase occurring on 2026-08-19 at 00:00 is recorded from a client in any timezone
- **THEN** the stored occurrence is 2026-08-19 00:00:00 regardless of the timezone of the client
- **AND** the purchase appears in a report for 2026-08-19

### Requirement: Expense line detail

Each expense SHALL carry a description, a quantity, an amount and a unit. A description SHALL be at most 200 characters after surrounding whitespace is removed, and an expense whose description exceeds that SHALL be rejected rather than truncated. A unit SHALL be established, in this order, by the unit code the caller supplies, by a unit matched while extracting the line, or by the line's printed unit text matching an active unit's code or alias; an expense that establishes none of these SHALL be rejected, and the rejection SHALL name the line at fault. Each expense MAY carry a unit price and a category. Quantity SHALL default to 1 when not supplied and SHALL NOT be null. Quantity SHALL support fractional values to at least three decimal places.

Expenses already recorded without a unit SHALL remain readable and SHALL NOT be altered by this rule; it governs what may be newly recorded.

#### Scenario: Quantity defaults to one

- **WHEN** an expense is recorded without a quantity
- **THEN** the stored expense has quantity 1

#### Scenario: Fractional quantity

- **WHEN** an expense of 0.482 kg of bananas at 2.19 per kg for 1.06 is recorded
- **THEN** the stored expense has quantity 0.482, unit kg, unit price 2.19 and amount 1.06

#### Scenario: Quantity and unit price need not multiply to the amount

- **WHEN** an expense with quantity 3, unit price 0.333 and amount 1.00 is recorded
- **THEN** the expense is accepted
- **AND** the amount 1.00 is treated as authoritative

#### Scenario: An expense without a unit is rejected

- **WHEN** a purchase is recorded whose expense line supplies no unit code, was matched to no unit, and carries no printed unit text that matches a code or alias
- **THEN** the system rejects the request and reports that the line requires a unit
- **AND** the report names which line it is
- **AND** no purchase is created

#### Scenario: A unit matched during extraction satisfies the rule

- **WHEN** a capture is confirmed whose candidate line carries no unit code but was matched to a unit while extracting
- **THEN** the expense is accepted with that matched unit

#### Scenario: Printed unit text alone satisfies the rule

- **WHEN** a purchase is recorded whose expense line supplies no unit code but carries the printed unit text "KOM", and "kom" is an alias of PCS
- **THEN** the expense is accepted with the unit PCS and the printed text "KOM"

#### Scenario: A supplied unit code overrides the printed text

- **WHEN** an expense line supplies the unit code PACK and carries the printed unit text "kom", which is an alias of PCS
- **THEN** the expense is recorded with the unit PACK

#### Scenario: A description at the limit is accepted

- **WHEN** an expense is recorded with a description of exactly 200 characters
- **THEN** the expense is accepted with that description stored whole

#### Scenario: An over-long description is rejected

- **WHEN** an expense is recorded with a description of 201 characters
- **THEN** the system rejects the request and reports that the description is too long
- **AND** no purchase is created
- **AND** nothing is stored truncated

#### Scenario: Existing unit-less expenses stay readable

- **WHEN** a purchase recorded before this rule holds an expense with no unit
- **THEN** reading that purchase returns the expense unchanged

### Requirement: Duplicate purchase submissions are absorbed

Adding a purchase whose occurrence and amount both match an existing purchase of the same user SHALL NOT create a second purchase. The system SHALL instead return the existing purchase as a successful outcome, distinguishable from a newly created one. A purchase belonging to another user SHALL never be matched or returned. This guard protects against repeated submission of the same request; it is not a semantic search for similar purchases.

#### Scenario: Same purchase submitted twice

- **WHEN** a purchase occurring 2026-08-19 14:03 for 12.40 is recorded
- **AND** an identical request is submitted again
- **THEN** the second request succeeds
- **AND** it returns the purchase created by the first request
- **AND** the result indicates that the purchase already existed
- **AND** exactly one purchase exists

#### Scenario: Concurrent duplicate submissions

- **WHEN** two identical purchase requests are submitted at the same time
- **THEN** exactly one purchase is created
- **AND** both requests succeed and return the same purchase

#### Scenario: Expenses of a duplicate submission are ignored

- **WHEN** a purchase occurring 2026-08-19 14:03 for 12.40 already exists with one expense
- **AND** a request with the same occurrence and amount but different expenses is submitted
- **THEN** the existing purchase is returned unchanged
- **AND** its expenses are not replaced or appended to

#### Scenario: Differing amount is not a duplicate

- **WHEN** a purchase occurring 2026-08-19 14:03 for 12.40 exists
- **AND** a purchase occurring 2026-08-19 14:03 for 12.50 is submitted
- **THEN** a second purchase is created

#### Scenario: Differing occurrence is not a duplicate

- **WHEN** a purchase occurring 2026-08-19 14:03 for 12.40 exists
- **AND** a purchase occurring 2026-08-19 15:20 for 12.40 is submitted
- **THEN** a second purchase is created

#### Scenario: Two identical same-day purchases with unknown times

- **WHEN** a purchase occurring 2026-08-19 with no time for 2.90 exists
- **AND** a second genuinely different purchase occurring 2026-08-19 with no time for 2.90 is submitted
- **THEN** the existing purchase is returned instead of a new one
- **AND** the user is able to record the second purchase by supplying a time of day, or by adding it as a further expense within the existing purchase

#### Scenario: Another user's identical purchase is not a duplicate

- **WHEN** `owner@example.com` has a purchase occurring 2026-08-19 14:03 for 12.40
- **AND** `friend@example.com` submits a purchase occurring 2026-08-19 14:03 for 12.40
- **THEN** a new purchase is created for `friend@example.com`
- **AND** `owner@example.com`'s purchase is neither returned nor changed

### Requirement: Purchases can be retrieved and listed

The system SHALL allow retrieving a single purchase together with its expenses, and listing purchases filtered by an occurrence date range. Listings SHALL be ordered by occurrence, most recent first, and SHALL be pageable.

#### Scenario: Retrieve a purchase

- **WHEN** a purchase is requested by its identifier
- **THEN** the purchase is returned with all of its expenses

#### Scenario: Retrieve a purchase that does not exist

- **WHEN** a purchase is requested by an identifier that does not exist
- **THEN** the system reports that it was not found

#### Scenario: List by date range

- **WHEN** purchases occurring between 2026-08-01 and 2026-08-31 are requested
- **THEN** only purchases whose occurrence falls within that range are returned
- **AND** they are ordered from most recent to oldest

### Requirement: A purchase records where it was made

A purchase MAY name the merchant it was made at. Where a merchant is named, the system SHALL retain the merchant text exactly as supplied or as printed on the receipt, in addition to any dictionary merchant it was matched to. Merchant text SHALL be retained whether or not a match was found, and a later match SHALL NOT erase it. A purchase without a merchant SHALL be valid.

#### Scenario: Purchase with a matched merchant

- **WHEN** a purchase is recorded naming a merchant that resolves to a known dictionary entry
- **THEN** the purchase reports that merchant
- **AND** the merchant text as supplied is also retained

#### Scenario: Purchase with an unmatched merchant

- **WHEN** a purchase is recorded naming "AROMA" and no dictionary merchant matches
- **THEN** the purchase is accepted
- **AND** the verbatim text "AROMA" is retained
- **AND** the purchase reports no dictionary merchant

#### Scenario: Matching later does not erase merchant text

- **WHEN** a purchase holding only verbatim merchant text is later matched to a dictionary merchant
- **THEN** the verbatim text is still retained

#### Scenario: Purchase with no merchant

- **WHEN** a purchase is recorded with no merchant
- **THEN** the purchase is accepted and reports no merchant

#### Scenario: Merchant does not affect the duplicate guard

- **WHEN** a purchase occurring 2026-08-24 12:50:08 for 8.48 at merchant A exists
- **AND** a purchase with the same occurrence and amount at merchant B is submitted
- **THEN** the existing purchase is returned unchanged
- **AND** its merchant is not replaced

### Requirement: An expense line records what it would have cost

An expense MAY carry a list unit price and a discount amount, recording what the item normally costs and how much was taken off. Both SHALL be optional, and SHALL be absent together when the source recorded no discount. A discount amount SHALL be a non-negative magnitude, never a negative monetary value. Neither value SHALL participate in reconciliation, and the system SHALL NOT recompute the expense amount from them.

#### Scenario: Discounted line

- **WHEN** an expense is recorded with amount 4.49, list unit price 8.50 and discount amount 4.01
- **THEN** all three values are retained and returned unchanged

#### Scenario: Discount does not affect reconciliation

- **WHEN** a purchase of 8.48 is submitted with expenses of 4.49 and 3.99, both carrying discounts
- **THEN** the purchase is accepted
- **AND** reconciliation considers only the amounts 4.49 and 3.99

#### Scenario: Amount is not recomputed from list price and discount

- **WHEN** an expense is recorded with amount 4.49, list unit price 8.50 and discount amount 4.00
- **THEN** the expense is accepted with amount 4.49
- **AND** the amount is not adjusted to 4.50

#### Scenario: Discount percentage is derived, not stored

- **WHEN** an expense with list unit price 8.50 and discount amount 4.01 is retrieved
- **THEN** a discount percentage of 47.18 is reported
- **AND** submitting a discount percentage in place of a discount amount is rejected

#### Scenario: Absence of a discount is distinguishable from a zero discount

- **WHEN** one expense is recorded with no discount and another with a discount amount of 0.00
- **THEN** the first reports no discount
- **AND** the second reports a discount of 0.00

#### Scenario: Negative discount is rejected

- **WHEN** an expense is submitted with a discount amount of -4.01
- **THEN** the system rejects the request

#### Scenario: Savings are reported for a purchase

- **WHEN** a purchase containing expenses with discounts of 4.01 and 3.51 is retrieved
- **THEN** the purchase reports a total saving of 7.52

### Requirement: Saving an expense line teaches a unit alias

When an expense line is saved carrying printed unit text and a unit, and the printed text in normalised form is neither an active or inactive unit's code nor an existing alias, the system SHALL record that normalised text as an alias of the line's unit. This SHALL apply however the line is saved: recorded directly, confirmed from a purchase's extraction candidates, confirmed from a capture, or saved in a revision of the purchase, subject for a revision to the rule that it teaches only pairings the purchase did not carry. The alias SHALL be recorded in the same operation as the expense, so that it exists if and only if the expense was saved. Learning SHALL NOT change an existing alias: where the printed text already maps to a different unit, the line SHALL keep the unit it was saved with, and the alias SHALL keep the unit it had. Where two lines of one save carry the same unknown text with different units, the earlier line SHALL decide the alias. Learning SHALL NOT occur for printed text that normalises to nothing, SHALL NOT occur when no unit is saved, and SHALL NOT occur for a line saved with an inferred unit left as inferred. A caller marks a line's unit as inferred; doing so changes only whether the line teaches an alias, never which unit it is saved with or whether it is accepted.

No expense recorded before this rule SHALL be re-matched or altered by it.

#### Scenario: An unknown spelling is learned

- **WHEN** a capture is confirmed whose line carries the printed unit text "KD", which matches no code or alias, and the user chose the unit PCS for it
- **THEN** the expense is recorded with the unit PCS and the printed text "KD"
- **AND** "kd" is from then on an alias of PCS

#### Scenario: Learning applies to direct recording

- **WHEN** a purchase is recorded directly with a line carrying the unit code PACK and the printed unit text "kut", which matches no code or alias
- **THEN** "kut" becomes an alias of PACK

#### Scenario: A known alias is not overridden

- **WHEN** "kom" is an alias of PCS
- **AND** a line carrying the printed unit text "KOM" is saved with the unit PACK
- **THEN** the expense is recorded with the unit PACK
- **AND** "kom" is still an alias of PCS

#### Scenario: A matched unit teaches nothing

- **WHEN** a line whose printed unit text "KOM" matched PCS through its alias is confirmed with PCS
- **THEN** no alias is added or changed

#### Scenario: A code teaches nothing

- **WHEN** a line carrying the printed unit text "kg." is saved with the unit PCS
- **THEN** no alias "kg" is created, because "kg" is the code of the unit KG

#### Scenario: The earlier line decides within one save

- **WHEN** a purchase is saved whose first line carries "zz" with PCS and whose second line carries "zz" with PACK, and "zz" matched nothing
- **THEN** "zz" becomes an alias of PCS
- **AND** the second line is still recorded with PACK

#### Scenario: A rejected save teaches nothing

- **WHEN** a purchase carrying a line with an unknown printed unit text and a chosen unit is rejected because its lines do not reconcile
- **THEN** no alias is created

#### Scenario: History is not re-matched

- **WHEN** an expense was recorded before this change with the printed unit text "KD" and no unit
- **AND** the alias "kd" is then learned or added
- **THEN** that expense still carries no unit

#### Scenario: An inferred unit confirmed untouched teaches nothing

- **WHEN** a capture is confirmed whose line carries the printed unit text "Pfand", which matches no code or alias, with the unit PCS inferred from its quantity and left as inferred
- **THEN** the expense is recorded with the unit PCS and the printed text "Pfand"
- **AND** no alias "pfand" is created

#### Scenario: An inferred unit confirmed unedited from candidates teaches nothing

- **WHEN** a purchase's extraction candidates are confirmed without edited lines, and a line carries the printed unit text "LIT" with the inferred unit KG
- **THEN** the expense is recorded with the unit KG
- **AND** no alias "lit" is created

#### Scenario: A unit chosen in place of an inferred one is learned

- **WHEN** a capture is confirmed whose line carries the printed unit text "LIT", which matches no code or alias, and the user replaced the inferred unit KG with L
- **THEN** the expense is recorded with the unit L
- **AND** "lit" is from then on an alias of L

#### Scenario: Marking a unit as inferred does not supply one

- **WHEN** a purchase is recorded directly with a line marked as carrying an inferred unit but supplying no unit code and no printed text that matches
- **THEN** the system rejects the request and reports that the line requires a unit

### Requirement: The number of recorded purchases can be read

The system SHALL report how many purchases the caller's ledger currently holds, across all dates, without listing them. Purchases belonging to other users SHALL NOT be counted. Reading the count SHALL NOT change stored data.

#### Scenario: Counting a populated ledger

- **WHEN** the ledger holds 12 purchases spread over several months
- **AND** the number of purchases is requested
- **THEN** 12 is reported

#### Scenario: Counting an empty ledger

- **WHEN** no purchases have been recorded
- **AND** the number of purchases is requested
- **THEN** 0 is reported

#### Scenario: Another user's purchases are not counted

- **WHEN** `owner@example.com` has 12 purchases and `friend@example.com` has 3
- **AND** `friend@example.com` requests the number of purchases
- **THEN** 3 is reported

### Requirement: The ledger can be cleared of all purchases

The system SHALL allow every purchase of the caller to be deleted in one operation, together with its expense lines, merchant text, discounts, fiscal identity and receipt reference. Clearing SHALL be all-or-nothing and SHALL report how many purchases it deleted. Purchases of other users, categories, units, unit aliases, merchants and users SHALL NOT be changed by a clear.

#### Scenario: Clearing a populated ledger

- **WHEN** the ledger holds 12 purchases and a clear expecting 12 is requested
- **THEN** 12 purchases are reported as deleted
- **AND** listing purchases over any date range returns nothing
- **AND** retrieving any of the former purchases by its identifier reports that it was not found

#### Scenario: Reference data survives a clear

- **WHEN** the ledger is cleared
- **THEN** every category, unit, unit alias and merchant that existed before the clear still exists, unchanged
- **AND** an alias learned while recording a now-deleted purchase is still present

#### Scenario: Clearing an empty ledger

- **WHEN** no purchases have been recorded and a clear expecting 0 is requested
- **THEN** the clear succeeds and reports 0 purchases deleted

#### Scenario: An interrupted clear deletes nothing

- **WHEN** a clear fails before it completes
- **THEN** every purchase that existed before the clear still exists with all of its expenses

#### Scenario: Another user's purchases survive a clear

- **WHEN** `owner@example.com` has 12 purchases and `friend@example.com` has 3
- **AND** `friend@example.com` clears expecting 3
- **THEN** 3 purchases are reported as deleted
- **AND** `owner@example.com` still has all 12

### Requirement: A clear must state how many purchases it expects to delete

A request to clear the ledger SHALL carry the number of the caller's purchases it expects to delete. A request without it SHALL be rejected as a validation failure. A request whose expected number differs from the number of purchases the caller holds SHALL be rejected as a conflict that reports the current number. A rejected clear SHALL delete nothing.

#### Scenario: No expected number is given

- **WHEN** a clear is requested without an expected number
- **THEN** it is rejected as a validation failure naming the missing value
- **AND** no purchase is deleted

#### Scenario: The ledger changed since it was counted

- **WHEN** the ledger held 12 purchases when counted
- **AND** a 13th purchase is recorded
- **AND** a clear expecting 12 is then requested
- **THEN** it is rejected as a conflict reporting that the ledger now holds 13
- **AND** no purchase is deleted

#### Scenario: A negative expected number

- **WHEN** a clear expecting -1 is requested
- **THEN** it is rejected as a validation failure
- **AND** no purchase is deleted

#### Scenario: Another user recording does not block a clear

- **WHEN** `friend@example.com` counted 3 purchases
- **AND** `owner@example.com` then records a purchase
- **AND** `friend@example.com` clears expecting 3
- **THEN** the clear succeeds and reports 3 purchases deleted

### Requirement: The duplicate guard does not see cleared purchases

After a clear, a submission matching the occurrence and amount of a purchase that was deleted SHALL create a new purchase rather than being absorbed as a duplicate.

#### Scenario: Re-recording a cleared purchase

- **WHEN** a purchase occurring 2026-08-19 10:15 for 23.40 is recorded
- **AND** the ledger is cleared
- **AND** a purchase occurring 2026-08-19 10:15 for 23.40 is submitted again
- **THEN** a new purchase is created rather than an existing one returned

### Requirement: A purchase can be revised as a whole

The system SHALL allow a recorded purchase to be revised by supplying its occurrence, amount, merchant and expense lines in full, replacing those it held. The revised purchase SHALL satisfy every rule that recording does, reconciliation included, and a revision that breaks one SHALL change nothing. A revision SHALL NOT change the purchase's identifier, receipt image or fiscal identity. Omitting the merchant SHALL leave the purchase with none.

#### Scenario: Revising lines and amount together

- **WHEN** a purchase for 12.40 with one line of 12.40 is revised to 13.10 with lines of 10.00 and 3.10
- **THEN** retrieving the purchase returns the amount 13.10 and exactly those two lines
- **AND** its identifier is unchanged

#### Scenario: A revision that does not reconcile changes nothing

- **WHEN** a purchase is revised to the amount 13.10 with lines summing to 12.40
- **THEN** the revision is rejected as not reconciling
- **AND** the purchase still holds its previous amount and lines

#### Scenario: Revising the occurrence

- **WHEN** a purchase occurring 2026-08-19 14:03 is revised to occur on 2026-08-18 with no time
- **THEN** it occurs at the start of 2026-08-18

#### Scenario: Revising the merchant

- **WHEN** a purchase with no merchant is revised with the merchant text "IDEA" and a tax identification number
- **THEN** the purchase records that merchant, resolved as it would be when recording

#### Scenario: Omitting the merchant removes it

- **WHEN** a purchase recorded with a merchant is revised without one
- **THEN** the purchase carries no merchant

#### Scenario: Receipt and fiscal identity survive a revision

- **WHEN** a purchase carrying a receipt image and a fiscal identity is revised
- **THEN** it still carries the same receipt image and fiscal identity

#### Scenario: A fiscal-backed amount can be revised

- **WHEN** a purchase whose fiscal invoice total is 25.00 is revised to the amount 24.50 with reconciling lines
- **THEN** the revision succeeds and the purchase's amount is 24.50

#### Scenario: Revising a purchase that does not exist

- **WHEN** a revision names an identifier that does not exist
- **THEN** the system reports that it was not found

#### Scenario: Repeating a revision

- **WHEN** the same revision is applied twice
- **THEN** both succeed and the purchase is as the first left it

### Requirement: A revision may not duplicate another purchase

A revision whose occurrence and amount match a different existing purchase of the same user SHALL be rejected, and the rejection SHALL identify that other purchase. Unlike recording, a revision SHALL NOT be absorbed into the matching purchase. A revision that keeps the purchase's own occurrence and amount SHALL NOT be treated as a duplicate of itself. A purchase of another user SHALL NOT cause a rejection.

#### Scenario: A revision collides with another purchase

- **WHEN** purchases A at 2026-08-19 14:03 for 12.40 and B at 2026-08-19 15:20 for 12.40 exist
- **AND** B is revised to occur at 2026-08-19 14:03 for 12.40
- **THEN** the revision is rejected
- **AND** the rejection identifies purchase A
- **AND** B is unchanged

#### Scenario: Keeping its own occurrence and amount

- **WHEN** a purchase is revised with its existing occurrence and amount and different lines
- **THEN** the revision succeeds

#### Scenario: Matching another user's purchase is not a collision

- **WHEN** `owner@example.com` has a purchase at 2026-08-19 14:03 for 12.40
- **AND** `friend@example.com` revises their own purchase to occur at 2026-08-19 14:03 for 12.40
- **THEN** the revision succeeds

### Requirement: A single purchase can be deleted

The system SHALL allow one purchase to be deleted by its identifier, together with its expense lines, merchant text, discounts, fiscal identity and receipt reference. Categories, units, unit aliases and merchants SHALL NOT be changed by a delete. Deleting a purchase that does not exist SHALL be reported as not found.

#### Scenario: Deleting a purchase

- **WHEN** a purchase is deleted
- **THEN** retrieving it reports that it was not found
- **AND** it no longer appears in any listing or in the count of purchases

#### Scenario: Other purchases are untouched

- **WHEN** one of three purchases is deleted
- **THEN** the other two remain with all of their expenses

#### Scenario: Reference data survives a delete

- **WHEN** a purchase whose recording taught a unit alias and matched a merchant is deleted
- **THEN** that alias and that merchant still exist

#### Scenario: Deleting twice

- **WHEN** a purchase is deleted and the same delete is requested again
- **THEN** the second request reports that it was not found
- **AND** nothing else changes

### Requirement: The duplicate guard does not see a deleted purchase

After a purchase is deleted, a submission or revision matching its occurrence and amount SHALL NOT be treated as a duplicate of it.

#### Scenario: Re-recording a deleted purchase

- **WHEN** a purchase occurring 2026-08-19 10:15 for 23.40 is recorded and then deleted
- **AND** a purchase occurring 2026-08-19 10:15 for 23.40 is submitted
- **THEN** a new purchase is created

### Requirement: A revision teaches only pairings the purchase did not carry

When a purchase is revised, alias learning SHALL consider only those lines whose printed unit text and unit, taken together, were not already carried by a line of that purchase before the revision. Saving a purchase back as it was SHALL teach nothing, so a unit that was inferred when the purchase was recorded does not become an alias by being saved again.

#### Scenario: An unchanged pairing teaches nothing

- **WHEN** a purchase holds a line with the printed unit text "Pfand" and the unit PCS, and "pfand" is no alias
- **AND** the purchase is revised with that line unchanged
- **THEN** no alias "pfand" is created

#### Scenario: A changed unit is learned

- **WHEN** a purchase holds a line with the printed unit text "LIT" and the unit KG, and "lit" is no alias
- **AND** the purchase is revised with that line's unit changed to L
- **THEN** "lit" is from then on an alias of L

### Requirement: Listings can be limited to purchases needing review

Listing purchases SHALL accept an extraction state to filter by, alone or together with an occurrence date range. With a state and no date range, every purchase in that state SHALL be listed, whenever it occurred, in the usual order and pages.

#### Scenario: Listing every purchase that needs review

- **WHEN** one purchase in NeedsReview occurred last month and another this month, and a third this month is Extracted
- **AND** purchases in NeedsReview are listed with no date range
- **THEN** exactly the two NeedsReview purchases are returned, most recent first

#### Scenario: Combining state and dates

- **WHEN** purchases in NeedsReview occurring in the current month are listed
- **THEN** only those in NeedsReview that occurred in the current month are returned

### Requirement: A purchase belongs to the user who recorded it

Every purchase SHALL belong to exactly one user: the user whose request recorded it, directly or by confirming a capture. Its expense lines, receipt reference and fiscal invoice SHALL belong to that user through the purchase. A revision SHALL NOT change a purchase's owner.

#### Scenario: Recording assigns the caller

- **WHEN** `friend@example.com` records a purchase
- **THEN** the purchase belongs to `friend@example.com`

#### Scenario: Confirming a capture assigns the caller

- **WHEN** `friend@example.com` confirms a capture
- **THEN** the purchase created belongs to `friend@example.com`

### Requirement: Another user's purchase does not exist for the caller

Retrieving, revising, deleting or reviewing a purchase that belongs to another user SHALL be answered exactly as for a purchase that does not exist, and SHALL change nothing. Listings SHALL contain only the caller's purchases.

#### Scenario: Retrieving another user's purchase

- **WHEN** purchase 42 belongs to `owner@example.com`
- **AND** `friend@example.com` requests purchase 42
- **THEN** the system reports that it was not found

#### Scenario: Deleting another user's purchase

- **WHEN** purchase 42 belongs to `owner@example.com`
- **AND** `friend@example.com` deletes purchase 42
- **THEN** the system reports that it was not found
- **AND** purchase 42 still exists for `owner@example.com`

#### Scenario: Listing shows only one's own purchases

- **WHEN** `owner@example.com` and `friend@example.com` each have purchases in August 2026
- **AND** `friend@example.com` lists August 2026
- **THEN** only `friend@example.com`'s purchases are returned
