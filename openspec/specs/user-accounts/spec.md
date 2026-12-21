# user-accounts Specification

## Purpose

Defines who the ledger's users are: how the first administrator comes to exist, how administrators admit and remove users, and how each user obtains the key an assistant uses to act as them.

## Requirements

### Requirement: A user is identified by an email address

The system SHALL hold each user as an email address and a flag stating whether the user is an administrator. Email addresses SHALL be unique without regard to letter case, and SHALL be stored and reported in lower case. Nothing else about a person SHALL be stored.

#### Scenario: Letter case does not make a second user

- **WHEN** `owner@example.com` is a user
- **AND** an administrator adds `Owner@Example.com`
- **THEN** the addition is refused as a conflict
- **AND** there is still exactly one user with that address

#### Scenario: An address is reported in lower case

- **WHEN** an administrator adds `New.Person@Example.com`
- **THEN** the user is listed as `new.person@example.com`

### Requirement: The first administrator comes from configuration

On a ledger that has never had its first administrator claimed, the host SHALL make the address named by the bootstrap administrator setting that administrator. Once that user exists, the setting SHALL be ignored: changing or removing it SHALL NOT add, rename or remove any user.

#### Scenario: A fresh ledger gets its administrator

- **WHEN** the host starts on a ledger with no claimed administrator
- **AND** the bootstrap administrator is configured as `owner@example.com`
- **THEN** `owner@example.com` is a user and an administrator
- **AND** is the only user

#### Scenario: The setting is ignored once claimed

- **WHEN** `owner@example.com` was made the first administrator
- **AND** the host restarts with the bootstrap administrator configured as `other@example.com`
- **THEN** the users are unchanged
- **AND** `other@example.com` is not a user

### Requirement: Purchases recorded before users existed belong to the first administrator

When users are introduced to a ledger that already holds purchases, every existing purchase SHALL become the first administrator's, with its expense lines, receipt and fiscal invoice unchanged. No purchase SHALL ever be without an owner.

#### Scenario: An existing ledger is handed to its owner

- **WHEN** a ledger holding 12 purchases is upgraded
- **AND** the host starts with the bootstrap administrator configured as `owner@example.com`
- **THEN** a request signed in as `owner@example.com` counts 12 purchases
- **AND** each purchase reads exactly as it did before the upgrade

### Requirement: Administrators manage users

An administrator SHALL be able to list every user, add a user by email address, delete a user, and grant or revoke administrator. A user who is not an administrator SHALL be refused all four with status 403, and SHALL NOT learn which users exist.

#### Scenario: An administrator admits a new user

- **WHEN** an administrator adds `friend@example.com`
- **THEN** `friend@example.com` is listed as a user who is not an administrator
- **AND** a request with a valid token for `friend@example.com` is accepted

#### Scenario: An administrator grants administrator

- **WHEN** an administrator grants administrator to `friend@example.com`
- **THEN** `friend@example.com` can list users

#### Scenario: A user who is not an administrator is refused

- **WHEN** `friend@example.com` is not an administrator
- **AND** they request the list of users
- **THEN** the request is answered with status 403
- **AND** no user is listed

#### Scenario: A malformed address is refused

- **WHEN** an administrator adds `friend`
- **THEN** the addition is rejected as a validation failure naming the address

### Requirement: A user who owns purchases cannot be deleted

Deleting a user who owns at least one purchase SHALL be refused as a conflict that reports how many purchases they own, and SHALL change nothing. A user who owns no purchases SHALL be deleted, together with their MCP key.

#### Scenario: Deleting a user with purchases

- **WHEN** `friend@example.com` owns 3 purchases
- **AND** an administrator deletes `friend@example.com`
- **THEN** the deletion is refused as a conflict reporting 3 purchases
- **AND** `friend@example.com` is still a user

#### Scenario: Deleting a user without purchases

- **WHEN** `friend@example.com` owns no purchases and holds an MCP key
- **AND** an administrator deletes `friend@example.com`
- **THEN** `friend@example.com` is no longer a user
- **AND** a request with a valid token for `friend@example.com` is answered with status 403
- **AND** their former MCP key is refused

### Requirement: The last administrator cannot be removed

Deleting or demoting the only remaining administrator SHALL be refused as a conflict and SHALL change nothing, including when the administrator is acting on themselves.

#### Scenario: The only administrator demotes themselves

- **WHEN** `owner@example.com` is the only administrator
- **AND** `owner@example.com` revokes their own administrator
- **THEN** the request is refused as a conflict
- **AND** `owner@example.com` is still an administrator

#### Scenario: One of two administrators steps down

- **WHEN** `owner@example.com` and `friend@example.com` are both administrators
- **AND** `owner@example.com` revokes their own administrator
- **THEN** the request succeeds
- **AND** `friend@example.com` is the only administrator

### Requirement: A signed-in user can read who they are

A signed-in user SHALL be able to read their own email address, whether they are an administrator, and whether they hold an MCP key. The key itself SHALL NOT be reported.

#### Scenario: Reading one's own account

- **WHEN** `owner@example.com`, an administrator holding an MCP key, reads their own account
- **THEN** the answer states `owner@example.com`, that they are an administrator, and that they hold a key
- **AND** the answer does not contain the key

### Requirement: A user regenerates their own MCP key

A signed-in user SHALL be able to generate a new MCP key for themselves. The answer SHALL contain the key, and it SHALL be the only time the system reveals that key. Generating a key SHALL immediately invalidate the user's previous key. A user SHALL NOT be able to generate a key for anyone else.

#### Scenario: Generating a first key

- **WHEN** `owner@example.com` holds no MCP key and generates one
- **THEN** the answer contains the new key
- **AND** an MCP call with that key acts as `owner@example.com`

#### Scenario: Regenerating replaces the old key

- **WHEN** `owner@example.com` holds a key and generates a new one
- **THEN** an MCP call with the old key is refused
- **AND** an MCP call with the new key is accepted

#### Scenario: A key is never shown again

- **WHEN** a key has been generated
- **THEN** no request, including reading one's own account or listing users, returns it

### Requirement: An MCP key is long, random and stored only as a hash

A key SHALL carry at least 256 bits from a cryptographically secure random source, written in URL-safe characters behind a fixed, recognisable prefix. The system SHALL store only a one-way hash of the key, so that a copy of the database does not yield a usable key.

#### Scenario: Keys are distinct and well formed

- **WHEN** keys are generated many times
- **THEN** no two are equal
- **AND** each starts with the fixed prefix and contains only URL-safe characters

#### Scenario: The database does not hold the key

- **WHEN** a key has been generated
- **THEN** no stored column contains the key's text
