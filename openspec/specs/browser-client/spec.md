# browser-client Specification

## Purpose

Defines the human front door onto the ledger: a browser client, used primarily one-handed on a phone at the point of purchase, that reads the ledger over the HTTP interface and leads with capturing a receipt rather than with reporting on what was spent.

## Requirements

### Requirement: The client leads with capture

The home screen SHALL present capturing a receipt as its primary action, reachable without scrolling and without any prior navigation. No other control on the screen SHALL be given equal or greater prominence. The capture action SHALL remain available regardless of whether ledger data could be read, because capturing does not depend on it.

#### Scenario: Capture is reachable on arrival

- **WHEN** the home screen is opened
- **THEN** the capture action is visible without scrolling
- **AND** it is the most prominent control on the screen

#### Scenario: Capture stays reachable while browsing recent purchases

- **WHEN** the list of recent purchases is scrolled
- **THEN** the capture action remains visible and usable

#### Scenario: Capture survives a failure to read the ledger

- **WHEN** the home screen is opened and the ledger cannot be read
- **THEN** the capture action is still present and usable

### Requirement: Capture opens the device camera

Activating the capture action SHALL open the device's rear-facing camera, as a live viewfinder scanning for the receipt's fiscal code, on both iOS and Android browsers. The capture action SHALL be operable by a single direct interaction: the client SHALL NOT require an intervening confirmation or animation between the user's activation and the camera opening. Where the camera is opened for a photograph — from the capture screen's photograph control — it SHALL open as a direct result of that control's own activation, because mobile browsers open the photograph camera only for the interaction that requested it.

#### Scenario: Camera opens on activation

- **WHEN** the capture action is activated on a mobile browser
- **THEN** the device's rear-facing camera opens as a live viewfinder

#### Scenario: No intermediate step precedes the camera

- **WHEN** the capture action is activated
- **THEN** the viewfinder opens as a direct result of that activation
- **AND** no prompt or confirmation from the client is presented first

#### Scenario: The photograph camera opens from its own control

- **WHEN** the photograph control on the capture screen is activated
- **THEN** the camera opens for a photograph as a direct result of that activation

#### Scenario: Capture is abandoned

- **WHEN** the camera is opened and dismissed without reading a code or taking a photograph
- **THEN** the home screen is shown unchanged
- **AND** nothing is submitted to the ledger

### Requirement: A captured image is carried forward unmodified

Where an image is captured, the client SHALL carry its original bytes forward without resizing, re-encoding, cropping or rectifying them. Home SHALL NOT itself read the camera or submit anything to the ledger; it SHALL hand over to the capture screen, which scans for the fiscal code and takes the photograph where one is needed. The client SHALL NOT reject an image on account of its format or size; those judgements belong to the ledger, which reports them in its own error shape.

#### Scenario: Original bytes are preserved

- **WHEN** a photograph is taken through the photograph control
- **THEN** the bytes uploaded are byte-for-byte those the camera produced
- **AND** they have not been resized or re-encoded

#### Scenario: Home does not submit the image

- **WHEN** the capture action on the home screen is activated
- **THEN** nothing is written to the ledger by the home screen
- **AND** the capture screen is shown

#### Scenario: An unusual format is not pre-judged

- **WHEN** a photograph is taken in a format the client cannot itself display
- **THEN** it is carried forward regardless
- **AND** the client does not report it as an error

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

### Requirement: Display names are resolved from reference data

The ledger records a merchant on a purchase as an identifier alongside the text the receipt printed, and does not carry the merchant's display name with it. The client SHALL resolve the display name from the merchant dictionary. Where a purchase references no merchant, or references one the dictionary does not describe, the client SHALL fall back to the verbatim receipt text, and where there is none either, SHALL say that the merchant is unknown. The client SHALL NOT present a bare identifier to the user, and SHALL NOT suppress a purchase because its merchant could not be named.

#### Scenario: A known merchant is named

- **WHEN** a purchase references a merchant that the dictionary describes
- **THEN** the entry shows that merchant's display name

#### Scenario: An unmatched merchant falls back to what was printed

- **WHEN** a purchase carries verbatim merchant text but references no merchant
- **THEN** the entry shows the verbatim text

#### Scenario: Neither a merchant nor verbatim text

- **WHEN** a purchase carries neither a merchant reference nor verbatim text
- **THEN** the entry states that the merchant is unknown
- **AND** the purchase is still listed

#### Scenario: Identifiers are never displayed

- **WHEN** any purchase is listed
- **THEN** no merchant or category identifier appears in what is shown

#### Scenario: Reference data cannot be read

- **WHEN** the merchant dictionary cannot be read but purchases can
- **THEN** the purchases are still listed using their verbatim merchant text
- **AND** the failure is not reported as a failure to load the ledger

### Requirement: The month to date is reported as a single figure

The home screen SHALL report the total amount of purchases occurring in the current calendar month to date. It SHALL report that figure alone: the home screen SHALL NOT present a breakdown by category, a comparison against another period, or a chart of any kind. Where no purchases have occurred in the current month, the figure SHALL be reported as zero rather than omitted.

#### Scenario: The total reflects the current month

- **WHEN** the home screen is opened
- **THEN** the sum of the amounts of purchases occurring in the current calendar month is shown
- **AND** purchases occurring before the current month are not counted

#### Scenario: No purchases this month

- **WHEN** the current calendar month holds no purchases
- **THEN** the total is shown as zero

#### Scenario: No breakdown accompanies the total

- **WHEN** the home screen is opened
- **THEN** no category breakdown, period comparison or chart is shown

### Requirement: Receipts needing review are surfaced

Where the ledger holds purchases in the NeedsReview extraction state, whenever they occurred, the home screen SHALL report how many and SHALL let the user open the review queue from that report, so that unfinished work is not silently forgotten. Where there are none, the client SHALL show nothing in its place rather than a zero.

#### Scenario: Purchases needing review exist

- **WHEN** the ledger holds purchases whose receipts need review, including one from an earlier month
- **THEN** the home screen reports how many there are, counting that one
- **AND** activating the report opens the review queue

#### Scenario: Nothing needs review

- **WHEN** no purchase in the ledger has a receipt needing review
- **THEN** no such report appears on the screen

### Requirement: Failure to read the ledger degrades rather than breaks

Where ledger data cannot be read, the client SHALL report that it could not be read, SHALL offer to try again, and SHALL leave the rest of the screen functional. The client SHALL surface the message the ledger's own error carries where it has one, and SHALL NOT invent a second vocabulary of error codes or replace a specific message with a generic one. While a read is in progress the client SHALL indicate that it is loading rather than presenting an empty screen.

#### Scenario: The ledger cannot be reached

- **WHEN** the request for purchases fails
- **THEN** the client reports that purchases could not be loaded
- **AND** offers to retry
- **AND** the capture action remains usable

#### Scenario: Retrying succeeds

- **WHEN** a failed read is retried and succeeds
- **THEN** the purchases are shown
- **AND** the failure report is no longer present

#### Scenario: The ledger reports a specific error

- **WHEN** a request fails with an error carrying a human-readable message
- **THEN** that message is what the user is shown

#### Scenario: Loading is visible

- **WHEN** the home screen is opened and purchases have not yet arrived
- **THEN** the client indicates that it is loading

#### Scenario: An empty ledger is not a failure

- **WHEN** the request for purchases succeeds and returns none
- **THEN** the empty state is shown rather than an error

### Requirement: The client fits the device it is used on

The client SHALL be usable on phone, tablet and desktop viewports without horizontal scrolling. On a phone, content SHALL NOT be obscured by the browser's own interface or by the device's rounded corners, notch or home indicator, and controls anchored to the bottom of the screen SHALL remain fully visible and tappable as the browser interface expands and collapses. Every interactive control SHALL present a touch target of at least 44 by 44 CSS pixels. Text SHALL remain legible without the browser zooming.

#### Scenario: No horizontal scrolling

- **WHEN** the home screen is viewed at any viewport width from a small phone upward
- **THEN** the page does not scroll horizontally

#### Scenario: The bottom of the screen is not obscured

- **WHEN** the home screen is viewed on a phone with a home indicator
- **THEN** the capture action is fully visible above it
- **AND** it is fully tappable

#### Scenario: The browser interface collapses

- **WHEN** the page is scrolled such that the browser's toolbar collapses
- **THEN** the capture action remains fully visible
- **AND** no content is cut off at the bottom of the viewport

#### Scenario: Touch targets are large enough

- **WHEN** any interactive control on the home screen is measured
- **THEN** its touch target is at least 44 by 44 CSS pixels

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

### Requirement: A captured image is uploaded on arrival

The capture screen SHALL submit a photograph to `POST /receipts/capture` as soon as it is taken, without requiring a further action from the user, together with any fiscal QR payload the client is carrying forward from a fiscal capture that reported identifiers. While the request is outstanding the screen SHALL indicate that extraction is running rather than showing an empty or static screen, since the request does not return until extraction has reached a terminal state.

#### Scenario: Upload starts without a further tap

- **WHEN** a photograph is taken on the capture screen
- **THEN** it is submitted to the capture endpoint immediately
- **AND** no additional action is required to start the upload

#### Scenario: A payload read earlier travels with the photograph

- **WHEN** a photograph is taken after a fiscal capture that reported identifiers but fetched no invoice
- **THEN** the upload carries that payload alongside the image

#### Scenario: The wait is visible

- **WHEN** the capture request is outstanding
- **THEN** the screen indicates that extraction is in progress
- **AND** no candidate lines, amount or date are shown yet

#### Scenario: The upload cannot be reached

- **WHEN** the capture request fails before a response is received
- **THEN** the screen reports that the receipt could not be uploaded
- **AND** offers to retry the same image
- **AND** the original file is not lost by the retry

### Requirement: A successful capture is presented for review

Where capture returns Extracted or NeedsReview, the screen SHALL present the extraction's candidate expense lines, amount, merchant and occurred-at date, and SHALL let the user edit any of them before confirming. The client SHALL carry the capture's temporary key and reported extraction outcome forward itself, since the server holds neither once the capture response is returned. Where a candidate line's unit was inferred from its quantity, the screen SHALL show that the unit is a guess, SHALL clear that mark when the user chooses a unit for the line, and SHALL send the line as inferred on confirmation only while the mark stands. Editing the quantity SHALL NOT change an inferred unit.

#### Scenario: Candidates are shown for review

- **WHEN** capture returns Extracted or NeedsReview
- **THEN** the candidate expense lines, amount, merchant and occurred-at date are shown

#### Scenario: Candidates are editable

- **WHEN** the review screen is showing candidate lines
- **THEN** the user can change the description, amount, quantity or category of any line, add a line, or remove one

#### Scenario: The capture result is not re-requested

- **WHEN** the user edits candidates and later confirms
- **THEN** the temporary key and the extraction outcome sent with confirmation are the ones the original capture response carried, not a freshly re-fetched result

#### Scenario: An inferred unit is shown as a guess

- **WHEN** a candidate line's unit was inferred from its quantity
- **THEN** the line shows its unit together with an indication that it was guessed from the quantity
- **AND** a line whose unit was matched carries no such indication

#### Scenario: An untouched inferred unit is confirmed as inferred

- **WHEN** the user confirms without changing a line's inferred unit
- **THEN** the confirmation sends that line with its unit and marked as inferred

#### Scenario: Choosing a unit clears the guess

- **WHEN** the user chooses a unit for a line whose unit was inferred
- **THEN** the indication is removed
- **AND** the confirmation sends that line with the chosen unit, not marked as inferred

#### Scenario: Editing the quantity does not re-infer

- **WHEN** a line's unit PCS was inferred from the quantity 1
- **AND** the user changes the quantity to 0.482
- **THEN** the line's unit is still PCS, still shown as a guess

### Requirement: Review waits for units and categories

The client SHALL begin reading the units and categories when the capture screen opens, and SHALL NOT present a capture's lines for review before both have been read. While waiting, it SHALL state that review is being prepared. Once presented, each line SHALL show the unit and category its candidate carries. Units and categories already read SHALL be used without waiting.

#### Scenario: Units arrive after the capture

- **WHEN** a capture returns a line carrying the unit PCS before the units have been read
- **THEN** the screen states that review is being prepared and shows no lines
- **AND** once the units and categories have been read, the line shows the unit PCS

#### Scenario: Categories arrive after the capture

- **WHEN** a capture returns a line carrying a category before the categories have been read
- **THEN** no lines are shown until the categories have been read
- **AND** the line then shows that category

#### Scenario: Reading starts before the capture

- **WHEN** the capture screen opens
- **THEN** the units and categories are requested before any receipt is captured

#### Scenario: Units and categories are already read

- **WHEN** a capture returns and both the units and the categories have been read
- **THEN** the lines are presented without waiting

#### Scenario: A later refresh does not discard edits

- **WHEN** the user has edited a line and the units are read again
- **THEN** the user's edits are still shown

### Requirement: A reference data failure at review can be retried

Where a capture has returned and the units or the categories cannot be read, the client SHALL state that they could not be loaded and SHALL offer to try again. It SHALL keep the capture result while doing so and SHALL NOT capture the receipt again. A failed refresh of units and categories that were read earlier SHALL NOT prevent review.

#### Scenario: The units cannot be read

- **WHEN** a capture has returned and the units cannot be read
- **THEN** the screen reports that the units and categories could not be loaded and offers to try again
- **AND** no lines are shown

#### Scenario: The categories cannot be read

- **WHEN** a capture has returned and the categories cannot be read
- **THEN** the screen reports that the units and categories could not be loaded and offers to try again

#### Scenario: Trying again succeeds

- **WHEN** the user tries again and the units and categories are read
- **THEN** the same capture is presented for review with its lines' units
- **AND** the receipt is not captured a second time

#### Scenario: A failed refresh keeps the review

- **WHEN** units and categories read earlier are read again and that read fails
- **THEN** the capture is still presented for review using those read earlier

### Requirement: A line entered by hand is given a unit from its quantity

Where a line was not proposed by extraction and its unit has never been set, the review screen SHALL give it a unit when the user leaves its quantity holding a valid number: PCS for a whole number and KG otherwise, shown as a guess. It SHALL do so at most once per line, and SHALL NOT replace or restore a unit the user chose or cleared. Where the unit to guess is not among the active units, the line SHALL keep no unit.

#### Scenario: A whole quantity entered by hand

- **WHEN** the user adds a line, enters the quantity 2 and leaves the quantity
- **THEN** the line's unit is PCS, shown as guessed from the quantity

#### Scenario: A fractional quantity entered by hand

- **WHEN** the user adds a line, enters the quantity 0.482 and leaves the quantity
- **THEN** the line's unit is KG, shown as guessed from the quantity

#### Scenario: Nothing is guessed while typing

- **WHEN** the user has typed "0" on the way to 0.482 and has not left the quantity
- **THEN** the line has no unit

#### Scenario: A blank or invalid quantity is not guessed from

- **WHEN** the user leaves the quantity of an added line blank, or holding a negative number
- **THEN** the line has no unit

#### Scenario: A failed capture's empty line

- **WHEN** an image capture failed and the user enters the quantity 1 on the empty line and leaves it
- **THEN** the line's unit is PCS, shown as guessed from the quantity

#### Scenario: A unit chosen first is kept

- **WHEN** the user chooses the unit L for an added line and then enters the quantity 2 and leaves it
- **THEN** the line's unit is L, not shown as a guess

#### Scenario: Editing the quantity again does not re-guess

- **WHEN** an added line was given PCS from the quantity 1
- **AND** the user changes the quantity to 0.482 and leaves it
- **THEN** the line's unit is still PCS, still shown as a guess

#### Scenario: A cleared unit is not restored

- **WHEN** an added line was given PCS and the user sets its unit to none
- **AND** the user leaves the quantity again
- **THEN** the line has no unit

#### Scenario: A proposed line is never guessed on this screen

- **WHEN** a line proposed by extraction has no unit and the user leaves its quantity
- **THEN** the line has no unit

#### Scenario: The unit to guess is not active

- **WHEN** PCS is not among the active units and the user leaves the quantity of an added line holding 2
- **THEN** the line has no unit

### Requirement: Extraction problems are surfaced before confirmation

Where capture returns NeedsReview, the screen SHALL state why review is needed — an arithmetic
mismatch or a low-confidence value — using the reasons the response reported, rather than a generic
warning. The user SHALL still be able to correct the affected values and confirm.

#### Scenario: An arithmetic mismatch is named

- **WHEN** capture returns NeedsReview because the extracted lines do not sum to the extracted total
- **THEN** the screen states that the amounts did not reconcile
- **AND** the user can edit the lines and still confirm

#### Scenario: A low-confidence value is flagged

- **WHEN** capture returns NeedsReview because a description, merchant name or category guess fell below the confidence threshold
- **THEN** that value is marked on the review screen
- **AND** the user can correct it and still confirm

#### Scenario: An authoritative result that does not reconcile is still shown as read

- **WHEN** capture returns NeedsReview for an invoice the verification service supplied whose amounts did not reconcile
- **THEN** the screen states that the amounts did not reconcile
- **AND** the lines are shown as the service stated them

#### Scenario: A value the screen does not show is warned about, not refused

- **WHEN** a line carries a unit price, list price or discount the ledger would not keep
- **THEN** the screen warns, naming the line and the value, that it will not be kept
- **AND** the warning does not prevent confirming

### Requirement: A failed extraction still allows manual entry

Where an image capture returns Failed, the screen SHALL report the failure reason and SHALL let the user enter the date, amount and expense lines by hand rather than dead-ending; the temporary image remains confirmable with hand-entered data. A failed fiscal capture SHALL instead lead to the photograph control, as the fallback requirement states.

#### Scenario: Failure is explained

- **WHEN** an image capture returns Failed
- **THEN** the screen states the failure reason
- **AND** offers empty fields for the user to enter the date, amount and lines by hand

#### Scenario: A manually entered capture can still be confirmed

- **WHEN** extraction of an image capture failed and the user has entered a date, amount and lines by hand
- **THEN** confirming submits them together with the temporary key, the same as an extracted capture would

### Requirement: The review screen refuses an incomplete purchase

The review screen SHALL NOT submit a confirmation while any value it requires is missing or invalid. It SHALL require a date, a total amount and at least one expense line, and on every line a description of at most 200 characters, an amount, a quantity and a unit. A line whose unit is PCS SHALL be required to have a whole-number quantity. This rule SHALL be applied by the review screen only and SHALL NOT be imposed by the ledger. The merchant SHALL remain optional, and a line's category SHALL remain optional.

An amount or quantity SHALL be required to be a number; a blank, a non-numeric entry or a negative value SHALL be treated as invalid. Where the receipt itself established the date, that date SHALL satisfy the requirement without the user entering one.

#### Scenario: Confirming with nothing filled in is refused

- **WHEN** the user confirms with no date, no amount and a single empty line
- **THEN** no request is sent to the ledger
- **AND** the screen reports that each of those values is required

#### Scenario: Every offending value is reported at once

- **WHEN** the user confirms with several invalid values across more than one line
- **THEN** every one of them is reported, not only the first

#### Scenario: A purchase with no lines is refused

- **WHEN** the user removes every line and confirms
- **THEN** no request is sent to the ledger
- **AND** the screen states that at least one expense line is required

#### Scenario: An over-long description is refused

- **WHEN** a line's description is longer than 200 characters
- **AND** the user confirms
- **THEN** no request is sent to the ledger
- **AND** that line's description is reported as too long

#### Scenario: A missing unit is refused

- **WHEN** a line has no unit selected
- **AND** the user confirms
- **THEN** no request is sent to the ledger
- **AND** that line's unit is reported as required

#### Scenario: An optional value left empty does not block confirmation

- **WHEN** the merchant is empty and no line has a category
- **AND** every required value is present and valid
- **THEN** the confirmation is submitted

#### Scenario: A date from the receipt satisfies the requirement

- **WHEN** the capture established an occurred-at date from the receipt and the user has not changed it
- **THEN** the date is not reported as missing
- **AND** confirmation is submitted

#### Scenario: Pieces with a fractional quantity are refused

- **WHEN** a line has the unit PCS and the quantity 0.482
- **AND** the user confirms
- **THEN** no request is sent to the ledger
- **AND** that line's unit is reported as needing a whole-number quantity

#### Scenario: Pieces with a whole quantity are accepted

- **WHEN** a line has the unit PCS and the quantity 3
- **AND** every other required value is present and valid
- **THEN** the confirmation is submitted

#### Scenario: A fiscal line printed in pieces with a fractional quantity must be corrected

- **WHEN** a fiscal invoice line printed "KOM" with the quantity 0.350 was matched to PCS
- **AND** the user confirms without changing it
- **THEN** no request is sent to the ledger
- **AND** that line's unit is reported as needing a whole-number quantity

#### Scenario: Other units allow fractional quantities

- **WHEN** a line has the unit PACK and the quantity 0.5
- **AND** every other required value is present and valid
- **THEN** the confirmation is submitted

### Requirement: Invalid values are marked on the inputs at fault

Where the review screen refuses a confirmation, it SHALL mark each input whose value is at fault, distinguishably from a valid input, and SHALL state beside each what is wrong with it, rather than reporting the problems only as a list away from the fields. A mark SHALL be removed as soon as that input's value becomes valid, without requiring another attempt to confirm. Marking SHALL be conveyed by more than colour alone, and a marked input SHALL be announced as invalid to assistive technology together with its message.

#### Scenario: The faulty input is marked

- **WHEN** confirmation is refused because a line's amount is blank
- **THEN** that line's amount input is marked as invalid and carries a message saying so
- **AND** the inputs whose values are valid are not marked

#### Scenario: A correction clears the mark

- **WHEN** a marked input is given a valid value
- **THEN** its mark and message are removed without the user confirming again

#### Scenario: A marked input is announced as invalid

- **WHEN** an input is marked as invalid
- **THEN** it is exposed to assistive technology as invalid, with its message associated to it

### Requirement: The review screen names the extraction engine

The review screen SHALL show, above the values being reviewed, the name of the extraction engine the capture response reported, so the user knows which reading they are correcting. Where a capture produced no extraction result, the screen SHALL say that no engine reading is available rather than showing an empty or invented name.

#### Scenario: The engine that produced the reading is named

- **WHEN** capture returns a result reporting an engine name
- **THEN** that name is shown at the top of the review screen

#### Scenario: A failed capture states that there is no reading

- **WHEN** capture returns Failed and carries no extraction result
- **THEN** the screen states that no extraction engine reading is available
- **AND** shows no engine name

### Requirement: Confirming a capture creates the purchase

The review screen SHALL submit the capture's identity — the temporary key of an image capture, or the payload of a fiscal-only capture — the capture's extraction outcome, and the user's final date, amount and expense lines to the purchase-recording endpoint. On success the user SHALL be returned to the home screen with the new purchase visible.

#### Scenario: Confirmation creates a purchase

- **WHEN** the user confirms a capture with a date, an amount and lines that reconcile
- **THEN** a purchase is created with the receipt attached
- **AND** the user is returned to the home screen
- **AND** the new purchase appears among the recent purchases

#### Scenario: Confirming a fiscal-only capture

- **WHEN** the user confirms a capture that came from a fiscal code with no photograph
- **THEN** confirmation submits the payload in place of a temporary key
- **AND** a purchase is created carrying the fiscal identity and no image

#### Scenario: The date defaults from the receipt

- **WHEN** the capture's extraction established an occurred-at date from the receipt and the user has not overridden it
- **THEN** confirmation submits that date without requiring the user to enter one

### Requirement: A rejected confirmation is reported in place

Where confirmation is rejected by the ledger — the lines do not reconcile with the amount, or a value the client could not judge is refused — the review screen SHALL report the specific reason and SHALL leave the user's entered values and the capture in place so they can correct and resubmit, rather than returning to the home screen or discarding what was entered. Rejections the client can determine for itself SHALL be reported before submission instead, on the inputs at fault.

#### Scenario: A reconciliation mismatch is reported

- **WHEN** confirmation is submitted with lines that do not sum to the entered amount
- **THEN** the screen reports the mismatch
- **AND** the entered lines, amount and date remain on the screen for correction

#### Scenario: A missing date never reaches the ledger

- **WHEN** the user confirms with no date entered and the receipt carried no fiscal timestamp
- **THEN** no request is sent to the ledger
- **AND** the date input is marked, stating that a date is required
- **AND** nothing else the user entered is lost

### Requirement: Abandoning a capture leaves no trace

Where the user leaves the capture screen without confirming, the client SHALL NOT attempt to explicitly delete the temporary capture; an unconfirmed capture is removed automatically by the server's own daily cleanup. Returning to the home screen after abandoning SHALL show the ledger exactly as it was before the capture.

#### Scenario: Leaving without confirming changes nothing

- **WHEN** the user navigates away from the capture screen without confirming
- **THEN** no purchase is created
- **AND** the home screen shows the ledger unchanged

### Requirement: The ledger address is configured when the client is served

The client SHALL reach the ledger at an address taken from the environment of the server that serves the client, read when that server starts. The address SHALL NOT be fixed into the built client: serving the same build with a different address in the environment SHALL send every request to the new address without rebuilding. Every read, write and upload SHALL be sent to that address, and none SHALL rely on the server that serves the client forwarding requests to the ledger. Where the address is absent, or is not an absolute `http` or `https` URL, the serving server SHALL refuse to start and SHALL name the missing or malformed setting, rather than serving a client that cannot reach the ledger. An address given with or without a trailing slash SHALL produce the same request URLs.

#### Scenario: Requests go to the configured address

- **WHEN** the client is served with the ledger address set to `http://ledger.test:9000`
- **AND** the home screen loads purchases
- **THEN** the request is sent to `http://ledger.test:9000/purchases` with the month's query
- **AND** no request for ledger data is sent to the origin that served the client

#### Scenario: Uploads go to the configured address

- **WHEN** a captured image is uploaded
- **THEN** the upload is sent to the capture endpoint under the configured address

#### Scenario: A different address needs no rebuild

- **WHEN** a built client is served once with one ledger address and again with another
- **THEN** each time its requests go to the address the server was started with

#### Scenario: A trailing slash does not change the requests

- **WHEN** the address is given as `http://ledger.test:9000/`
- **THEN** a request for merchants is sent to `http://ledger.test:9000/merchants`, with no doubled slash

#### Scenario: A missing address stops the server

- **WHEN** the development or preview server is started with no ledger address in its environment
- **THEN** it does not start
- **AND** its output names the setting that is missing

#### Scenario: A malformed address stops the server

- **WHEN** the server is started with a ledger address that is not an absolute `http` or `https` URL
- **THEN** it does not start
- **AND** its output names the setting and says why the value was refused

#### Scenario: Ledger errors are still shown cross-origin

- **WHEN** the client is served from a different origin than the ledger's
- **AND** a request fails with an error carrying a human-readable message
- **THEN** that message is what the user is shown, not a report that the ledger could not be reached

### Requirement: The fiscal code is read before a photograph is asked for

The capture screen SHALL read the rear camera live and scan every frame for a QR code, and SHALL show
the user what the camera sees so they can bring the code into view. On the first code read, scanning
SHALL stop and the payload SHALL be submitted to the fiscal-capture endpoint without a further tap.
The client SHALL NOT parse or judge the payload itself. Throughout scanning, a control to take a
photograph instead SHALL be available and SHALL open the camera for a photograph as a direct result
of its activation. Where the camera cannot be used live — the browser offers no live camera, the user
refuses permission, or no camera is present — the client SHALL present the photograph control in
place of the viewfinder, without reporting an error.

#### Scenario: A code is read

- **WHEN** a QR code comes into view during scanning
- **THEN** scanning stops
- **AND** the payload is submitted to the fiscal-capture endpoint without a further action
- **AND** the screen indicates that the invoice is being fetched

#### Scenario: The user chooses a photograph

- **WHEN** the user activates the photograph control during scanning
- **THEN** scanning stops and the camera opens for a photograph as a direct result of that activation

#### Scenario: Live camera refused or unavailable

- **WHEN** the capture screen is reached and the live camera is refused, unsupported or absent
- **THEN** the photograph control is presented
- **AND** no error is reported

#### Scenario: Scanning is abandoned

- **WHEN** the user leaves the capture screen during scanning
- **THEN** the camera is released
- **AND** nothing is submitted to the ledger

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

### Requirement: An invoice already recorded is flagged at review

Where a capture response names an earlier purchase carrying the same invoice, the review screen SHALL
state that this invoice appears to be recorded already and when that purchase occurred, and SHALL
still let the user confirm.

#### Scenario: A duplicate is flagged

- **WHEN** a capture response names an earlier purchase carrying the same invoice
- **THEN** the review screen states that the invoice appears to be recorded already, with that purchase's date
- **AND** the user can still confirm

#### Scenario: No duplicate

- **WHEN** a capture response names no earlier purchase
- **THEN** the review screen shows no duplicate warning

### Requirement: The preview server answers the host names it is served under

The server that serves the built client SHALL answer requests addressed to `localhost` and to every host name listed in its environment when it starts. It SHALL refuse requests addressed to any other host name. The list SHALL accept several names separated by commas, and SHALL ignore surrounding whitespace and empty entries. An entry that is not a bare host name (for example, one with a scheme, a path or a port) SHALL stop the server, with output that names the setting and the refused value.

#### Scenario: A listed public host is served

- **WHEN** the preview server starts with `expenses-frontend-production-2e52.up.railway.app` listed as a host name
- **AND** a request for the client arrives addressed to that host
- **THEN** the client is served
- **AND** `/config.js` carries the ledger address from the server's environment

#### Scenario: An unlisted host is refused

- **WHEN** the preview server starts with `expenses-frontend-production-2e52.up.railway.app` listed
- **AND** a request arrives addressed to `elsewhere.test`
- **THEN** the client is not served

#### Scenario: Nothing listed still serves localhost

- **WHEN** the preview server starts with no host names listed
- **AND** a request arrives addressed to `localhost`
- **THEN** the client is served

#### Scenario: Several hosts are listed

- **WHEN** the setting is ` a.example , b.example,`
- **THEN** both `a.example` and `b.example` are answered

#### Scenario: A URL instead of a host name stops the server

- **WHEN** the preview server is started with `https://expenses-frontend-production-2e52.up.railway.app/` listed
- **THEN** it does not start
- **AND** its output names the setting and the refused value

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

### Requirement: The ledger can be exported from the home screen

The home screen SHALL offer an "Export" control, presented as quietly as the other tools so that capture stays the prominent control. Activating it SHALL NOT download anything by itself. It SHALL open an export step where the user chooses what to export. Cancelling that step SHALL send nothing.

#### Scenario: The control is reachable from home

- **WHEN** the user is on the home screen
- **THEN** an "Export" control is present alongside the other tools
- **AND** the capture action remains the most prominent control

#### Scenario: Activating the control downloads nothing

- **WHEN** the user activates "Export"
- **THEN** an export step is shown
- **AND** no export has been requested from the ledger

#### Scenario: Cancelling sends nothing

- **WHEN** the user opens the export step and cancels it
- **THEN** no export is requested
- **AND** the home screen is as it was

### Requirement: The export step chooses everything, a month or a date range

The export step SHALL offer three choices: everything, one month, or a date range. It SHALL start on one month, set to the current month. The month SHALL be changeable a month at a time, and SHALL NOT go past the current month. A date range SHALL need both a start and an end. A range whose end is before its start SHALL be marked on the inputs and SHALL NOT be sent.

#### Scenario: The current month is the default

- **WHEN** the user opens the export step during October 2026
- **THEN** the month choice is selected and shows October 2026

#### Scenario: Exporting a month

- **WHEN** the user selects September 2026 and confirms
- **THEN** the client requests an export from 2026-09-01 to 2026-09-30

#### Scenario: Exporting everything

- **WHEN** the user chooses everything and confirms
- **THEN** the client requests an export with no range

#### Scenario: Exporting a date range

- **WHEN** the user chooses a range from 2026-10-05 to 2026-10-12 and confirms
- **THEN** the client requests an export from 2026-10-05 to 2026-10-12

#### Scenario: An incomplete range cannot be sent

- **WHEN** the user chooses a range and gives a start but no end
- **THEN** the export cannot be confirmed

#### Scenario: An inverted range is refused before sending

- **WHEN** the user chooses a range whose end is before its start
- **THEN** the inputs are marked as invalid with a message saying the end falls before the start
- **AND** no export is requested

### Requirement: A confirmed export is saved as a file

Confirming the export step SHALL save the ledger's CSV as a file on the device, named for what was chosen. The step SHALL show that the export is in progress and SHALL prevent a second request while it is. Once the file is saved, the step SHALL close. The client SHALL NOT alter the file's contents.

#### Scenario: Files are named for what was chosen

- **WHEN** the user exports everything, then October 2026, then the range 2026-10-05 to 2026-10-12
- **THEN** the files are named `expenses-all.csv`, `expenses-2026-10.csv` and `expenses-2026-10-05-to-2026-10-12.csv`

#### Scenario: An export in progress

- **WHEN** the user confirms an export and the ledger has not yet answered
- **THEN** the step shows that the export is in progress
- **AND** it cannot be confirmed again

#### Scenario: The file is the ledger's file

- **WHEN** an export is saved
- **THEN** the saved file's bytes equal the body the ledger returned

### Requirement: A failed export is reported in the export step

Where the ledger rejects an export or cannot be reached, the client SHALL report it in the export step using the ledger's own message where it has one. It SHALL save no file, and SHALL keep the user's choice so that they can retry or change it.

#### Scenario: The ledger rejects the export

- **WHEN** the user confirms an export and the ledger answers with a validation failure
- **THEN** the export step shows the ledger's message
- **AND** no file is saved
- **AND** the chosen range is still selected

#### Scenario: The ledger cannot be reached

- **WHEN** the user confirms an export and the request fails to reach the ledger
- **THEN** the export step reports that the ledger could not be reached
- **AND** the user can confirm again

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

### Requirement: The sign-in client ID is configured when the client is served

The client SHALL take the Google OAuth client ID from the environment of the server that serves it, read when that server starts, in the same way as the ledger address. The ID SHALL NOT be fixed into the built client. Where no client ID is set, the client SHALL NOT offer sign-in and SHALL send ledger requests without a token.

#### Scenario: The client ID is served with the ledger address

- **WHEN** the client is served with a client ID in its environment
- **THEN** the page's configuration carries that client ID alongside the ledger address

#### Scenario: No client ID means no sign-in

- **WHEN** the client is served with no client ID
- **THEN** the home screen is shown without a sign-in step
- **AND** ledger requests carry no `Authorization` header

#### Scenario: A ledger that requires sign-in names the missing setting

- **WHEN** the client is served with no client ID
- **AND** the ledger refuses a request with status 401
- **THEN** the client reports that sign-in is not configured for this client, rather than a generic failure

### Requirement: The client asks for sign-in before showing the ledger

Where a client ID is configured and the client holds no unexpired token, the client SHALL show a sign-in screen offering "Sign in with Google" and nothing from the ledger. Once signed in, it SHALL show the screen that was asked for. A refusal because the account is not allowed SHALL be reported on the sign-in screen, naming the account.

#### Scenario: A first visit asks for sign-in

- **WHEN** the client is opened with a client ID configured and no token held
- **THEN** the sign-in screen is shown
- **AND** no ledger request is sent

#### Scenario: Signing in shows the requested screen

- **WHEN** the client was opened at a purchase's screen and the user signs in
- **THEN** that purchase's screen is shown

#### Scenario: An account that is not allowed is told so

- **WHEN** the user signs in with a Google account the ledger refuses with status 403 because it is not a user
- **THEN** the sign-in screen states that this account may not use the ledger, naming the account
- **AND** offers to sign in with a different account

### Requirement: A token is kept until it expires

The client SHALL keep the token it was given together with its expiry, so that reloading the page or opening the client in a new tab does not ask for sign-in again while the token is unexpired. A token that has expired SHALL be discarded rather than sent.

#### Scenario: A reload keeps the user signed in

- **WHEN** the user is signed in with a token that has not expired
- **AND** the page is reloaded
- **THEN** the requested screen is shown without the sign-in screen

#### Scenario: An expired token is not sent

- **WHEN** the client opens holding a token whose expiry has passed
- **THEN** it does not send that token with any request

### Requirement: Every ledger request carries the token

While signed in, the client SHALL send its token as a bearer credential with every read, write, upload and delete it sends to the ledger, and with the export request.

#### Scenario: A read carries the token

- **WHEN** the home screen loads purchases while signed in
- **THEN** the request carries `Authorization: Bearer` with the held token

#### Scenario: An upload carries the token

- **WHEN** a captured image is uploaded while signed in
- **THEN** the upload carries the held token

### Requirement: An expired token is renewed without losing the screen

When the ledger refuses a request with status 401 while the client believes it is signed in, the client SHALL try to get a new token without user interaction and, if it gets one, SHALL send the refused request again once. Where Google needs the user to act, the client SHALL ask for sign-in over the current screen, keeping everything entered on it.

#### Scenario: A silent renewal repeats the request

- **WHEN** a request is refused with 401
- **AND** a new token is obtained without user interaction
- **THEN** the request is sent again with the new token
- **AND** the user sees its result as if the first attempt had succeeded

#### Scenario: A review in progress survives a sign-in

- **WHEN** the user has edited lines on the capture review screen
- **AND** confirming is refused with 401 and the renewal needs the user
- **THEN** a sign-in prompt is shown over the review screen
- **AND** after signing in, the review screen still shows every edit
- **AND** confirming again needs nothing re-entered

#### Scenario: A request is repeated at most once

- **WHEN** a request repeated after renewal is refused with 401 again
- **THEN** the client asks for sign-in rather than repeating it again

### Requirement: Capture starts with a token that will last

Opening the capture screen SHALL try to renew the held token without user interaction when less than ten minutes of it remain. The attempt SHALL NOT delay the camera or put a prompt between the capture action and the camera. Where it needs the user, the client SHALL leave renewal to the first refused request.

#### Scenario: A nearly expired token is renewed at capture

- **WHEN** the user opens capture holding a token with five minutes left
- **AND** Google issues a new token without user interaction
- **THEN** the upload is sent with the new token

#### Scenario: A renewal that needs the user does not stand before the camera

- **WHEN** the user opens capture holding a token with five minutes left
- **AND** Google cannot issue a new token without user interaction
- **THEN** the camera opens as it would otherwise, with no sign-in prompt before it

#### Scenario: A fresh token is not renewed

- **WHEN** the user opens capture holding a token with forty minutes left
- **THEN** no renewal is attempted

### Requirement: The receipt image is loaded with the token

The purchase screen SHALL load a purchase's receipt image through a request carrying the token, and SHALL NOT point an image element at the ledger's address directly. A receipt image that cannot be loaded SHALL be reported in its place without hiding the rest of the purchase.

#### Scenario: The image request is signed in

- **WHEN** a purchase carrying a receipt image is opened while signed in
- **THEN** the image is fetched with the held token and shown

#### Scenario: An image that fails to load is reported in place

- **WHEN** the receipt image request fails
- **THEN** the purchase screen says the image could not be loaded where the image would be
- **AND** still shows the purchase's date, merchant, amount and lines

### Requirement: The user can see who is signed in and sign out

The settings screen SHALL show the email address of the signed-in account and SHALL offer to sign out, in a section placed before every other section on the screen. Signing out SHALL discard the held token, SHALL stop Google from selecting the account automatically next time, and SHALL return to the sign-in screen.

#### Scenario: The signed-in account is shown

- **WHEN** the user opens settings while signed in as `owner@example.com`
- **THEN** the screen shows `owner@example.com`

#### Scenario: The account comes first

- **WHEN** the user opens settings while signed in
- **THEN** the account section comes before the units and the ledger sections

#### Scenario: Signing out returns to sign-in

- **WHEN** the user signs out
- **THEN** the sign-in screen is shown
- **AND** reloading the page shows the sign-in screen again

### Requirement: The home screen names the signed-in account

While signed in, the home screen SHALL name the signed-in account among its tools, showing the part of the email address before the `@` and not the rest. The name SHALL be text, not a control. Where the client signs in no-one, the home screen SHALL name no account.

#### Scenario: The account is named on the home screen

- **WHEN** the user opens the home screen signed in as `owner@example.com`
- **THEN** the home screen shows `owner`
- **AND** does not show `owner@example.com`

#### Scenario: No sign-in, no name

- **WHEN** the home screen is opened by a client with no client ID configured
- **THEN** no account is named

### Requirement: Leaving sign-in drops the ledger data held

Whenever the client stops being signed in, whether by signing out, by a session ending after a failed renewal, or by the ledger refusing the account, it SHALL discard every ledger response it holds in memory. After signing in again, every screen SHALL show data fetched after that sign-in.

#### Scenario: Signing out drops what was loaded

- **WHEN** the user has loaded the home screen and then signs out
- **AND** signs in again
- **THEN** the home screen requests the month's purchases again rather than showing the ones loaded before

#### Scenario: A refused account drops what was loaded

- **WHEN** the ledger answers a request with status 403 after other requests had succeeded
- **THEN** none of the responses received before are held any longer

### Requirement: Sign-in is shared between open tabs

Tabs of the client open in the same browser SHALL share sign-in. Signing out, or the session ending, in one tab SHALL show the sign-in screen in every other tab. A token obtained in one tab, by signing in or by renewal, SHALL be used by every other tab. A tab asking for sign-in in place SHALL stop asking and carry on with that token.

#### Scenario: Signing out in one tab signs out the others

- **WHEN** the client is open in two tabs, signed in
- **AND** the user signs out in the first
- **THEN** the second shows the sign-in screen without being reloaded

#### Scenario: Signing in in one tab signs in the others

- **WHEN** the client is open in two tabs, both showing the sign-in screen
- **AND** the user signs in in the first
- **THEN** the second shows the screen that was asked for, without being reloaded

#### Scenario: A renewal in one tab answers a prompt in another

- **WHEN** the second tab is asking for sign-in over a review in progress
- **AND** a new token is obtained in the first tab
- **THEN** the second tab's prompt closes
- **AND** the refused request is sent again with that token
- **AND** the review still shows every edit

### Requirement: The settings screen offers an MCP key panel

The settings screen SHALL show an "MCP key" panel stating whether the signed-in user holds a key. It SHALL offer to generate one, or to regenerate one when a key is already held. Regenerating SHALL first ask for confirmation, saying that the current key will stop working.

#### Scenario: No key yet

- **WHEN** the signed-in user holds no MCP key and opens the settings screen
- **THEN** the panel states that no key exists
- **AND** offers to generate one

#### Scenario: Regenerating asks first

- **WHEN** the signed-in user holds a key and chooses to regenerate it
- **THEN** a confirmation step says the current key will stop working
- **AND** no key is generated until the user confirms

### Requirement: A generated key is shown once

After a key is generated, the panel SHALL show the key with a control that copies it, and SHALL say that it will not be shown again. The key SHALL be held only in the panel's memory: it SHALL NOT be written to any browser storage, and SHALL be gone once the user leaves the settings screen or signs out.

#### Scenario: The new key is shown and copied

- **WHEN** the user generates a key
- **THEN** the panel shows the key and says it will not be shown again
- **AND** activating the copy control places the key on the clipboard

#### Scenario: Leaving the screen discards the key

- **WHEN** a key has been shown
- **AND** the user leaves the settings screen and returns
- **THEN** the panel states that a key exists
- **AND** the key is not shown

#### Scenario: The key is not stored by the browser

- **WHEN** a key has been shown
- **THEN** neither local storage nor session storage contains it

### Requirement: A failed key generation is reported in the panel

When generating a key fails, the panel SHALL say so and offer to try again, and SHALL leave the rest of the settings screen usable.

#### Scenario: The ledger cannot be reached

- **WHEN** the user generates a key and the request fails
- **THEN** the panel reports the failure and offers to try again

### Requirement: Administrators reach a users screen from settings

The client SHALL provide a users screen, reachable from the settings screen. The settings screen SHALL offer it only to an administrator. Opened by a user who is not an administrator, the users screen SHALL say that only an administrator may manage users and SHALL show no user and no way to add one.

#### Scenario: An administrator is offered the users screen

- **WHEN** an administrator opens the settings screen
- **THEN** a control leads to the users screen

#### Scenario: Another user is not offered it

- **WHEN** a user who is not an administrator opens the settings screen
- **THEN** no control leads to the users screen
- **AND** the rest of the settings screen is shown

#### Scenario: Another user opens its address

- **WHEN** a user who is not an administrator opens the users screen's address
- **THEN** the screen states that only an administrator may manage users
- **AND** no user is listed and no way to add one is offered

### Requirement: The users screen lists every user

The users screen SHALL list every user by email address, SHALL mark those who are administrators, and SHALL mark which one is the signed-in user. Where the users cannot be read, it SHALL report that and offer to try again.

#### Scenario: Users are listed

- **WHEN** `owner@example.com`, an administrator, opens the users screen and `friend@example.com` is also a user
- **THEN** both addresses are listed
- **AND** `owner@example.com` is marked as an administrator and as the signed-in user
- **AND** `friend@example.com` is marked as neither

#### Scenario: The users cannot be read

- **WHEN** the users screen is opened and the ledger cannot be reached
- **THEN** the screen reports that the ledger could not be reached
- **AND** offers to try again

### Requirement: An administrator adds a user by email address

The users screen SHALL let an administrator add a user by email address. Once added, the user SHALL be listed and the screen SHALL state that they can now sign in and offer their invitation. A rejected addition SHALL be reported beside the field in the ledger's own words where it has them, and SHALL keep what was typed.

#### Scenario: Adding a user

- **WHEN** an administrator adds `friend@example.com`
- **THEN** `friend@example.com` is listed
- **AND** the screen states that `friend@example.com` can now sign in and offers their invitation
- **AND** the field is empty

#### Scenario: Adding someone who is already a user

- **WHEN** an administrator adds `friend@example.com`, who is already a user
- **THEN** the ledger's message is shown beside the field
- **AND** the field still holds `friend@example.com`

#### Scenario: An empty address sends nothing

- **WHEN** an administrator submits the form with only spaces in the field
- **THEN** no request is sent

### Requirement: An invitation is sent from the administrator's own mail app

Every listed user other than the signed-in one SHALL have a "Send invitation" control that opens the device's mail app with a message addressed to that user, its subject and text filled in. The client SHALL NOT send the message itself, and SHALL NOT claim that one was sent. An address SHALL NOT be able to add recipients or fields to the message.

#### Scenario: Sending an invitation

- **WHEN** an administrator activates "Send invitation" for `friend@example.com`
- **THEN** the mail app is asked for a message to `friend@example.com` with the invitation's subject and text
- **AND** no request is sent to the ledger

#### Scenario: Inviting someone added earlier

- **WHEN** the users screen is opened and `friend@example.com` was added on another day
- **THEN** "Send invitation" is offered for `friend@example.com`

#### Scenario: An address with reserved characters

- **WHEN** the invitation is for `a?bcc=b&c@example.com`
- **THEN** the message has exactly that one recipient
- **AND** has no other field than the subject and the text

### Requirement: The invitation says where and how to sign in

The invitation text SHALL give the address the client is being used at, the email address the person must sign in with, and that sign-in is with Google. It SHALL mention that Google may show the site's address instead of the app's name. It SHALL contain no credential.

#### Scenario: What the invitation contains

- **WHEN** the client is used at `https://ledger.example.com` and `friend@example.com` is invited
- **THEN** the text contains `https://ledger.example.com` and `friend@example.com`
- **AND** says to choose "Sign in with Google"
- **AND** says that Google may show `ledger.example.com` instead of the app's name

### Requirement: An invitation can be copied

Beside "Send invitation" the client SHALL offer "Copy invitation", which puts the invitation's text on the clipboard and confirms it. Where the clipboard cannot be written, the client SHALL say so and show the text so that it can be selected.

#### Scenario: Copying an invitation

- **WHEN** an administrator activates "Copy invitation" for `friend@example.com`
- **THEN** the clipboard holds the invitation's text for `friend@example.com`
- **AND** the control confirms that it was copied

#### Scenario: The clipboard is unavailable

- **WHEN** an administrator activates "Copy invitation" and the clipboard cannot be written
- **THEN** the screen reports that it could not be copied
- **AND** shows the invitation's text

### Requirement: An administrator grants and revokes administrator

The users screen SHALL let an administrator grant administrator to another user and revoke it. The listing SHALL show the role the ledger holds afterwards. A rejected change SHALL be reported beside the user it concerns and SHALL leave their role shown as it was.

#### Scenario: Granting administrator

- **WHEN** an administrator grants administrator to `friend@example.com`
- **THEN** `friend@example.com` is marked as an administrator

#### Scenario: Revoking administrator

- **WHEN** `friend@example.com` is an administrator and another administrator revokes it
- **THEN** `friend@example.com` is no longer marked as an administrator

#### Scenario: A change that fails

- **WHEN** an administrator grants administrator to `friend@example.com` and the ledger cannot be reached
- **THEN** the failure is reported beside `friend@example.com`
- **AND** `friend@example.com` is not marked as an administrator

### Requirement: A user is deleted after confirmation

Deleting a user SHALL first ask for confirmation, naming their email address. Cancelling SHALL send nothing. A rejected deletion SHALL be reported in the confirmation step in the ledger's own words where it has them, and the user SHALL stay listed.

#### Scenario: Deleting a user

- **WHEN** an administrator deletes `friend@example.com` and confirms
- **THEN** `friend@example.com` is no longer listed

#### Scenario: Cancelling a deletion

- **WHEN** an administrator starts to delete `friend@example.com` and cancels
- **THEN** no request is sent
- **AND** `friend@example.com` is still listed

#### Scenario: The user owns purchases

- **WHEN** an administrator confirms deleting `friend@example.com`, who owns 3 purchases
- **THEN** the confirmation step shows the ledger's message stating that they own 3 purchases
- **AND** `friend@example.com` is still listed

### Requirement: Administrators cannot remove themselves on the users screen

The signed-in administrator's own row SHALL offer no way to delete themselves or revoke their own administrator.

#### Scenario: One's own row

- **WHEN** `owner@example.com` opens the users screen alongside another administrator
- **THEN** the row for `owner@example.com` offers neither deletion nor a change of role
- **AND** the other administrator's row offers both

### Requirement: Losing administrator does not end sign-in

Where the ledger refuses a request because the user is not an administrator, the client SHALL keep the user signed in, and the users screen SHALL state that only an administrator may manage users and SHALL stop listing users.

#### Scenario: Demoted while the users screen is open

- **WHEN** an administrator has the users screen open and another administrator revokes their administrator
- **AND** they then try to add a user
- **THEN** the screen states that only an administrator may manage users and lists no user
- **AND** they are still signed in and can return to the home screen
