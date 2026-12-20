# Spec Delta

## ADDED Requirements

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

A revision whose occurrence and amount match a different existing purchase SHALL be rejected, and the rejection SHALL identify that other purchase. Unlike recording, a revision SHALL NOT be absorbed into the matching purchase. A revision that keeps the purchase's own occurrence and amount SHALL NOT be treated as a duplicate of itself.

#### Scenario: A revision collides with another purchase

- **WHEN** purchases A at 2026-08-19 14:03 for 12.40 and B at 2026-08-19 15:20 for 12.40 exist
- **AND** B is revised to occur at 2026-08-19 14:03 for 12.40
- **THEN** the revision is rejected
- **AND** the rejection identifies purchase A
- **AND** B is unchanged

#### Scenario: Keeping its own occurrence and amount

- **WHEN** a purchase is revised with its existing occurrence and amount and different lines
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

## MODIFIED Requirements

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
