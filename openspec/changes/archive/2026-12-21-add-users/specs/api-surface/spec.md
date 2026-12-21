# Spec Delta

## MODIFIED Requirements

### Requirement: Both interfaces expose the same behaviour

Every ledger operation reachable over HTTP SHALL be reachable over MCP with the same effect, and the reverse, except for receipt capture, receipt image download, confirming a capture's temporary image bytes directly (as opposed to confirming with the already-captured key), clearing the ledger of all purchases, exporting the ledger as a file, managing users, reading one's own account and generating an MCP key, which are HTTP-only. An operation invoked over either interface by the same user SHALL produce the same result, the same validation outcome, and the same change to stored data. Neither interface SHALL contain business rules of its own.

#### Scenario: Same operation over either interface

- **WHEN** an identical purchase is recorded over HTTP and, separately from an empty ledger, over MCP
- **THEN** both produce the same stored purchase

#### Scenario: Same validation outcome

- **WHEN** a purchase whose expenses do not sum to its amount is submitted over either interface
- **THEN** both reject it and report the same discrepancy

#### Scenario: Duplicate guard spans interfaces

- **WHEN** a purchase is recorded over MCP with `owner@example.com`'s key
- **AND** the same occurrence and amount is then submitted over HTTP signed in as `owner@example.com`
- **THEN** the existing purchase is returned rather than a new one being created

#### Scenario: Clearing is not offered over MCP

- **WHEN** the MCP tools are listed
- **THEN** no tool deletes purchases, singly or all at once

#### Scenario: Exporting is not offered over MCP

- **WHEN** the MCP tools are listed
- **THEN** no tool exports the ledger as a file
- **AND** purchases in a date range remain readable through the listing tool

#### Scenario: Users and keys are not managed over MCP

- **WHEN** the MCP tools are listed
- **THEN** no tool lists, adds, changes or deletes users
- **AND** no tool generates or reveals an MCP key

## ADDED Requirements

### Requirement: Users are managed over HTTP

The HTTP interface SHALL let an administrator list users, add a user by email address, delete a user, and grant or revoke administrator, answering in the existing error shape. A caller who is not an administrator SHALL be answered with status 403 and a code distinct from that of an address that may not sign in. A refused deletion or demotion SHALL be answered as a conflict with a stable code.

#### Scenario: Adding a user over HTTP

- **WHEN** an administrator adds `friend@example.com` over HTTP
- **THEN** the response reports creation and carries the user with their identifier, address and administrator flag

#### Scenario: Adding an existing address over HTTP

- **WHEN** an administrator adds an address that is already a user
- **THEN** the response is a conflict with a stable error code

#### Scenario: A non-administrator over HTTP

- **WHEN** a user who is not an administrator lists users over HTTP
- **THEN** the response has status 403 and a code distinct from the one for an address that may not sign in

#### Scenario: Deleting a user who owns purchases over HTTP

- **WHEN** an administrator deletes a user who owns 3 purchases
- **THEN** the response is a conflict with a stable error code stating 3 purchases

### Requirement: One's own account and MCP key are available over HTTP

The HTTP interface SHALL let any signed-in user read their own account and generate a new MCP key for themselves. The answer to generating a key SHALL carry the key and SHALL instruct caches not to store it.

#### Scenario: Generating a key over HTTP

- **WHEN** a signed-in user generates an MCP key over HTTP
- **THEN** the response carries the key
- **AND** the response forbids caching

#### Scenario: Reading one's own account over HTTP

- **WHEN** a signed-in user reads their own account over HTTP
- **THEN** the response carries their address, administrator flag and whether they hold a key
