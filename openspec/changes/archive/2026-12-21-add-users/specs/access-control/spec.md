# Spec Delta

## MODIFIED Requirements

### Requirement: Only allowed email addresses may use the ledger

The interface SHALL accept a valid token only when its email address belongs to a registered user, compared without regard to letter case. A valid token for any other address SHALL be refused with status 403 and SHALL NOT read or change the ledger. An address is allowed from the moment an administrator adds it and stops being allowed the moment it is deleted, without the host restarting.

#### Scenario: An allowed address is accepted

- **WHEN** `owner@example.com` is a user
- **AND** a request carries a valid token for `owner@example.com`
- **THEN** the request succeeds

#### Scenario: Letter case does not matter

- **WHEN** `owner@example.com` is a user
- **AND** a request carries a valid token for `Owner@Example.com`
- **THEN** the request succeeds

#### Scenario: Another Google account is forbidden

- **WHEN** `owner@example.com` is the only user
- **AND** a request carries a valid token for `someone@example.com`
- **THEN** it is answered with status 403
- **AND** no ledger data is returned

#### Scenario: A newly added user is admitted without a restart

- **WHEN** a request with a valid token for `friend@example.com` has been answered with status 403
- **AND** an administrator then adds `friend@example.com`
- **THEN** the same request now succeeds

### Requirement: Sign-in can be switched off only in Development

The host SHALL offer a setting that switches sign-in off, under which every request is accepted without a token and acts as the first administrator. It SHALL honour that setting only in the Development environment. In any other environment, the host SHALL refuse to start with sign-in switched off and SHALL say why.

#### Scenario: Development without sign-in accepts requests

- **WHEN** the host runs in the Development environment with sign-in switched off
- **AND** a request lists purchases with no `Authorization` header
- **THEN** it succeeds
- **AND** it lists the first administrator's purchases

#### Scenario: Switching sign-in off elsewhere stops the host

- **WHEN** the host starts in the `Railway` environment with sign-in switched off
- **THEN** it does not start
- **AND** the failure says that sign-in can be switched off only in Development

### Requirement: The Railway environment requires sign-in

When the host runs in the `Railway` environment, sign-in SHALL be required. The client ID and the bootstrap administrator SHALL come from the environment the host is started with, and SHALL NOT be committed in that environment's configuration or anywhere else in the repository.

#### Scenario: Railway refuses an anonymous request

- **WHEN** the host runs in the `Railway` environment with a client ID and a claimed administrator
- **AND** a request lists categories with no `Authorization` header
- **THEN** it is answered with status 401

## ADDED Requirements

### Requirement: Sign-in and bootstrap settings fail closed

The host SHALL refuse to start, naming the missing setting, when sign-in is required and no client ID is configured, or when the first administrator has not been claimed and no bootstrap administrator is configured. A bootstrap administrator that is not an email address SHALL also stop the host, naming the value. Leaving the settings out SHALL NOT turn sign-in off.

#### Scenario: A missing client ID stops the host

- **WHEN** the host starts in the `Railway` environment with no client ID configured
- **THEN** it does not start
- **AND** the failure names the client ID setting

#### Scenario: An unclaimed ledger without a bootstrap administrator stops the host

- **WHEN** the host starts on a ledger whose first administrator has not been claimed
- **AND** no bootstrap administrator is configured
- **THEN** it does not start
- **AND** the failure names the bootstrap administrator setting

#### Scenario: A claimed ledger needs no bootstrap administrator

- **WHEN** the host starts on a ledger whose first administrator has been claimed
- **AND** no bootstrap administrator is configured
- **THEN** it starts

#### Scenario: A malformed bootstrap administrator stops the host

- **WHEN** the host starts with `owner` configured as the bootstrap administrator
- **THEN** it does not start
- **AND** the failure names the offending value

### Requirement: Every request acts as exactly one user

An accepted request SHALL act as the user its credential identifies, for its whole duration. Nothing a request reads or changes SHALL depend on any other user, except data every user shares: categories, units, unit aliases and merchants.

#### Scenario: Two users in turn

- **WHEN** `owner@example.com` and `friend@example.com` each own purchases
- **AND** each lists purchases over the same range
- **THEN** each sees only their own purchases

### Requirement: The MCP host requires a user key

Every MCP tool call SHALL act as the user whose MCP key accompanies it. Over stdio, the key SHALL come from the host's configuration, and the host SHALL refuse to start, naming the setting, when the key is missing or belongs to no user. Over HTTP, each request SHALL carry the key as a bearer credential. A missing or unknown key SHALL be refused with status 401 and SHALL NOT read or change the ledger.

#### Scenario: stdio without a key does not start

- **WHEN** the MCP host starts over stdio with no key configured
- **THEN** it does not start
- **AND** the failure names the key setting

#### Scenario: stdio with an unknown key does not start

- **WHEN** the MCP host starts over stdio with a key that belongs to no user
- **THEN** it does not start
- **AND** the failure does not contain the key

#### Scenario: An HTTP tool call without a key is refused

- **WHEN** an MCP request over HTTP lists purchases with no `Authorization` header
- **THEN** it is answered with status 401
- **AND** no purchases are returned

#### Scenario: A tool call acts as the key's user

- **WHEN** an MCP request over HTTP carries `friend@example.com`'s key
- **AND** records a purchase
- **THEN** the purchase belongs to `friend@example.com`

#### Scenario: A regenerated key takes effect over HTTP at once

- **WHEN** `friend@example.com` regenerates their key
- **THEN** the next MCP request over HTTP carrying the old key is answered with status 401

#### Scenario: A regenerated key takes effect over stdio at once

- **WHEN** an MCP host is running over stdio with `friend@example.com`'s key
- **AND** `friend@example.com` regenerates their key
- **THEN** the host's next tool call reports that its key is no longer valid
- **AND** reads and changes nothing

### Requirement: A key is never written to logs or errors

No refusal, error message or log entry SHALL contain an MCP key or a Google token, whether accepted or rejected.

#### Scenario: A refused key is not echoed

- **WHEN** an MCP request over HTTP carries a key that belongs to no user
- **THEN** neither the response nor the log contains that key

## REMOVED Requirements

### Requirement: Sign-in settings fail closed

**Reason**: The allowlist it guards is retired; who may sign in is now held in the users table. Its fail-closed rules for the client ID carry over, and the allowlist rules are replaced by rules for the bootstrap administrator.

**Migration**: See "Sign-in and bootstrap settings fail closed". Replace `Authentication__AllowedEmails__0` with `Authentication__BootstrapAdmin` before deploying.
