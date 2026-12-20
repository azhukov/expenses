# Proposal

## Why

`add-google-sign-in` put the signed-in account and "Sign out" at the bottom of Settings, under every unit's aliases. On a phone you have to scroll past all of them to see which Google account is in use. Sign-out also leaves two things behind:
- the ledger data the client already loaded stays in memory behind the sign-in screen;
- other open tabs keep using their copy of the token for up to an hour.

## What Changes

- The home screen names the signed-in account in its tools row, beside "Settings" and "Export", as quiet text. It shows only the part of the address before the `@`. It is not a control.
- Settings shows its Account section first, above Units and Ledger.
- Whenever the client stops being signed in, it drops the ledger data it holds in memory. That covers signing out, a session that ends after a failed renewal, and an account the ledger refuses. After signing in again, everything is fetched afresh.
- Open tabs share sign-in. Signing out in one tab signs out the others. A token obtained in one tab, by signing in or by renewal, is used by the others. A tab showing the in-place sign-in prompt closes it and carries on.

Out of scope:
- Signing out of Google itself.
- Ending sessions on other devices. Tokens are stateless, so this is not possible.
- Sharing sign-in between the iOS home-screen app and Safari, which keep separate storage.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `browser-client`:
  - "The user can see who is signed in and sign out" puts the account first in Settings.
  - New requirements: the home screen names the account; leaving sign-in drops ledger data held in memory; sign-in is shared between open tabs.

## Impact

- **FE only.**
  - `routes/Home.tsx` and its CSS module gain the account name in the tools row.
  - `routes/Settings.tsx` reorders its sections.
  - `auth/SignInGate.tsx` clears the query cache when the client leaves signed-in, so it now needs a `QueryClientProvider` above it.
  - `auth/signIn.ts` and `auth/heldToken.ts` listen for changes to the held token made in other tabs.
  - Tests that render the gate without a query client need one.
- **BE, API, e2e, operations:** unchanged.
