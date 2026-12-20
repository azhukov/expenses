# Design

## Context

- The client and the API sit on separate Railway origins, and the client calls the API directly with no proxy (`configure-api-url-and-cors` D1/D2). The two `*.up.railway.app` hosts are very likely cross-site, so an API cookie would be a third-party cookie, which Safari blocks. The user ruled out cookies and a custom domain.
- CORS allows only `accept` and `content-type` and never credentials ([CrossOriginAccess.cs](../../../BE/Expenses.Api/CrossOriginAccess.cs)). The pipeline is CORS, then the error handler, then health, then controllers ([Program.cs](../../../BE/Expenses.Api/Program.cs)).
- Every ledger request in the client goes through about seven `fetch` calls in `api/client.ts` and `api/writes.ts`. The only API URL loaded without `fetch` is the receipt `<img src>` in `routes/PurchaseScreen.tsx`. Export already fetches a Blob.
- Integration tests start the host in Development by default. Some use `Testing` or `Railway` (`Harness/ExpensesApi.cs`). The e2e stack runs the API in Development.
- Railway's API healthcheck was set to `/units` (`add-railway-environment` D5). The `/health` and `/health/ready` probes exist now.

## Goals / Non-Goals

**Goals:**
- Nothing the API serves is reachable without a Google identity on the allowlist, except the health probes.
- Most tests never need Google: every check except the live key download can be exercised with a locally generated key.
- Token expiry never costs the user a review in progress.

**Non-Goals:**
- Authenticating the MCP host (see Risks).
- Tokens issued by the API itself, refresh tokens, revocation lists.
- Any authorization finer than "allowed or not".

## Decisions

### D1 — Google ID tokens go straight to the API as bearer tokens

The client gets an ID token from Google Identity Services and sends it as `Authorization: Bearer`. The API validates it with the standard JWT bearer handler, configured with `Authority = https://accounts.google.com` so signing keys come from Google's discovery document and are refreshed automatically. Validation sets:
- `ValidAudience` to the client ID
- `ValidIssuers` to both `accounts.google.com` and `https://accounts.google.com`
- `ClockSkew` of at most 5 minutes

A fallback authorization policy then requires an email on the allowlist.

**As built:** `email_verified` is checked in the bearer handler's `OnTokenValidated` event rather than in the policy. An unverified address therefore fails authentication (401), as the spec requires, instead of authorization (403). `MapInboundClaims` is off, so claims keep Google's names.

**Dependency note:** JwtBearer 10.0.11 depends, through Microsoft.IdentityModel 8.x, on `Microsoft.Bcl.Cryptography` 10.0.2. That version carries advisory GHSA-jhxf-6qff-p2jg, which the restore audit turns into a build error. `Expenses.Api` pins 10.0.16 directly.

**Why:** this was the user's choice over an exchange for an app token (option C in exploration). There is no signing secret to manage and nothing to revoke, and the API keeps no session.

**Alternatives rejected:**
- Cookie session: cross-site cookies would break on iOS.
- App-token exchange: fewer re-prompts but more moving parts. Declined.

### D2 — 401 for identity, 403 for the allowlist, both in the error shape

The handler's challenge and forbid responses are rewritten to the existing `ErrorResponse`:
- `auth.unauthenticated` (401), with `WWW-Authenticate: Bearer`
- `auth.forbidden` (403)

The rejection reason, such as "expired" or "wrong audience", is logged at Information level and never returned (spec: "does not say which check failed"). For a 403 the log records the token's email and `sub`, which is what the user needs to correct the allowlist.

**Why:** the client distinguishes "renew and retry" from "this account is not allowed" by code, keeping the client's rule of having no error vocabulary of its own.

**Pipeline order:** CORS → error handling → authentication → authorization → endpoints. CORS stays first so refusals carry its headers. Health probes are mapped with `AllowAnonymous`. Controllers get the policy as the fallback policy, so a new controller is protected by default rather than by remembering an attribute.

### D3 — One `Authentication` section with an explicit mode, failing closed

```json
"Authentication": {
  "Mode": "Google",                    // or "Off"
  "Google": { "ClientId": "…apps.googleusercontent.com" },
  "AllowedEmails": [ "…" ]
}
```

- `appsettings.json` sets `Mode: Google` with no client ID and no emails, so a host nobody configured refuses to start. This follows the CORS binding's "absent means nothing" stance, made stronger: absent means don't start.
- `appsettings.Development.json` sets `Mode: Off`. Local dev, compose, the LAN phone setup, e2e and the default integration tests keep working unchanged.
- `Off` outside Development stops the host. The check is against `IHostEnvironment.IsDevelopment()`, not a second setting, so no single variable can open a deployed host.
- Validation runs at startup, like `ReadAllowedOrigins`. An entry without exactly one `@` and a non-empty local part and domain is refused, and the error names it.
- On Railway the client ID and email are service variables (`Authentication__Google__ClientId`, `Authentication__AllowedEmails__0`). The email is personal and is not committed to `appsettings.Railway.json`.

**Alternative rejected:** "no client ID configured" meaning "auth off". A forgotten variable would silently reopen the ledger.

### D4 — Tests sign their own Google-shaped tokens

The harness gains an option that generates an RSA key per test run and post-configures the JWT bearer options:
- the key becomes the signing key
- discovery is switched off, with a static `OpenIdConnectConfiguration` and no metadata fetch

A token factory issues tokens with chosen `iss`, `aud`, `exp`, `email` and `email_verified`. Every scenario in `access-control` runs against this, including "signed by another key", which uses a second generated key.

The swap happens only in the test harness via DI. It is not a configuration setting, so production configuration cannot point the API at another key or issuer.

Tests that start in `Testing` or `Railway` supply `Mode: Google`, a client ID and an allowlist through the harness's configuration pairs. Existing tests that call ledger endpoints in those environments send a token from the factory.

### D5 — The client's sign-in module wraps Google Identity Services behind a seam

A small module (`auth/`) owns:
- loading the GIS script
- `google.accounts.id.initialize({ client_id, auto_select: true, callback })`
- rendering the button
- `prompt()` for silent renewal
- decoding the token's payload, for its expiry and email only, never to trust it
- the held token in `localStorage` (`expenses.signIn`: token + expiry + email)

**As built.** The FE's layer rules put `api/` at rank 0, so it cannot import `auth/`. The dependency is inverted:
- `api/session.ts` declares the `SignInSession` the ledger calls need (`token()`, `renew()`, `askUser()`, `expired()`, `forbidden()`) and a registration point.
- `auth/` (rank 1) implements it in the `SignIn` class and registers it through `startSignIn`, called once in `App.tsx`.
- `renew()` and `askUser()` resolve to a token or `null`, meaning "needs the user" or "turned away". There is no separate sentinel value.
- Google's library loads asynchronously. `deferredGoogleIdentity` queues calls until it arrives, so a held token is usable at once. If the library never arrives, a prompt counts as skipped.
- Tests use `FakeGoogle` from `src/test/signInFakes.ts` in place of the library, not a fake of the module.

**Why `localStorage`:** the spec requires a reload or new tab to stay signed in. The token lasts an hour, the page loads no third-party scripts except Google's, and nothing else on the origin can read it. `sessionStorage` would not carry across tabs, or across the iOS home-screen web app being reopened.

**Renewal:** GIS cannot refresh an ID token in the background on a timer. `prompt()` with `auto_select` usually returns a new token silently in Chrome. On iOS Safari it may show One Tap or be suppressed, which is reported as `needs-user`.

### D6 — One place attaches the token and handles 401

`client.ts` gains a single request function that `read`, `send` and the calls in `writes.ts` all go through. It:
1. attaches `Authorization` when a token is held
2. on a 401, calls `renew()`
3. with a new token, repeats the request once, keeping the same body (the Blob or FormData already in memory)
4. if `needs-user`, raises the in-place sign-in prompt and waits for it to resolve before repeating once
5. if the repeat is refused again, treats it as signed out

The in-place prompt is an overlay rendered at the root, above the router. Routes are not unmounted, so React state, such as the review form's edits, survives without being saved anywhere. Cancelling the prompt fails the original request with the 401 `LedgerError`, and the screen reports it as it reports any refusal today.

`403` is not retried. It clears the held token and shows the sign-in screen's "this account may not use the ledger" state.

### D7 — The sign-in gate sits above the routes

With a client ID configured and no unexpired token, the root renders the sign-in screen instead of the router, so the requested URL is kept and rendered after sign-in. Without a client ID the gate passes through (spec: "No client ID means no sign-in"). A 401 in that state is reported as "sign-in is not configured for this client", which is a distinct `LedgerError` message, not a new error code.

Capture calls `renew()` on mount when fewer than 10 minutes remain, without awaiting it before the viewfinder starts. A `needs-user` result there is ignored. "Capture opens the device camera" forbids anything between the capture action and the camera, so the in-place prompt waits for the first 401, which D6 already handles without losing the capture.

### D8 — The receipt image is fetched as a Blob

`PurchaseScreen` fetches `/purchases/{id}/receipt/content` through the request function from D6, shows it through `URL.createObjectURL`, and revokes the URL on unmount. A failure renders a short "the receipt image could not be loaded" in the image's place.

### D9 — `/config.js` serves `googleClientId`

`vite.config.ts` writes `GOOGLE_CLIENT_ID` from its environment into `window.__EXPENSES_CONFIG__.googleClientId` when set. It is optional: unlike `API_URL`, its absence does not stop the server, because the API decides whether sign-in is required.

### D10 — Railway healthcheck is `/health/ready`

`/units` will answer 401. `/health/ready` checks the database and is open.

**As built:** the Railway service was already configured with `/health/ready` before this change, as BE/README.md's Railway table records. No change to the dashboard is needed. The probes opt out of the fallback policy with `AllowAnonymous`.

## Risks / Trade-offs

- **[The MCP host remains open]** → `expenses-production-cdf99c9c.up.railway.app` reads and writes the same ledger without authentication, so "the ledger is protected" is not yet true. Mitigation: stated in the proposal and both READMEs. A follow-up change should cover MCP authorization (a static bearer token, or an OAuth authorization server delegating to Google).
- **[Hourly renewal prompts on iOS]** → Safari may suppress or show One Tap rather than renewing silently, so the user may tap "continue" about once an hour of active use. Mitigation: renew at capture start (D7), keep state on 401 (D6). If this proves annoying, an app-token exchange can be added later without changing the API's other requirements.
- **[Token readable by script on the page]** → `localStorage` is readable by any script on the origin. Mitigation: no third-party scripts besides GIS, React's escaping, a one-hour lifetime and an allowlist of one.
- **[Google key fetch fails at startup or rotation]** → The handler fetches keys lazily and caches them. A Google outage means sign-in fails with 401s rather than opening anything.
- **[Consent screen in Testing mode]** → Fine for `openid email profile`. Only listed test users can sign in, which matches the allowlist anyway.
- **[Existing tests in `Testing`/`Railway` environments break]** → Expected: D4 adds the harness support, and the tasks update those tests first.

## Migration Plan

1. In Google Cloud Console, create an OAuth client of type Web application. Add the authorised JavaScript origins `https://expenses-frontend-production-2e52.up.railway.app`, `http://localhost:5173` and `http://localhost:4173`. Put the consent screen in Testing with your account as the test user.
2. Deploy the API with `Authentication__Google__ClientId` and `Authentication__AllowedEmails__0` set, and the healthcheck path changed to `/health/ready`. Without those variables the deploy fails its start, which is the intended fail-closed outcome, and Railway keeps the previous deployment running.
3. Deploy the client with `GOOGLE_CLIENT_ID`. Between steps 2 and 3 the deployed client gets 401s and says sign-in is not configured.
4. Rollback: redeploy the previous Railway deployments of both services. No data or schema changes.
