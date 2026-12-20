# Spec Delta

## MODIFIED Requirements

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

## ADDED Requirements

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
