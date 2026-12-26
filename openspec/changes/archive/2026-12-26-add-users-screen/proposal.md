# Proposal

## Why

An administrator can already admit people to the ledger, but only by calling the HTTP API by hand:
add-users left the screen for a later change. Nothing helps the administrator tell a new person that
they have been admitted, or which address to sign in with.

## What Changes

- A users screen at `/settings/users`, reached from the settings screen and offered only to
  administrators. It lists every user and lets an administrator add one by email address, delete
  one, and grant or revoke administrator.
- Each user has an invitation. "Send invitation" opens the administrator's own mail app with the
  recipient, subject and text filled in, and "Copy invitation" puts the text on the clipboard. The
  system sends no email itself.
- An administrator's own row offers no way to delete or demote themselves.
- A refusal because the caller is not an administrator no longer signs the user out. Today the client
  treats every 403 as "this account may not use the ledger".
- The Google sign-in instructions are corrected: which scopes the consent screen lists, that the
  project may be published, and that people need not be added as test users.

Out of scope: sending email from the server, invitation tokens or an accept step, recording who has
signed in, requesting fewer Google scopes, and any change to the API.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `browser-client`: gains the users screen and the invitation, and tells a refusal of the account
  apart from a refusal to manage users.

## Impact

- **FE**: a new route and screen, a link on the settings screen, client calls for the four existing
  `/users` endpoints, the invitation text, and the 403 handling in `src/api/client.ts`.
- **BE**: no code change. `BE/README.md` gets the corrected Google sign-in instructions.
- **Dependencies**: none added. No email provider, secret or deployment variable.
- **Google Cloud Console**: the owner sets up the consent screen by hand.
