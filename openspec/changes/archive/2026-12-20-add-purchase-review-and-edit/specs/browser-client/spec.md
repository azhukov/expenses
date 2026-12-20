# Spec Delta

## ADDED Requirements

### Requirement: A purchase can be opened from the list

Activating an entry in the recent list or the review queue SHALL open a purchase screen for that purchase. The screen SHALL show its date, merchant, amount, extraction state where it has one, and every expense line with its description, quantity, unit, category and amount. Where the purchase carries a receipt image, the screen SHALL show it. The OS back gesture SHALL return to the list it came from.

#### Scenario: Opening a purchase

- **WHEN** the user activates an entry in the recent list
- **THEN** the purchase screen shows that purchase's date, merchant, amount and lines

#### Scenario: The receipt image is shown

- **WHEN** the opened purchase carries a receipt image
- **THEN** the image is shown on the purchase screen
- **AND** a purchase with only a fiscal identity shows no image and no empty space for one

#### Scenario: Going back

- **WHEN** the user opened a purchase from the review queue and goes back
- **THEN** the review queue is shown

### Requirement: A purchase that cannot be read is reported on its screen

Where the purchase screen cannot read its purchase, it SHALL say so and offer a retry, and SHALL say plainly when the purchase no longer exists.

#### Scenario: The purchase no longer exists

- **WHEN** the purchase screen is opened for a purchase that has been deleted
- **THEN** the screen states that the purchase no longer exists
- **AND** offers a way back to the home screen

#### Scenario: The ledger cannot be reached

- **WHEN** the purchase cannot be read for any other reason
- **THEN** the screen reports the failure and offers a retry

### Requirement: A saved purchase can be edited

The purchase screen SHALL offer Edit, which opens the purchase's date, amount, merchant and lines in the same form used to review a capture, filled from the saved purchase. The form SHALL apply the same rules as the capture review: it refuses an incomplete purchase, marks invalid values on the inputs at fault, and shows how the lines stand against the total. Saving SHALL revise the purchase and return to the purchase screen showing the result. Cancelling SHALL send nothing.

#### Scenario: The form starts from the saved purchase

- **WHEN** the user activates Edit on a purchase
- **THEN** the form holds that purchase's date, amount, merchant and lines

#### Scenario: Saving an edit

- **WHEN** the user changes a line's category and saves
- **THEN** the purchase is revised
- **AND** the purchase screen shows the new category

#### Scenario: An incomplete edit is refused

- **WHEN** the user removes every line and saves
- **THEN** no revision is sent
- **AND** the form states that at least one expense line is required

#### Scenario: Cancelling an edit

- **WHEN** the user changes values and cancels
- **THEN** no revision is sent
- **AND** the purchase screen shows the purchase as it was

### Requirement: A rejected edit is reported in place

Where the ledger rejects a revision, the form SHALL stay open with the user's values intact and state why. Where the revision collided with another purchase, the form SHALL say that a purchase with that date, time and amount already exists and SHALL offer to open it.

#### Scenario: A collision is reported

- **WHEN** the ledger rejects a revision because another purchase has the same date, time and amount
- **THEN** the form remains open with the user's values
- **AND** states that such a purchase already exists, with a way to open it

#### Scenario: Any other rejection

- **WHEN** the ledger rejects a revision for any other reason
- **THEN** the form remains open with the user's values and reports the reason

### Requirement: A purchase needing review can be accepted unchanged

Where the opened purchase is in NeedsReview, the purchase screen SHALL say why it needs checking and SHALL offer "Looks right", which marks it reviewed without changing it. Afterwards the screen SHALL show the purchase as reviewed and SHALL no longer offer the action. A purchase in any other state SHALL NOT offer it.

#### Scenario: Accepting a purchase

- **WHEN** the user activates "Looks right" on a purchase in NeedsReview
- **THEN** the purchase is marked reviewed
- **AND** the screen shows it as reviewed and no longer offers "Looks right"

#### Scenario: Not offered when nothing needs review

- **WHEN** a purchase in Extracted, Failed or Reviewed, or one with no extraction state, is opened
- **THEN** "Looks right" is not offered

### Requirement: A purchase can be deleted after confirmation

The purchase screen SHALL offer Delete. Activating it SHALL ask for confirmation, stating the purchase's date, merchant and amount and that the deletion cannot be undone. Confirming SHALL delete the purchase and return to the screen the purchase was opened from, which no longer lists it. Cancelling SHALL send nothing. A rejected delete SHALL be reported in the confirmation step.

#### Scenario: Confirming a delete

- **WHEN** the user activates Delete and confirms
- **THEN** the purchase is deleted
- **AND** the screen it was opened from no longer lists it

#### Scenario: Cancelling a delete

- **WHEN** the user activates Delete and cancels
- **THEN** no delete is requested and the purchase screen is unchanged

#### Scenario: A delete fails

- **WHEN** the ledger cannot be reached when the user confirms a delete
- **THEN** the confirmation step reports the failure and the purchase is still shown

### Requirement: The review queue lists every purchase needing review

The client SHALL have a review queue listing every purchase in NeedsReview, whenever it occurred, most recent first, grouped by day in the same way as the recent list. Entries SHALL open the purchase screen. When nothing needs review, the queue SHALL say so and offer a way back to the home screen.

#### Scenario: Purchases from several months

- **WHEN** one purchase from last month and two from this month are in NeedsReview
- **THEN** the queue lists all three, most recent first

#### Scenario: A reviewed purchase leaves the queue

- **WHEN** the user opens a purchase from the queue, edits and saves it or accepts it as it is, and goes back
- **THEN** the queue no longer lists it

#### Scenario: An empty queue

- **WHEN** the queue is opened and nothing needs review
- **THEN** it states that nothing needs review

### Requirement: Recent purchases are listed and open their purchase

The home screen SHALL list the most recent purchases, most recent first, under a heading for each day on which one occurred. Each entry SHALL show the merchant, the amount and its number of expense lines, and SHALL indicate whether it carries a receipt image, a fiscal identity or both. The day SHALL be stated only by the heading. Each entry SHALL be a link to that purchase's screen, operable from the keyboard.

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

#### Scenario: Entries open the purchase

- **WHEN** an entry in the list is activated by tap or keyboard
- **THEN** the purchase screen for that purchase opens

#### Scenario: An empty ledger

- **WHEN** the home screen is opened and no purchases have been recorded
- **THEN** the client states that nothing has been recorded yet
- **AND** the capture action is present

## MODIFIED Requirements

### Requirement: Receipts needing review are surfaced

Where the ledger holds purchases in the NeedsReview extraction state, whenever they occurred, the home screen SHALL report how many and SHALL let the user open the review queue from that report, so that unfinished work is not silently forgotten. Where there are none, the client SHALL show nothing in its place rather than a zero.

#### Scenario: Purchases needing review exist

- **WHEN** the ledger holds purchases whose receipts need review, including one from an earlier month
- **THEN** the home screen reports how many there are, counting that one
- **AND** activating the report opens the review queue

#### Scenario: Nothing needs review

- **WHEN** no purchase in the ledger has a receipt needing review
- **THEN** no such report appears on the screen

## REMOVED Requirements

### Requirement: Recent purchases are listed for recognition

**Reason**: Entries were deliberately inert because there was no purchase screen to open. There is one now, so every entry links to it.

**Migration**: Replaced by "Recent purchases are listed and open their purchase", which keeps every other behaviour and scenario and replaces "Entries are not controls" with "Entries open the purchase".
