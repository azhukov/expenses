# Spec Delta

## ADDED Requirements

### Requirement: The ledger can be cleared from the settings screen

The settings screen SHALL offer a "Clear all" control, and the home screen SHALL NOT offer one. Activating it SHALL NOT delete anything by itself: it SHALL open a confirmation step. Where the ledger holds no purchases at all, the confirmation step SHALL say there is nothing to clear and SHALL offer no way to confirm.

#### Scenario: The control is reachable from settings

- **WHEN** the user is on the settings screen and the ledger holds purchases
- **THEN** a "Clear all" control is present

#### Scenario: The home screen offers no way to clear

- **WHEN** the user is on the home screen
- **THEN** no "Clear all" control is present
- **AND** a control leads to the settings screen

#### Scenario: Activating the control deletes nothing

- **WHEN** the user activates "Clear all"
- **THEN** a confirmation step is shown
- **AND** no request to clear the ledger has been sent

#### Scenario: Nothing to clear

- **WHEN** the ledger holds no purchases in any month and the user activates "Clear all"
- **THEN** the confirmation step states that there is nothing to clear
- **AND** offers no way to confirm a deletion

### Requirement: The review screen shows how the lines stand against the total

While the total amount is a number, the review screen SHALL show, beside the confirm action, the sum of the line amounts against the total, and in words whether the lines add up, how much is left to assign, or by how much they exceed it. A line with no amount SHALL count as nothing. The sum SHALL be exact to the cent. It SHALL NOT prevent confirming.

#### Scenario: The lines add up

- **WHEN** the total is 2.50 and the only line's amount is 2.50
- **THEN** the screen shows the lines at €2.50 of €2.50
- **AND** states that they add up

#### Scenario: The lines fall short

- **WHEN** the total is 43.50 and the lines' amounts are 41.20 and blank
- **THEN** the screen shows the lines at €41.20 of €43.50
- **AND** states that €2.30 is left

#### Scenario: The lines exceed the total

- **WHEN** the total is 2.50 and the only line's amount is 3.00
- **THEN** the screen states that the lines are €0.50 over

#### Scenario: Decimal amounts add up exactly

- **WHEN** the total is 0.30 and the lines' amounts are 0.10 and 0.20
- **THEN** the screen states that the lines add up

#### Scenario: A balance that does not add up does not block confirming

- **WHEN** the lines are €0.30 short of the total and every required value is valid
- **AND** the user confirms
- **THEN** the confirmation is sent to the ledger

#### Scenario: No balance without a total

- **WHEN** the total amount is blank or not a number
- **THEN** no balance is shown

### Requirement: The client follows the device's colour scheme

The client SHALL present a light appearance when the device is set to a light colour scheme and a dark appearance when it is set to dark, on every screen. Text, controls, and the attention and failure colours SHALL meet WCAG AA contrast in both.

#### Scenario: A device set to dark

- **WHEN** the client is opened on a device set to a dark colour scheme
- **THEN** every screen is shown with a dark page and light text

#### Scenario: A device set to light

- **WHEN** the client is opened on a device set to a light colour scheme
- **THEN** every screen is shown with a light page and dark text

#### Scenario: Contrast holds in both

- **WHEN** body text, secondary text, a primary control, an attention message and a failure message are measured against their backgrounds in either scheme
- **THEN** each meets WCAG AA contrast

### Requirement: The client respects a request for reduced motion

Where the device asks for reduced motion, the client SHALL present every change of state without animation.

#### Scenario: Reduced motion is requested

- **WHEN** the device asks for reduced motion and the review balance changes from an amount left to adding up
- **THEN** the new statement appears without animation

## MODIFIED Requirements

### Requirement: Recent purchases are listed for recognition

The home screen SHALL list the most recent purchases, most recent first, grouped under a heading for each day on which one occurred, so that a user can tell at a glance whether a purchase has already been recorded. Each entry SHALL identify the merchant, the amount and how many expense lines it carries, and SHALL indicate whether it carries a receipt — a receipt image, a fiscal identity, or both. When an entry occurred SHALL be stated by the heading of the day it is listed under. Entries SHALL be presented as information rather than as controls: they SHALL NOT be activatable and SHALL NOT present an affordance suggesting they are.

#### Scenario: Recent purchases are shown

- **WHEN** the home screen is opened and the ledger holds purchases
- **THEN** the most recent purchases are listed, most recent first
- **AND** each shows a merchant, an amount and its number of expense lines, under the heading of the day it occurred

#### Scenario: Purchases are grouped by day

- **WHEN** two purchases occurred today and one yesterday
- **THEN** the two are listed under a single "Today" heading and the third under a "Yesterday" heading
- **AND** no entry repeats its day

#### Scenario: A purchase carrying a receipt is distinguishable

- **WHEN** a listed purchase has a receipt image attached, a fiscal identity, or both
- **THEN** the entry indicates this
- **AND** an entry for a purchase with neither does not

#### Scenario: Entries are not controls

- **WHEN** an entry in the list is tapped
- **THEN** nothing happens
- **AND** the entry gave no indication that it could be activated

#### Scenario: An empty ledger

- **WHEN** the home screen is opened and no purchases have been recorded
- **THEN** the client states that nothing has been recorded yet
- **AND** the capture action is present

### Requirement: Amounts and dates are formatted for reading

The client SHALL present monetary amounts in euro with two decimal places, and SHALL present dates in a form a reader recognises rather than as a machine timestamp. Dates occurring today or yesterday SHALL be described in those terms rather than by their date. The client SHALL NOT alter, round or recompute an amount it was given; formatting SHALL affect presentation only.

#### Scenario: An amount is formatted

- **WHEN** a purchase amount is displayed
- **THEN** it is shown in euro with two decimal places

#### Scenario: A recent date is described in relative terms

- **WHEN** a purchase occurred today
- **THEN** it is listed under a heading that describes the day as today rather than by its date

#### Scenario: An older date is shown as a date

- **WHEN** a purchase occurred more than one day ago
- **THEN** it is listed under a heading that shows the date

#### Scenario: Formatting does not change values

- **WHEN** an amount is displayed and the same purchase is read from the ledger
- **THEN** the displayed value equals the stored value

### Requirement: Unit aliases can be managed from the client

The client SHALL provide a settings screen, reachable from the home screen, whose units section lists every active unit by display name and symbol together with its aliases. From that section the user SHALL be able to add an alias to a unit and remove an alias from a unit. A rejected change SHALL be reported beside the unit it concerns, in terms of the alias submitted, and SHALL leave the listing as it was. The section SHALL show the aliases as the ledger now holds them after every change, including aliases learned while confirming purchases.

#### Scenario: The units screen lists aliases

- **WHEN** the user opens the settings screen and the unit PCS has the aliases "kom" and "kd"
- **THEN** PCS is shown in the units section with its display name, its symbol and both aliases

#### Scenario: The units screen is reachable from home

- **WHEN** the user is on the home screen
- **THEN** a control leads to the settings screen

#### Scenario: The former units address still leads there

- **WHEN** the user opens the address the units screen used to have
- **THEN** the settings screen is shown

#### Scenario: Adding an alias

- **WHEN** the user adds the alias "kut" to the unit PACK
- **THEN** PACK is shown with "kut" among its aliases

#### Scenario: Removing an alias

- **WHEN** the user removes the alias "kd" from the unit PCS
- **THEN** PCS is no longer shown with "kd"

#### Scenario: A conflicting alias is reported in place

- **WHEN** the user adds "kom" to PACK while "kom" maps to PCS
- **THEN** the screen reports, beside PACK, that "kom" already belongs to Piece
- **AND** neither unit's aliases change

#### Scenario: A learned alias appears

- **WHEN** a purchase is confirmed that teaches the alias "kd" for PCS
- **AND** the user then opens the settings screen
- **THEN** PCS is shown with "kd"

#### Scenario: Aliases can be read when they cannot be changed

- **WHEN** the unit listing can be read but adding an alias fails because the ledger cannot be reached
- **THEN** the listing is still shown
- **AND** the failure is reported without discarding what the user typed

### Requirement: Clearing is confirmed against the number of purchases

The confirmation step SHALL state, before the user confirms, how many purchases will be deleted across all dates, that reference data is kept, and that the deletion cannot be undone. Confirming SHALL clear exactly that number. Cancelling SHALL send nothing and change nothing.

#### Scenario: The number to be deleted is shown

- **WHEN** the ledger holds 12 purchases, 3 of them this month, and the user activates "Clear all"
- **THEN** the confirmation states that 12 purchases will be deleted
- **AND** states that the deletion cannot be undone

#### Scenario: Confirming clears the ledger

- **WHEN** the user confirms the deletion of 12 purchases
- **THEN** the client asks the ledger to clear, expecting 12
- **AND** once the ledger reports success the confirmation closes
- **AND** the home screen, when the user returns to it, shows the empty-ledger state and a month total of zero

#### Scenario: Cancelling changes nothing

- **WHEN** the user cancels the confirmation
- **THEN** no clear is requested
- **AND** the home screen, when the user returns to it, shows the purchases exactly as before

#### Scenario: The count cannot be read

- **WHEN** the user activates "Clear all" and the number of purchases cannot be read
- **THEN** the confirmation reports that failure and offers no way to confirm
- **AND** the rest of the settings screen stays usable

### Requirement: A rejected clear is reported in the confirmation step

Where the ledger rejects or cannot be reached for a clear, the client SHALL report it in the confirmation step using the ledger's own message where it has one, and SHALL leave the ledger view as it was. Where the rejection reports that the count has changed, the confirmation SHALL show the new count and require the user to confirm again.

#### Scenario: Something was recorded meanwhile

- **WHEN** the confirmation shows 12 purchases and a 13th is recorded elsewhere before the user confirms
- **AND** the user confirms
- **THEN** nothing is deleted
- **AND** the confirmation now states that 13 purchases will be deleted and awaits a new confirmation

#### Scenario: The ledger cannot be reached

- **WHEN** the user confirms and the clear request fails to reach the ledger
- **THEN** the confirmation reports that the ledger could not be reached
- **AND** the purchases are still listed on the home screen when the user returns to it

### Requirement: A photograph is taken only when the code produces no invoice

Where the fiscal-capture endpoint returns Extracted or NeedsReview, the client SHALL present the
result for review and SHALL NOT ask for a photograph. Where it returns Failed, the client SHALL state
why the invoice could not be fetched, as the response's fiscal diagnosis reports it, and SHALL present
the photograph control. Where it cannot be reached, the client SHALL say so. Whenever the invoice
could not be fetched, the client SHALL also offer a "Technical details" disclosure, closed until the
user opens it, holding the QR code content that was read, and, where the diagnosis reports a request
sent to the fiscal site, that request's method, address and form fields, so that the user can tell a
wrong or misread code from a site that refused a well-formed request. The reason and the photograph
control SHALL be shown outside the disclosure. Where the diagnosis concerns missing parameters, the
client SHALL name them. Where a Failed fiscal capture reported fiscal identifiers, the photograph SHALL
be uploaded together with the payload that was read. Where it reported none, the photograph SHALL be
uploaded without it, so that an unrecognised code does not stop the ledger reading the photograph
itself. A response carrying no diagnosis SHALL be reported with the general statement that the
invoice could not be fetched.

#### Scenario: The invoice is fetched

- **WHEN** a fiscal capture returns Extracted or NeedsReview
- **THEN** the candidates are presented for review
- **AND** no photograph is asked for

#### Scenario: The invoice is not fetched

- **WHEN** a fiscal capture returns Failed having reported fiscal identifiers, with a diagnosis that the verification service was unreachable
- **THEN** the screen states that the fiscal service could not be reached and presents the photograph control
- **AND** the photograph taken is uploaded together with the payload that was read

#### Scenario: The verification service refused or answered unreadably

- **WHEN** a fiscal capture returns Failed with a diagnosis that the service refused the request, has no record, or answered in a shape that could not be read
- **THEN** the screen states that specific reason, including the status for a refusal
- **AND** presents the photograph control

#### Scenario: The code was not a fiscal code

- **WHEN** a fiscal capture returns Failed with a diagnosis that the payload is not a fiscal code
- **THEN** the screen states that the scanned code is not a fiscal receipt code and offers the text that was read under "Technical details"
- **AND** the photograph control is presented
- **AND** the photograph taken is uploaded without the payload

#### Scenario: The evidence is folded away until asked for

- **WHEN** a fiscal capture returns Failed
- **THEN** a closed "Technical details" disclosure is shown below the reason
- **AND** the QR code content is not visible until the user opens it
- **AND** the reason and the photograph control are visible without opening it

#### Scenario: The QR code content and the fiscal site request are shown

- **WHEN** a fiscal capture returns Failed with a diagnosis reporting the request sent to the fiscal site
- **AND** the user opens "Technical details"
- **THEN** the disclosure shows the QR code content that was read
- **AND** it shows the request's method and address, and each form field it carried

#### Scenario: No request is shown where the fiscal site was not asked

- **WHEN** a fiscal capture returns Failed with a diagnosis reporting no request, or with no diagnosis
- **AND** the user opens "Technical details"
- **THEN** the disclosure shows the QR code content that was read
- **AND** it shows no fiscal site request

#### Scenario: The fiscal code was incomplete

- **WHEN** a fiscal capture returns Failed with a diagnosis that verification parameters are missing
- **THEN** the screen names the missing parameters and offers the text that was read under "Technical details"
- **AND** the photograph control is presented

#### Scenario: The fiscal capture cannot be reached

- **WHEN** the fiscal-capture request fails before a response is received
- **THEN** the screen reports that the ledger could not be reached
- **AND** offers to retry the same payload
- **AND** offers the photograph control

## REMOVED Requirements

### Requirement: The ledger can be cleared from the home screen

**Reason**: "Clear all" sat in the same row as Export, at the same size and weight, one mistaken tap away from an irreversible action. Clearing is rare and does not belong on the screen that exists for capturing.

**Migration**: Replaced by "The ledger can be cleared from the settings screen". The confirmation step, its count check and its messages are unchanged; the control is reached through Settings on the home screen.
