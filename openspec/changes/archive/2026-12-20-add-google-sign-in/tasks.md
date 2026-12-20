# Tasks

## 1. Scaffolding (no behaviour; exempt from test-first)

- [x] 1.1 Add the `Microsoft.AspNetCore.Authentication.JwtBearer` package reference to `Expenses.Api` and verify `dotnet build BE/Expenses.sln` succeeds.
- [x] 1.2 Add an `Authentication` section to `appsettings.json` (`Mode: Google`, empty client ID and allowlist) and to `appsettings.Development.json` (`Mode: Off`), as in design D3. Verify by build only: nothing reads it yet.
- [x] 1.3 Extend the integration harness (`Harness/ExpensesApi.cs`) with a per-run RSA key, a static OpenID configuration in place of Google's discovery, and a token factory taking `iss`, `aud`, `exp`, `email` and `email_verified` (design D4). Verify the existing suite still passes unchanged, since the harness defaults to Development, where sign-in is off.

## 2. Settings fail closed (BE)

- [x] 2.0 Write failing integration tests for the `access-control` scenarios "A missing client ID stops the host", "An empty allowlist stops the host", "A malformed allowlist entry stops the host", "Development without sign-in accepts requests" and "Switching sign-in off elsewhere stops the host". Run them and see each fail for the expected reason.
- [x] 2.1 Implement the `Authentication` binding and startup validation (design D3), including the `Off`-only-in-Development check against the host environment. Verify the 2.0 tests pass.
- [x] 2.2 Give the tests that start the host in `Testing` or `Railway` (`CorsTests`, `HttpsTests`, `LedgerClearTests`, `LedgerExportTests`, `RailwayEnvironmentTests`) sign-in settings through the harness, and verify the full BE suite passes.

## 3. Token validation and the allowlist (BE)

- [x] 3.0 Write failing integration tests for:
  - "Ledger requests require a Google identity": a request without a token is refused, a write without a token changes nothing, a request with an accepted token succeeds, a credential that is not a bearer token is refused
  - "Only tokens Google issued for this client are accepted": both of Google's issuer spellings are accepted; a token signed by another key, from another issuer or for another client is refused; an expired token is refused; an unverified email is refused
  - "Only allowed email addresses may use the ledger": an allowed address is accepted, letter case does not matter, another Google account is forbidden

  Use the token factory from 1.3. Run them and see each fail.
- [x] 3.1 Configure JWT bearer authentication against `https://accounts.google.com` with the audience, both issuers and the clock skew, and a fallback authorization policy requiring `email_verified` and an allowlisted email (design D1). Verify the 3.0 tests pass.
- [x] 3.2 Update tests in `Testing` and `Railway` that call ledger endpoints to send a factory token, and verify the full BE suite passes.

## 4. Refusals, open paths and CORS (BE)

- [x] 4.0 Write failing integration tests for:
  - "A missing or rejected token has its own code" (including `WWW-Authenticate: Bearer`)
  - "A forbidden address has its own code"
  - "A refusal is readable cross-origin"
  - "The readiness probe answers without a token"
  - "A preflight is answered without a token"
  - "Diagnostics need a token"
  - the `api-surface` scenario "The sign-in header is allowed"
  - the updated "Requests without an origin are unaffected"

  Also assert that a refusal's message does not contain the token. Run them and see each fail.
- [x] 4.1 Rewrite challenge and forbid responses to `ErrorResponse` with `auth.unauthenticated` and `auth.forbidden`, logging the rejection reason (and the email and `sub` on a 403) without returning it (design D2). Verify the error-shape tests pass.
- [x] 4.2 Order the pipeline as CORS, then errors, then authentication, then authorization. Mark the health probes `AllowAnonymous` and add `authorization` to the CORS allowed headers. Verify all 4.0 tests pass.
- [x] 4.3 Write a failing test for "Railway refuses an anonymous request" (in `Railway`, with sign-in settings supplied), then confirm it passes once 3.1–4.2 are in place. If it passes on the first run, treat it as broken until it is seen failing with the policy removed.
- [x] 4.4 Documentation (exempt): in `BE/README.md`, replace "The API has no authentication" with the sign-in model, the `Authentication` settings, the Development-only `Off` mode, and that the MCP host remains unauthenticated. Verify the README's settings names match `appsettings.json`.

## 5. Client configuration and the sign-in module (FE)

- [x] 5.0 Write failing tests for:
  - "The client ID is served with the ledger address" (the `/config.js` contents with `GOOGLE_CLIENT_ID` set and unset)
  - the sign-in module against a fake GIS: a token is stored with its expiry and email; "An expired token is not sent"; `renew()` reports `needs-user` when GIS gives no credential; `signOut()` clears the stored token and disables auto-select

  Run them from the uppercase `C:\` path and see each fail.
- [x] 5.1 Serve `googleClientId` in `/config.js` from `GOOGLE_CLIENT_ID` without making it required (design D9). Verify the config test passes.
- [x] 5.2 Implement `auth/` around Google Identity Services behind the seam in design D5, holding the token in `localStorage`. Verify the module tests pass.

## 6. Sending the token and renewing it (FE)

- [x] 6.0 Write failing tests for:
  - "A read carries the token"
  - "An upload carries the token"
  - "No client ID means no sign-in" (no `Authorization` header)
  - "A silent renewal repeats the request"
  - "A request is repeated at most once"
  - "A ledger that requires sign-in names the missing setting"
  - a 403 clears the token and is not retried

  Use the faked sign-in module. Run them and see each fail.
- [x] 6.1 Route `read`, `send` and every call in `writes.ts` through one request function that attaches the token, renews on a 401 and repeats once with the same body (design D6). Verify the 6.0 tests pass and the existing `client`, `reads` and `writes` tests still pass.

## 7. Sign-in screen, in-place prompt and sign-out (FE)

- [x] 7.0 Write failing component tests for:
  - "A first visit asks for sign-in"
  - "Signing in shows the requested screen"
  - "An account that is not allowed is told so"
  - "A reload keeps the user signed in"
  - "A review in progress survives a sign-in" (edit a line on the capture review screen, have confirm get a 401 that needs the user, sign in, and assert the edits remain and confirm needs nothing re-entered)
  - "The signed-in account is shown"
  - "Signing out returns to sign-in"

  Run them and see each fail.
- [x] 7.1 Add the sign-in gate above the router and the sign-in screen (design D7). Verify the gate scenarios pass.
- [x] 7.2 Add the root-level in-place sign-in overlay that resolves a pending renewal without unmounting routes (design D6). Verify "A review in progress survives a sign-in" passes.
- [x] 7.3 Show the signed-in email and a sign-out control in Settings. Verify the sign-out scenarios pass.
- [x] 7.4 Run the `fe-style-fix` checks (`npm run format`, `lint:fix`, `tsc`, structure rules) for the new `auth/` directory and components, and verify the FE workflow is clean.

## 8. Capture renewal and the receipt image (FE)

- [x] 8.0 Write failing tests for "A nearly expired token is renewed at capture", "A renewal that needs the user does not stand before the camera", "A fresh token is not renewed", "The image request is signed in" and "An image that fails to load is reported in place". Also extend the existing "The receipt image is shown" test to the fetched image. Run them and see each fail.
- [x] 8.1 Start a silent renewal on capture mount when fewer than 10 minutes remain, without awaiting it before the viewfinder, and ignore `needs-user` (design D7). Verify the capture tests pass and the existing capture-opens-camera tests still pass.
- [x] 8.2 Load the receipt image in `PurchaseScreen` as a Blob through the request function, revoke the object URL on unmount, and report a failure in place (design D8). Verify the 8.0 image tests pass.
- [x] 8.3 Documentation (exempt): in `FE/README.md`, replace the "There is no authentication" note with how sign-in works, `GOOGLE_CLIENT_ID`, and running locally without it. Verify the variable name matches `vite.config.ts`.

## 9. Integration and deployment

- [x] 9.1 Run the full e2e suite (`./test-e2e.sh`) against the Development stack and verify it passes unchanged, which confirms that `Off` mode and no client ID keep e2e working.
- [x] 9.2 Documentation (exempt): add the Google Cloud OAuth client setup, the Railway variables (`Authentication__Google__ClientId`, `Authentication__AllowedEmails__0`, `GOOGLE_CLIENT_ID`) and the healthcheck path `/health/ready` to the Railway section of `BE/README.md` (design Migration Plan, D10). Verify every name matches code and settings.
- [x] 9.3 Manual check after deploying: on the phone, sign in, capture and confirm a receipt, open a purchase with an image, wait past the hour, save an edit, and sign out. Record which renewal path iOS took (silent, One Tap or in-place prompt).

## Workflow follow-up

- Propose a separate change to authenticate the deployed MCP host.
- Archive this change after review and the manual check in 9.3.
