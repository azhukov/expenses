# Spec Delta

## ADDED Requirements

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

- **WHEN** the user signs in with a Google account the ledger answers with status 403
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

The settings screen SHALL show the email address of the signed-in account and SHALL offer to sign out. Signing out SHALL discard the held token, SHALL stop Google from selecting the account automatically next time, and SHALL return to the sign-in screen.

#### Scenario: The signed-in account is shown

- **WHEN** the user opens settings while signed in as `owner@example.com`
- **THEN** the screen shows `owner@example.com`

#### Scenario: Signing out returns to sign-in

- **WHEN** the user signs out
- **THEN** the sign-in screen is shown
- **AND** reloading the page shows the sign-in screen again
