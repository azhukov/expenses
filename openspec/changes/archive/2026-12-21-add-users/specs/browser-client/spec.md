# Spec Delta

## ADDED Requirements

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
