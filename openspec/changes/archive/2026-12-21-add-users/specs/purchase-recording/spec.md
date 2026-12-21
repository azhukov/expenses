# Spec Delta

## ADDED Requirements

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

## MODIFIED Requirements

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
