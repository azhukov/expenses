# Design

## Context

How sign-in works today (`add-google-sign-in` D5–D7):
- `SignIn` in [auth/signIn.ts](../../../FE/src/auth/signIn.ts) holds the token, copied to `localStorage` under `expenses.signIn` by [auth/heldToken.ts](../../../FE/src/auth/heldToken.ts).
- Its state (`signed-in` / `signed-out` / `forbidden`, plus the email) is read through `useSignIn`.
- `SignInGate` sits inside `QueryClientProvider` in [App.tsx](../../../FE/src/App.tsx). It shows the sign-in screen instead of the router whenever the status is not `signed-in`.
- `signOut()`, `expired()` and `forbidden()` are the three ways out of `signed-in`.

Constraints:
- The FE's layer rules (`structure.config.json`) allow `routes` (3) to import `auth` (1). They forbid `api` (0) from importing either.
- Home's tools row is right-aligned muted text, kept quiet so that capture stays the one prominent control (`receipt-design-identity` D7).

## Goals / Non-Goals

**Goals:**
- One rule drops the cached ledger data for every way out of `signed-in`, not one call per exit.
- Tabs agree on sign-in with nothing more than what is already stored.

**Non-Goals:**
- A shared session between the iOS home-screen app and Safari (separate storage), or between browsers.
- Showing the full address anywhere except Settings.

## Decisions

### D1 — The account name sits at the left of Home's tools row

- Home reads `useSignIn()` and, while `signed-in`, puts a `<span>` before the Settings link. It holds the text before the first `@`, or the whole address if there is no `@`.
- The row changes from `justify-content: flex-end` to `space-between`, with Settings and Export grouped on the right.
- The name uses the tools' muted colour and size, and truncates with an ellipsis rather than wrapping. It is not a link: sign-out stays in Settings, a screen away like the other deliberate actions.
- With no sign-in, nothing is rendered and the row looks as it does today.

**Alternatives rejected:**
- Putting the name in `MonthHeader`: that header is about the month's total, not the session.
- A separate row: it costs vertical space above the recent list on small phones.

### D2 — Settings renders Account first

The Account section moves above Units and Ledger. Its content is unchanged.

### D3 — The gate clears the query cache whenever the status leaves `signed-in`

`SignInGate` takes the query client with `useQueryClient()`. In an effect keyed on the status, it calls `queryClient.clear()` whenever the status is not `signed-in`.

**Why the gate:**
- It already turns that status into "the app is not shown", so the routes are unmounted at that moment and no query is observed.
- It covers `signOut`, `expired`, `forbidden` and a sign-out arriving from another tab (D4) without any of them knowing about React Query.
- Running once on a first signed-out load does no harm, because the cache is empty then.

**Consequence:** the gate now needs a `QueryClientProvider` above it. `App.tsx` already has one. Tests that render the gate without one (`SignInGate.test.tsx`, and any other that lacks it) gain one in their render helper.

**Alternatives rejected:**
- Clearing in the Sign out button's handler: it misses `expired` and `forbidden`.
- Handing `SignIn` a "signed out" callback from `App.tsx`: that makes a second channel beside the state the gate already follows.
- `useContext(QueryClientContext)`, so the gate works without a provider: that keeps tests passing by not testing the behaviour.

### D4 — Tabs follow the held token through the `storage` event

- `heldToken.ts` gains `watchHeldToken(onChange, target = window)`. It listens for `storage` events whose `key` is `expenses.signIn`, or is `null`, which means storage was cleared. It calls back with the newly held token (read and validated like `readHeldToken`), or `null` when the token was removed.
- **As built:** the signature is `watchHeldToken(onChange, now, target = window)`. It takes the clock so that a token arriving already expired is ignored, using the same check as `readHeldToken`.
- `SignIn` subscribes in its constructor. The event target is a constructor parameter that defaults to `window`, so tests pass their own and nothing outlives a test.

When a token arrives from another tab and it has not expired, `SignIn` adopts it:
- `held` is set and the status becomes `signed-in` with that email;
- waiting renewals and askers are released with the token, which closes the in-place prompt and repeats the refused request (the third scenario of "Sign-in is shared between open tabs").

This shares one internal `adopt(held)` path with `accept`. The difference is that `adopt` does not write to storage, so a tab never writes back what another tab wrote.

When the token is removed in another tab:
- if this tab is signed in, it forgets its token in memory, releases askers with `null`, and goes to `signed-out`;
- it does not call `disableAutoSelect` again, because the tab that signed out already did, and Google keeps that setting for the browser, not the tab.

A `forbidden` tab that receives a valid token becomes `signed-in`. Removal in another tab after `forbidden` arrives as plain `signed-out`, because only the refused tab names the refused account.

**Why `storage` over `BroadcastChannel`:** the token is already in `localStorage`, and browsers fire `storage` events in the *other* tabs only. That gives exactly the semantics needed, with no message format to keep in step with what is stored.

## Risks / Trade-offs

- [Two tabs renew at once and each gets a different valid token] → each adopts whichever arrives last. Both are valid, and nothing relies on the tabs holding the same one.
- [Storage is blocked (some private windows)] → `storage()` is already null-tolerant. There is no event and no sharing, and each tab behaves as it does today.
- [Truncated name is ambiguous between two accounts with the same local part] → the allowlist has one address, and Settings shows the full one.
- [Clearing the cache on `expired` drops data the user was looking at] → the screens are already unmounted by then, and signing in fetches it again.

## Migration Plan

Deploy the FE alone. There is no change to storage or data. Rollback is the previous FE build.
