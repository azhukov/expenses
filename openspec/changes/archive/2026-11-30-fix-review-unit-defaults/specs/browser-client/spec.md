# Spec Delta

## ADDED Requirements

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
