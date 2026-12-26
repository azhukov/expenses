# Design

## Context

See proposal.md for motivation. What shapes the approach:

- The API is complete: `GET /users`, `POST /users`, `PUT /users/{id}/admin`, `DELETE /users/{id}`,
  and `GET /me` with `isAdmin` (add-users D11). Admission takes effect on the next request, so an
  invitation carries information, never access.
- `ledgerFetch` calls `session.forbidden()` on **every** 403, which forgets the token and shows "this
  account may not use the ledger". The API has two 403 codes: `auth.forbidden` (not a user) and
  `auth.not_administrator` (a user who may not manage users). Until now no screen could receive the
  second.
- The deployment has no email domain of its own, and Railway blocks outbound SMTP below its Pro plan.
- `FE/structure.config.json` fixes the layers: `api` 0, `auth` 1, `components` 2, `routes` 3.

## Goals / Non-Goals

**Goals:**

- Managing users never needs a hand-written HTTP request.
- The API stays the only place that decides who may manage users. What the client hides is a
  convenience, not a guard.

**Non-Goals:**

- A mail port in the backend "for later". If automatic sending is wanted, it is its own change.
- A general role or permission system in the client.

## Decisions

### D1 — A route of its own, linked from settings

`/settings/users`, in `routes/Users.tsx`. The settings screen shows a "Users" section with a link when
`useMyAccount()` reports `isAdmin`. While the account is loading or cannot be read, no link is shown.

*Alternative:* a panel on the settings screen, like the MCP key. Rejected: a list with per-row actions
would push the units further down for something used a few times a year.

### D2 — The screen reads the account first, then the users

`Users` reads `/me` and requests `/users` only when `isAdmin` is true, so a user who is not an
administrator never triggers a refusal. The account also supplies the signed-in address, which marks
the user's own row. It comes from `/me` rather than from sign-in because Development without sign-in
has no token, yet still acts as a user.

The list is cached under `queryKeys.users` with `staleTime: 0`. Every accepted change invalidates it
rather than patching it, as the unit aliases do. `SignInGate` already clears the cache when sign-in
is left.

### D3 — Only `auth.not_administrator` is exempt from ending sign-in

On a 403, `ledgerFetch` reads the code from a clone of the response, so that callers can still read
the body. It calls `session.forbidden()` unless the code is `auth.not_administrator`. A 403 with any
other code, or with no readable body, ends sign-in as it does today.

When any call on the users screen fails with `auth.not_administrator`, the screen invalidates
`queryKeys.account` and removes `queryKeys.users`. `/me` then answers `isAdmin: false`, and the screen
shows its "only an administrator" state through the same path as D2.

*Alternative:* call `forbidden()` only for `auth.forbidden`. Rejected: an unrecognised 403, from a
proxy for example, would then leave the app open with every request failing.

### D4 — The invitation is a `mailto:` link

A pure module, `src/api/invitation.ts`, builds the text and the link from an email address and an
origin. It sits in `api` because it is a leaf with no React in it, and both the screen and any
component may import it.

- "Send invitation" is an `<a href="mailto:…">`, not a button that sets `location`, so the browser
  treats it as the link it is.
- The address, subject and body each go through `encodeURIComponent`, and lines are joined with CRLF
  (`%0D%0A`), as RFC 6068 requires. Encoding the address is what stops `?` or `&` in it from adding
  a `bcc`. `URLSearchParams` is not used, because it writes spaces as `+`, which mail apps show
  literally.
- The origin is `window.location.origin`, so there is no setting to keep in step with the domain.

*Alternatives:* Resend or Brevo (both need an owned domain to send well), the Gmail API (OAuth and a
stored refresh token), and Gmail SMTP (blocked on the current Railway plan). None is worth it for a
handful of invitations, and a message from the administrator's own address is one the recipient
recognises.

### D5 — The wording

Subject: `You're invited to Expenses`

```
Hi! I've given you access to Expenses, where you can track your spending by scanning receipts.

Open {origin} and choose "Sign in with Google", using this address: {email}

Google may show {host} instead of the app's name. That's expected.
```

The mail app lets the administrator edit it before sending, so it is not configurable.

### D6 — No self-service removal

The signed-in user's row has no delete and no role control. The API allows an administrator to step
down when another remains, and that is unchanged, but here one mistaken tap would lock the user out
of the screen or of the whole ledger. Another administrator can do it instead. It also means the last
administrator's row never offers an action the API would refuse. The conflict can still arise when two
administrators act at once, and is then reported like any other rejection.

### D7 — Deleting asks first, changing a role does not

Deletion opens `DeleteUserDialog`, built like `DeletePurchaseDialog`: an `alertdialog`, focus on Cancel,
Escape closes it, and failures appear inside it. A role change is undone by the same control and
exposes nobody's purchases, so it applies at once.

### D8 — Google scopes stay as they are

The app needs only the email address, but the "Sign in with Google" button has no scope setting: its
token always carries name and picture as well. Requesting only `openid email` would mean replacing the
button and its silent renewal with an OAuth flow. The app reads nothing but the email, so this is
documented rather than changed.

## Risks / Trade-offs

- **[No mail app is set up, so "Send invitation" appears to do nothing]** → The page cannot detect
  this. "Copy invitation" is always beside it.
- **[The clipboard is unavailable, as on the plain-http LAN address]** → The text is shown for
  selecting by hand.
- **[An invitation sent from a local or LAN client carries that address]** → The link is visible in
  the message before it is sent. Invite from the deployed client.
- **[The administrator forgets to press Send]** → The person can sign in anyway, and the invitation
  stays available on their row.
- **[Google's behaviour for people who are not test users is taken from its documentation]** → The
  owner checks it with a second account before inviting anyone (Migration Plan).

## Migration Plan

1. Deploy the client. There is no API, database or variable change.
2. In Google Cloud Console, set the consent screen: user type External, an app name and support
   email, no logo, and the scopes `openid`, `email` and `profile` only. Publish it to *In production*.
3. Add a second Google account that was never a test user, and sign in with it. Delete it afterwards.

**Rollback:** redeploy the previous client. Users already added stay users.
