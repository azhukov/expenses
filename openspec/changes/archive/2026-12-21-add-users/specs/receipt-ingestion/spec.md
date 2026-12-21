# Spec Delta

## ADDED Requirements

### Requirement: A receipt image is retrievable only by its purchase's owner

Retrieving a receipt image, reading or re-running a purchase's extraction, and removing a purchase's receipt SHALL be answered as not found when the purchase belongs to another user, and SHALL change nothing.

#### Scenario: Another user's receipt image

- **WHEN** purchase 42, carrying a receipt image, belongs to `owner@example.com`
- **AND** `friend@example.com` requests the receipt image of purchase 42
- **THEN** the system reports that it was not found
- **AND** no image bytes are returned

#### Scenario: Re-running another user's extraction

- **WHEN** purchase 42 belongs to `owner@example.com`
- **AND** `friend@example.com` re-runs extraction for purchase 42
- **THEN** the system reports that it was not found
- **AND** purchase 42 is unchanged

### Requirement: A capture can be confirmed only by the user who captured it

A temporary capture SHALL belong to the user who captured it. Confirming a capture's key as any other user SHALL be answered exactly as for a key that does not exist, SHALL create nothing, and SHALL leave the capture confirmable by its owner.

#### Scenario: Confirming someone else's capture

- **WHEN** `owner@example.com` captures an image and is given a temporary key
- **AND** `friend@example.com` confirms that key with a reconciling amount and lines
- **THEN** the confirmation is rejected and reports that the capture was not found
- **AND** no purchase is created
- **AND** `owner@example.com` can still confirm the capture

### Requirement: The already-recorded warning considers only the caller's purchases

A capture SHALL report an invoice as already recorded only when one of the caller's own purchases carries its invoice identification code. A purchase of another user carrying the same code SHALL NOT be reported, and SHALL NOT be identified in any way.

#### Scenario: The same invoice recorded by another user

- **WHEN** `owner@example.com` has a purchase carrying the invoice code "ABC123"
- **AND** `friend@example.com` captures a receipt with the invoice code "ABC123"
- **THEN** the capture names no purchase as already recording that invoice

### Requirement: A receipt file shared between users is kept while any purchase refers to it

The sharing rule for receipt files SHALL count references from every user's purchases. Deleting or clearing one user's purchases SHALL NOT remove a file that a purchase of another user still refers to.

#### Scenario: Two users photograph the same receipt

- **WHEN** `owner@example.com` and `friend@example.com` each have a purchase carrying byte-identical receipt images
- **AND** `friend@example.com` clears their ledger
- **THEN** `owner@example.com` can still retrieve the receipt image
