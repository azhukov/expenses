# access-control Specification

## Purpose

Decides who may use the HTTP interface onto the ledger: a request is accepted only when it carries a valid Google ID token for an allowed email address, so that a public URL does not open the ledger to anyone who finds it.

## Requirements

### Requirement: Ledger requests require a Google identity

Every request to the HTTP interface SHALL carry a Google ID token as a bearer credential, except for the health probes and cross-origin preflights. A request without a token, or with a token the interface does not accept, SHALL be refused with status 401 and SHALL NOT read or change the ledger.

#### Scenario: A request without a token is refused

- **WHEN** a request lists purchases with no `Authorization` header
- **THEN** it is answered with status 401
- **AND** no purchases are returned

#### Scenario: A write without a token changes nothing

- **WHEN** a request records a purchase with no `Authorization` header
- **THEN** it is answered with status 401
- **AND** the ledger holds no new purchase

#### Scenario: A request with an accepted token succeeds

- **WHEN** a request lists purchases with a valid token for an allowed email
- **THEN** it succeeds exactly as it would have before sign-in was required

#### Scenario: A credential that is not a bearer token is refused

- **WHEN** a request carries an `Authorization` header with any scheme other than `Bearer`
- **THEN** it is answered with status 401

### Requirement: Only tokens Google issued for this client are accepted

The interface SHALL accept a token only if it is signed by one of Google's published keys, is issued by `accounts.google.com` or `https://accounts.google.com`, names the configured client ID as its audience, has not expired, and states that its email address is verified. Any other token SHALL be refused with status 401.

#### Scenario: Both of Google's issuer spellings are accepted

- **WHEN** a valid token for an allowed email names its issuer as `accounts.google.com`
- **OR** names it as `https://accounts.google.com`
- **THEN** the request succeeds

#### Scenario: A token signed by another key is refused

- **WHEN** a token is otherwise valid but is not signed by a key Google publishes
- **THEN** the request is answered with status 401

#### Scenario: A token from another issuer is refused

- **WHEN** a token names an issuer other than Google's
- **THEN** the request is answered with status 401

#### Scenario: A token for another client is refused

- **WHEN** a token's audience is a client ID other than the configured one
- **THEN** the request is answered with status 401

#### Scenario: An expired token is refused

- **WHEN** a token's expiry has passed, beyond a tolerance for clock skew of at most five minutes
- **THEN** the request is answered with status 401

#### Scenario: An unverified email is refused

- **WHEN** a token is otherwise valid but does not state that its email address is verified
- **THEN** the request is answered with status 401

### Requirement: Only allowed email addresses may use the ledger

The interface SHALL accept a valid token only when its email address is on the configured allowlist, compared without regard to letter case. A valid token for any other address SHALL be refused with status 403 and SHALL NOT read or change the ledger.

#### Scenario: An allowed address is accepted

- **WHEN** `owner@example.com` is allowed
- **AND** a request carries a valid token for `owner@example.com`
- **THEN** the request succeeds

#### Scenario: Letter case does not matter

- **WHEN** `owner@example.com` is allowed
- **AND** a request carries a valid token for `Owner@Example.com`
- **THEN** the request succeeds

#### Scenario: Another Google account is forbidden

- **WHEN** `owner@example.com` is the only allowed address
- **AND** a request carries a valid token for `someone@example.com`
- **THEN** it is answered with status 403
- **AND** no ledger data is returned

### Requirement: A refused request is answered in the interface's error shape

A request refused with 401 or 403 SHALL be answered in the interface's error shape, with a stable code that tells the two apart and a human-readable message. The message SHALL NOT include the token, and SHALL NOT say which check a rejected token failed. A refusal answered to an allowed browser origin SHALL carry the cross-origin headers, like any other response.

#### Scenario: A missing or rejected token has its own code

- **WHEN** a request is refused for lack of an accepted token
- **THEN** the response carries the error shape with a code distinct from the one for a forbidden address
- **AND** a `WWW-Authenticate: Bearer` header

#### Scenario: A forbidden address has its own code

- **WHEN** a request is refused because its address is not allowed
- **THEN** the response carries the error shape with a code distinct from the one for a missing token

#### Scenario: A refusal is readable cross-origin

- **WHEN** a request from an allowed browser origin is refused with 401
- **THEN** the response allows that origin

### Requirement: Health probes and preflights need no token

The liveness and readiness probes SHALL answer without a token, so that a platform healthcheck can reach them. A cross-origin preflight SHALL be answered without a token, because browsers never send credentials with one.

#### Scenario: The readiness probe answers without a token

- **WHEN** the readiness probe is requested with no `Authorization` header
- **THEN** it reports readiness as before

#### Scenario: A preflight is answered without a token

- **WHEN** an allowed origin sends a preflight for a `GET` carrying an `authorization` header
- **THEN** the preflight is answered and allows that header
- **AND** is not refused with 401

#### Scenario: Diagnostics need a token

- **WHEN** a diagnostics endpoint is requested with no `Authorization` header
- **THEN** it is answered with status 401

### Requirement: Sign-in settings fail closed

The host SHALL refuse to start, naming the missing setting, when sign-in is required and no client ID or no allowed email address is configured. An allowed entry that is not an email address SHALL also stop the host, naming the value. Leaving the settings out SHALL NOT turn sign-in off.

#### Scenario: A missing client ID stops the host

- **WHEN** the host starts in the `Railway` environment with no client ID configured
- **THEN** it does not start
- **AND** the failure names the client ID setting

#### Scenario: An empty allowlist stops the host

- **WHEN** the host starts in the `Railway` environment with a client ID and no allowed email address
- **THEN** it does not start
- **AND** the failure names the allowlist setting

#### Scenario: A malformed allowlist entry stops the host

- **WHEN** the host starts with `owner` configured as an allowed email address
- **THEN** it does not start
- **AND** the failure names the offending value

### Requirement: Sign-in can be switched off only in Development

The host SHALL offer a setting that switches sign-in off, under which every request is accepted without a token. It SHALL honour that setting only in the Development environment. In any other environment, the host SHALL refuse to start with sign-in switched off and SHALL say why.

#### Scenario: Development without sign-in accepts requests

- **WHEN** the host runs in the Development environment with sign-in switched off
- **AND** a request lists purchases with no `Authorization` header
- **THEN** it succeeds

#### Scenario: Switching sign-in off elsewhere stops the host

- **WHEN** the host starts in the `Railway` environment with sign-in switched off
- **THEN** it does not start
- **AND** the failure says that sign-in can be switched off only in Development

### Requirement: The Railway environment requires sign-in

When the host runs in the `Railway` environment, sign-in SHALL be required. The client ID and the allowed email addresses SHALL come from the environment the host is started with, and SHALL NOT be committed in that environment's configuration.

#### Scenario: Railway refuses an anonymous request

- **WHEN** the host runs in the `Railway` environment with a client ID and an allowed address configured
- **AND** a request lists categories with no `Authorization` header
- **THEN** it is answered with status 401
