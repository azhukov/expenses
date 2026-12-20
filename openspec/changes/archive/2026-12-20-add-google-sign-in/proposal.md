# Proposal

## Why

The deployed API has a public URL and no authentication. Anyone who finds `expenses-api-production-4d79.up.railway.app` can read, change or clear the ledger, and CORS only limits browsers (`add-railway-environment`, Risks). The ledger belongs to one person, so the fix needed is a locked door rather than accounts: only that person's Google account should be able to use the API.

## What Changes

- The HTTP interface requires a Google ID token on every request except the health probes and CORS preflights. The token is sent as `Authorization: Bearer`. The API checks the token's signature against Google's published keys, its issuer, its audience (this app's OAuth client ID), its expiry and `email_verified`, and accepts only email addresses on a configured allowlist. **BREAKING** for any caller of the API that is not the browser client.
- A missing or invalid token is answered `401`, and a valid token for an email not on the allowlist `403`. Both use the existing error shape and carry CORS headers, so the browser client can read them.
- Authentication settings fail closed. Outside Development the host refuses to start without a client ID and at least one allowed email. An explicit no-sign-in mode exists for local development, `docker compose` and e2e, and the host honours it only in the Development environment.
- CORS preflights allow the `authorization` header.
- The browser client shows a "Sign in with Google" screen until it holds a valid token, then sends the token with every ledger request. The token is kept with its expiry, so a reload or a new tab does not ask again within the hour.
- When the token expires, the client gets a new one silently where Google allows. A request refused with `401` is retried once after that. Where Google needs the user to act, the client asks for sign-in over the current screen and keeps that screen's state, so a review in progress is not lost. Opening capture renews a token that is close to expiry.
- The purchase screen loads the receipt image with the token, instead of an `<img src>` pointing at the API.
- The settings screen shows who is signed in and offers sign-out.
- The Google OAuth client ID reaches the client through `/config.js`, like the ledger address. Without one, the client does not sign in. If the ledger then answers `401`, the client says that sign-in is not configured.
- Railway's API healthcheck moves from `/units` to `/health/ready`, because `/units` will need a token.

Out of scope: the MCP host, which stays unauthenticated (see Impact); more than one user or per-user ledgers; cookies or server-side sessions; an app-issued token in exchange for Google's.

## Capabilities

### New Capabilities

- `access-control`: who may use the HTTP interface. Covers Google ID token validation, the email allowlist, the open health and preflight paths, the fail-closed settings, the Development-only no-sign-in mode, and how a refused request is answered.

### Modified Capabilities

- `api-surface`: the "Browser origins are allowed by configuration" requirement extends its preflight guarantee to the `authorization` header.
- `browser-client`: adds the sign-in gate, sending the token, renewing it in place without losing state, sign-out, loading the receipt image with the token, and the client ID served in `/config.js`.

## Impact

- **BE**: `Expenses.Api` gains JWT bearer authentication (`Microsoft.AspNetCore.Authentication.JwtBearer`), an authorization policy, an allowlist check and an `Authentication` configuration section with startup validation. The error shape gains `401` and `403` codes. `CrossOriginAccess` allows the `authorization` header. Application, Domain and Infrastructure are unchanged.
- **BE tests**: the integration harness needs a way to sign tokens with a local key and to configure the allowlist. Tests that start the host in the `Testing` or `Railway` environment must supply authentication settings.
- **FE**: `api/client.ts` and `api/writes.ts` attach the token and handle `401`. There is a new sign-in module around Google Identity Services, a sign-in screen and an in-place sign-in prompt. `PurchaseScreen` loads the image as a blob. Settings gains sign-out. `/config.js` serves `GOOGLE_CLIENT_ID`.
- **e2e**: unchanged. The e2e stack runs the API in Development with the no-sign-in mode and the client without a client ID.
- **Operations**: a Google Cloud OAuth client (Web) with the Railway FE origin and the local origins as authorised JavaScript origins. The consent screen stays in Testing with one test user. New Railway variables on the API (client ID, allowed email) and the FE (`GOOGLE_CLIENT_ID`), plus the healthcheck path change. The allowed email is a service variable and is never committed.
- **Remaining exposure**: the deployed MCP host (`expenses-production-cdf99c9c.up.railway.app`) still reads and writes the same ledger without authentication. After this change the API is protected but the ledger is not. Securing MCP is a separate follow-up change.
