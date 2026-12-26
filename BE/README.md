# Expenses backend

A personal expense ledger with two front doors — HTTP for the browser client, MCP for an assistant —
over one Application layer. See
[`openspec/changes/add-personal-expense-ledger/design.md`](../openspec/changes/add-personal-expense-ledger/design.md)
for the decisions this README refers to as `D1`–`D23`, [ARCHITECTURE.md](ARCHITECTURE.md) for the
shape of the rings and the extraction flow, and [CLAUDE.md](CLAUDE.md) for the ring rules.

## Running locally

The whole stack — database, HTTP host, MCP host over HTTP. Compose lives at the repository root,
because `FE/` will be a service in it too; run these from there:

```bash
docker compose up -d --build
```

| | | |
| --- | --- | --- |
| API | <http://localhost:5082> | Swagger UI at `/swagger`, OpenAPI at `/openapi/v1.json`, probes at `/health` and `/health/ready` |
| MCP | <http://localhost:5083> | HTTP transport; stdio is a `dotnet run` on the host machine |
| PostgreSQL | `localhost:5432` | user, password and database all `expenses` |

Only the API container applies migrations, because only it runs as Development (D15); the MCP
container waits on the API's healthcheck rather than merely on the database, so it never starts
against a database whose schema is not there yet.

Just the database — which is all the test suite and a locally-run host need:

```bash
docker compose up -d postgres   # provisioned by db/init
dotnet build BE/Expenses.sln
dotnet test  BE/Expenses.sln     # integration tests need Docker
```

Both hosts read their connection string from `ConnectionStrings:Expenses`; nothing in
`appsettings.json` supplies it, so a locally-run host needs `ConnectionStrings__Expenses` in its
environment or in user secrets. Compose sets it for the containers.

### Browser origins and HTTPS

The browser client is served from an origin of its own and calls the API directly, so the API
decides which origins may call it:

| Key | Default | Effect |
| --- | --- | --- |
| `Cors:AllowedOrigins` | *(none)* | Exact origins (scheme, host, port) allowed to call from a browser. Development lists `http://localhost:5173`, `https://localhost:5173` and `http://localhost:4173`. Empty or absent allows no origin at all. An entry that is not a plain http(s) origin (a `*`, a path, a query, another scheme) stops the host at startup, naming the entry. In the environment: `Cors__AllowedOrigins__N`, with `N` past the last index `appsettings.Development.json` uses. |

Allowed origins may use `GET`, `POST`, `PUT` and `DELETE` with `accept`, `content-type` and
`authorization` headers, never credentials. The sign-in token travels in `authorization`, not in a
cookie. An error response carries the same headers as a success, so a client on another
origin can still read the error's message.

HTTPS takes no code, only Kestrel's own settings: `ASPNETCORE_HTTPS_PORTS` plus
`Kestrel:Certificates:Default:Path` and `KeyPath` (PEM). HTTP keeps answering on its own port and
is never redirected, because e2e and the healthcheck both use it.
[`docker-compose.lan.yml`](../docker-compose.lan.yml) does exactly this for `FE_HOST=1 ./up.sh`,
serving `https://<LAN_HOST>:5443` so a phone on the LAN can use the browser client (`HttpsTests`
pins both halves).

### Sign-in

Every request needs a Google ID token for the address of a user, sent as `Authorization: Bearer`,
except the two health probes and CORS preflights (add-google-sign-in, add-users). The API checks the
token against Google's published keys, its issuer (`accounts.google.com`, with or without
`https://`), its audience, its expiry (five minutes' clock skew) and `email_verified`, then looks the
address up in the `users` table, ignoring case. Nothing is cached between requests: a user an
administrator adds or deletes is admitted or refused from the next request.

| Key | Default | Effect |
| --- | --- | --- |
| `Authentication:Mode` | `Google` (Development: `Off`) | `Off` accepts every request without a token. Honoured only in Development: any other environment refuses to start with it. Absent means `Google`. |
| `Authentication:Google:ClientId` | *(none)* | The OAuth client ID a token's audience must name. Required unless `Off`. In the environment: `Authentication__Google__ClientId`. |
| `Authentication:BootstrapAdmin` | *(none)* (Development: `developer@example.com`) | The address that claims the first administrator of a ledger that has none yet. Required until then; ignored afterwards. A value that is not an email address stops the host, naming it. In the environment: `Authentication__BootstrapAdmin`. |
| `Authentication:AllowedEmails` | — | **Retired** by add-users. Ignored, with a startup warning naming it, so a stale deployment variable is noticed. |

A host that requires sign-in and has no client ID refuses to start rather than answering anyone,
and so does any host whose ledger has no administrator yet and no `BootstrapAdmin`. Refusals use
the usual error shape:

| Status | Code | Meaning |
| --- | --- | --- |
| 401 | `auth.unauthenticated` | No token, or one this API does not accept. The client renews it and retries once. Why it was rejected goes to the log, not to the caller. |
| 403 | `auth.forbidden` | A valid token for an address that is no user. The log records the address and Google subject, so an administrator can add it if it belongs. |
| 403 | `auth.not_administrator` | A user asking for something only an administrator may do. |

Local `dotnet run`, `docker compose`, the LAN phone setup and e2e all run as Development, so
`Off` applies, and every request acts as the first administrator (`developer@example.com` on a fresh
database). To sign in with your own Google account locally, set `Authentication__BootstrapAdmin` to
your address **before the first run against a fresh database**; a database already claimed by the
stand-in can be fixed with `UPDATE users SET email = '<you>' WHERE email = 'developer@example.com'`. The integration tests sign their own Google-shaped
tokens with a key generated per run (`Harness/GoogleTokens.cs`), so they never reach Google.

### Users and ownership

Every purchase belongs to one user, and every purchase read, write, search, count, export and clear
sees only the caller's own (add-users), except for what a [family](#families) shares. The purchase of
a user outside it answers exactly as a missing one: 404, never 403. Categories, units, unit aliases and merchants are shared by everyone. The migration
that introduced users gave every existing purchase to the first administrator.

| Endpoint | Who | Effect |
| --- | --- | --- |
| `GET /me` | any user | Own address, whether an administrator, whether an MCP key is held, and own family. Never the key. |
| `POST /me/mcp-key` | any user | A new MCP key, replacing the old one at once. Answered with `Cache-Control: no-store`: the only time the key is ever shown. |
| `GET /users` | administrator | Every user. |
| `POST /users` `{ email }` | administrator | Admits an address. `409 user.exists`, `400 user.email_invalid`. |
| `PUT /users/{id}/admin` `{ isAdmin }` | administrator | Grants or revokes administrator. `409 user.last_administrator` for the last one. |
| `DELETE /users/{id}` | administrator | `409 user.owns_purchases` (with `purchaseCount`) while they own purchases; `409 user.last_administrator`. |
| `GET /families` | administrator | Every family, with its number of members. |
| `POST /families` `{ name }` | administrator | Creates one with no members. `409 family.exists`, ignoring letter case. |
| `PUT /families/{id}` `{ name }` | administrator | Renames it. `409 family.exists`. |
| `DELETE /families/{id}` | administrator | `409 family.has_members` until it is empty. |
| `PUT /users/{id}/family` `{ familyId }` | administrator | Puts a user in a family, or in none with `null`. |

**MCP keys** are `exk_` followed by 43 URL-safe characters (256 random bits). Only their SHA-256 is
stored, in `users.mcp_key_hash`. Every MCP call looks the key up again, so a regenerated key stops
working on the next call.

### Families

A user is in one family or none (add-families). Members see each other's purchases, those recorded
before joining included, and leaving takes one's own along: nothing is copied, membership is read on
every request.

- **Reading.** One purchase, and its receipt image, can be read by anyone in the family. Lists, search
  and export answer for the caller alone unless asked with `?scope=family` (`scope` on the MCP tools).
  Every purchase says who recorded it (`recordedBy`, `isMine`).
- **Changing.** Only the user who recorded a purchase may edit, accept, delete or re-extract it. A
  member who tries is refused with `403 purchase.not_owner`. Counting and clearing the ledger only
  ever concern one's own.
- **One receipt is recorded once per family.** Where the exact fiscal invoice code (IKOF) of a new
  purchase is already on one of the family's, it is refused with `409 purchase.invoice_already_recorded`,
  whatever the date and amount say, and nothing overrides that. A code is exact when the fiscal QR or
  the fiscal service gave it; one read from print may be misread, and only raises the question below.
  To record the receipt anyway, the earlier purchase has to be deleted.
- **What only looks the same is asked about.** A family member's purchase with the same time and amount
  is refused with `409 purchase.possible_duplicate`. Both refusals name the purchase (`purchaseId`,
  `occurredAt`, `amount`, `recordedBy`, `isMine`). Repeating the request with that id in
  `notDuplicateOf` records it.
- **Receipts two users both had before joining** are kept, and each names the other in
  `alsoRecordedBy`.

A user in no family is held to the same rules within their own purchases.

## Database provisioning

**Encoding, locale provider and collation are decided when the database is created and cannot be
changed afterwards** — not by EF, not by `ALTER DATABASE`. Changing them means creating a new
database and restoring into it. They are therefore *not* managed by EF Migrations (D13):

```sql
CREATE DATABASE expenses
  ENCODING 'UTF8' LOCALE_PROVIDER icu ICU_LOCALE 'und' TEMPLATE template0;
```

That statement lives in [db/init/01-create-database.sql](db/init/01-create-database.sql), which is
mounted into `docker-entrypoint-initdb.d` locally and must be part of whatever provisions any other
environment. The integration suite runs the same file against its throwaway container, so tests meet
the database production does.

Getting this wrong breaks nothing visibly — sorting is simply quietly incorrect — so
`DatabaseProvisioning.Verify` runs at startup in **every** environment and fails loudly, naming both
the fault and the fact that the fix is to recreate the database.

Init scripts run only on an empty data directory. After changing provisioning locally:
`docker compose down -v && docker compose up -d`.

## The receipt store

Receipt bytes are **files**, not rows: `Purchases` holds the hash, type, size and
`ReceiptStorageKey` of each image, and the bytes live under a configured root (D11). The root
comes from `Receipts:RootPath` — `Receipts__RootPath` in the environment — and defaults to
`receipts/` beside the host binary. Compose points both hosts at one `expenses-receipts` volume.

Files are content-addressed: `<root>/<aa>/<bb>/<sha256><ext>`, so identical bytes are one file that
two purchases may share, and the extension comes from sniffing the content rather than from the
uploaded name. The file is written before the reference is recorded and deleted after it is cleared,
so an interruption can leave an unreferenced file but never a purchase pointing at a missing one.
`ReceiptFileStore.Verify` runs at startup beside the provisioning check: a missing or unwritable
store stops the host rather than surfacing at the first upload.

**A database dump is no longer a complete backup.** Back the receipt root up beside it, from the
same point in time; neither is reproducible from the other.

## Clearing the ledger

`GET /purchases/count` returns `{ "count": N }` across every date. `DELETE /purchases?expectedCount=N`
deletes every purchase, with its expense lines, fiscal identity and receipt reference, and returns
`{ "deleted": N }`. Categories, units, unit aliases (learned ones included), merchants and temporary
captures are left alone. The deletion cannot be undone.

The expected count is the guard. If it is missing or negative, the request is refused with 400
(`purchase.clear.expected_count_required` / `purchase.clear.expected_count_invalid`). If the ledger
no longer holds exactly that many, it is refused with 409 (`purchase.clear.count_mismatch`), and
the message names the current count. A refused clear deletes nothing. The count and the delete run
in one transaction holding `SHARE ROW EXCLUSIVE` on `purchases`, so a purchase recorded at the same
moment is either counted or lands after the clear. It is never deleted unseen.

Receipt files are removed after the commit, under the same sharing rule as a single receipt
deletion. A file that cannot be deleted is logged at warning level by the API host and left behind;
it is unreferenced and safe to remove by hand. Clearing is HTTP-only, and no MCP tool offers it (see
[Expenses.Mcp/README.md](Expenses.Mcp/README.md)).

## Exporting the ledger

`GET /purchases/export` returns every purchase as CSV. `?from=YYYY-MM-DD&to=YYYY-MM-DD` limits it to
an inclusive occurrence range, and either bound may be given alone. A month is its first to its
last day. The response is `text/csv; charset=utf-8`, offered as an attachment named
`expenses-all.csv`, `expenses-{from}-to-{to}.csv`, or with `earliest`/`latest` standing in for a
missing bound. Nothing in the ledger changes.

There is one row per **expense line**, in this column order:
`purchase_id, occurred_at, merchant, description, quantity, unit, unit_price, list_unit_price,
discount_amount, category, amount`. The purchase total is not repeated on each line, so summing
`amount` gives the right total for any range. Merchant, category and unit are names (the unit's
symbol), with deactivated ones still named. Where nothing was matched, the verbatim receipt text
is used. Purchases come oldest first, with lines in the order they were recorded.

`?scope=family` exports the whole [family](#families)'s, with a last column `recorded_by` holding the
address of whoever recorded the purchase, and a name beginning with `family-`.

The dialect is fixed:
- UTF-8 with a byte-order mark, which Excel needs to read `č`, `ć` and Cyrillic.
- Commas, CRLF row endings and RFC 4180 quoting.
- Invariant `.` decimals. Money carries two places, and quantities carry no trailing zeros.
- `occurred_at` as `yyyy-MM-dd HH:mm:ss`, with no timezone conversion.

An inverted range is refused with 400 `listing.range_invalid`, the listing's own error. A date that
is not a date is refused with 400 `request_invalid`. Both come back as JSON, not CSV.

Text is exported as it was recorded. A description beginning with `=`, `+`, `-` or `@` is not
escaped, so Excel may treat it as a formula (design Risks of `add-csv-export`). Export is HTTP-only
(see [Expenses.Mcp/README.md](Expenses.Mcp/README.md)).

## Migrations

Migrations live in `Expenses.Infrastructure/Persistence/Migrations`. An
`IDesignTimeDbContextFactory` means `dotnet ef` needs no `--startup-project` and neither host is
privileged over the other (D15). Point it at a database with `EXPENSES_CONNECTION` if the default
local one is not what you want.

```bash
cd BE/Expenses.Infrastructure
dotnet ef migrations add <Name> --output-dir Persistence/Migrations
dotnet ef migrations bundle  --output ../artifacts/migrate     # deployment step elsewhere
```

Development applies migrations on startup for convenience. Anywhere else runs the bundle as a
deployment step unless it opts in with `Database:ApplyMigrationsOnStartup: true`: two hosts
migrating on startup would race, and neither should hold DDL rights at runtime. The one opt-in is
the `Railway` environment below, which runs exactly one API replica and no MCP host. The provisioning
check runs whether or not the host migrated.

## Railway

The API and the browser client each run as a Railway service from this repository. The API runs as
`ASPNETCORE_ENVIRONMENT=Railway`, so it reads
[appsettings.Railway.json](Expenses.Api/appsettings.Railway.json): the only allowed browser origin is
`https://expenses-frontend-production-2e52.up.railway.app`, and it migrates on startup. Everything
secret or specific to the instance is a service variable, not in that file.

**The client calls the API at its public domain,
`https://expenses-api-production-4d79.up.railway.app`.** Only other Railway services can resolve
`expenses-api.railway.internal`. The client runs in the user's browser and has no proxy, so an
internal address in `API_URL` would fail every request. Keep the internal name for traffic between
services, such as a future MCP host.

There is no `railway.json` in this repository: both services are configured in the Railway
dashboard.

| Service | Root directory | Dockerfile | Healthcheck |
| --- | --- | --- | --- |
| `expenses-api` | `/BE` | `RAILWAY_DOCKERFILE_PATH=/BE/Expenses.Api/Dockerfile` | `/health/ready` |
| `expenses-frontend` | `/FE` | auto-detected at `/FE/Dockerfile` | `/config.js` |

The API's Dockerfile is not at its root directory, because the build context has to be `/BE` — the
image restores from the same project references the solution does. Railway only auto-detects a
`Dockerfile` sitting at the root directory, so the API needs `RAILWAY_DOCKERFILE_PATH` as a service
variable to find it. That path is absolute from the repository root, not relative to the root
directory. Without it the build silently falls back to Railpack and guesses at `/BE`.

Set each healthcheck in the service's deploy settings. The API publishes two probes: `/health`
answers for the process alone and consults nothing, and `/health/ready` also asks whether the ledger
database answers. Railway gets the readiness one — Kestrel listens only after the database is
migrated and verified, so a passing healthcheck means migrations applied, and a host that later
loses its database stops claiming to be ready. Use `/health` wherever a failing probe would restart
the container, so a database blink does not take the host with it.

`expenses-api` variables:

| Variable | Value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Railway` |
| `ASPNETCORE_HTTP_PORTS` | `8080` |
| `PORT` | `8080` — so Railway routes to the port Kestrel listens on |
| `ConnectionStrings__Expenses` | `Host=${{Postgres.PGHOST}};Port=${{Postgres.PGPORT}};Database=expenses;Username=${{Postgres.PGUSER}};Password=${{Postgres.PGPASSWORD}}` |
| `Receipts__RootPath` | `/var/lib/expenses/receipts` |
| `TemporaryReceipts__RootPath` | `/var/lib/expenses/receipts-temp` |
| `Extraction__Vision__ApiKey` | the Anthropic key (sealed variable) |
| `RAILWAY_RUN_UID` | `0` |
| `RAILWAY_DOCKERFILE_PATH` | `/BE/Expenses.Api/Dockerfile` — the Dockerfile is below the root directory, so it is not auto-detected |
| `Authentication__Google__ClientId` | the OAuth client ID (see "Google sign-in" below) |
| `Authentication__BootstrapAdmin` | the Google address that becomes the first administrator — a variable, never committed. Ignored once the ledger is claimed |

- **The connection string is in Npgsql's key/value form, not `DATABASE_URL`.** Railway's
  `DATABASE_URL` is a `postgres://` URI, which Npgsql does not accept. It also names the `railway`
  database, not `expenses`.
- **Attach a volume at `/var/lib/expenses/receipts`.** The ledger refers to those files and cannot
  reproduce them (see "The receipt store"). Railway mounts volumes owned by root, and the image
  runs as a non-root user, so `RAILWAY_RUN_UID=0` is what makes the store writable. Without it the
  host refuses to start.
- **If Railway changes the client's domain,** set `Cors__AllowedOrigins__0` to the new origin on
  the API until `appsettings.Railway.json` is updated. Index 0 replaces the file's entry.

`expenses-frontend` variables (see [FE/README.md](../FE/README.md)):

| Variable | Value |
| --- | --- |
| `API_URL` | `https://expenses-api-production-4d79.up.railway.app` |
| `GOOGLE_CLIENT_ID` | the same OAuth client ID as the API's |
| `PREVIEW_ALLOWED_HOSTS` | `${{RAILWAY_PUBLIC_DOMAIN}},healthcheck.railway.app` — Railway's healthcheck is sent with `Host: healthcheck.railway.app` |

**Google sign-in.** In Google Cloud Console, create an OAuth client of type *Web application*. Add
`https://expenses-frontend-production-2e52.up.railway.app`, `http://localhost:5173` and
`http://localhost:4173` as authorised JavaScript origins; no redirect URI is needed, because the
client receives the token in the page. Put the client ID in both services' variables above. Deploy
the API first: until the client has `GOOGLE_CLIENT_ID`, it tells the user that sign-in is not
configured.

Set up the consent screen in the same project:

| Setting | Value |
|---|---|
| User type | External |
| App name, support email | your choice, and an address you read |
| Logo | none |
| Scopes | `openid`, `email` and `profile` only, which need no verification by Google |
| Publishing status | *In production* |

- **Who may sign in is decided by the `users` table, not by Google.** Add people on the client's users
  screen (Settings → Users). By [Google's documentation](https://support.google.com/cloud/answer/15549945),
  nobody has to be listed in the Google project for these scopes, whatever the publishing status.
- **Google may show the site's address instead of the app name.** Showing a name and logo needs
  Google's brand verification, which needs a domain you own. The invitation text says to expect this.
- **The scopes cannot be cut down to the email address.** The "Sign in with Google" button always asks
  for the name and picture as well. The API reads only the email address from the token and stores
  nothing else about a person.

**Create the database once, before the first API deploy.** Railway's Postgres service creates a
database named `railway` with the image defaults, and the provisioning check refuses it. Run
[db/init/01-create-database.sql](db/init/01-create-database.sql) against the maintenance database,
either with `railway connect Postgres` and pasting the statement, or with `psql` over the service's
public TCP proxy URL. It runs once for the life of the service. A migration cannot do this, and
the runtime host is not given `CREATEDB` rights.

**The API requires sign-in on Railway** (see "Sign-in"). Without `Authentication__Google__ClientId`,
or without `Authentication__BootstrapAdmin` while the ledger is unclaimed, a deploy fails to start,
and Railway keeps the previous deployment running. A deployment that still carries
`Authentication__AllowedEmails__0` logs a warning: remove it. CORS still decides only which web pages can read responses in a browser.

Seeding is split by mutability (D15): `Units` are `HasData` rows because nobody edits them,
categories are upserted by `Code` so a user's rename and a user's own categories survive a re-run.

## Extraction: the cascade

Extraction is not one engine but an ordered sequence of stages, cheapest first (D20):

```
  stage 0  fiscal QR decode (client, at capture)   free      out of scope here — belongs in FE/
  stage 1  fiscal QR decode (server, on the file)  free      real — zxing-cpp
  stage 2  fiscal invoice retrieval                free      real — the national verification portal
  stage 3  arithmetic validation                   free      real; runs after every producing stage
  stage 4  vision extraction                       paid      real — the Claude API's vision capability
```

Stage 2 is the deterministic extractor: where the QR decodes, the whole invoice is retrieved from
the service that issued it and used verbatim. A result that reconciles ends the cascade, so stage 4
runs only for a receipt the deterministic path could not serve, or one whose numbers did not add up.

Two of the three sample receipts do not decode at all, so the deterministic path is a partial
solution by measurement rather than by hope, and a miss is reported no differently from a receipt
carrying no code. The numbers, the QR's parameters and the portal's contract are recorded in
[Expenses.Infrastructure/Extraction/FISCAL-QR.md](Expenses.Infrastructure/Extraction/FISCAL-QR.md).

**Confidence is computed, not reported.** A fiscalised receipt is redundantly encoded — lines sum to
the total, list price less discount equals the paid amount, the total implies the printed VAT — so
whether the numbers were read correctly is decidable rather than estimated. That arithmetic, not a
score a model reports about its own work, is what moves an image between `Extracted` and
`NeedsReview`. A reported confidence survives only for values arithmetic cannot check: descriptions,
merchant names, category and unit guesses. `Extraction:ConfidenceThreshold` (default `0.70`) gates
those and nothing else.

Configuration:

| Key | Default | Effect |
| --- | --- | --- |
| `Extraction:ConfidenceThreshold` | `0.70` | Below this, an unverifiable value marks the image for review. |
| `Extraction:Placeholder:Outcome` | `Reconciling` | `Reconciling`, `NonReconciling`, `LowConfidence` or `Failure` — see below. |
| `Extraction:Portal:BaseAddress` | `https://mapr.tax.gov.me` | The fiscal verification service stage 2 asks. |
| `Extraction:Portal:TimeoutMilliseconds` | `20000` | Past this, retrieval produced nothing and the cascade goes on. The portal answers in about 10 s (measured 2026-11-14), so keep this well above that. |
| `Extraction:Vision:ModelId` | `claude-sonnet-5` | The Claude model asked to read the receipt image. |
| `Extraction:Vision:ApiKey` | *(none)* | Never committed — supplied via environment or user-secrets. Empty means the stage produces nothing, not a startup failure. |
| `Extraction:Vision:BaseAddress` | `https://api.anthropic.com` | Where the Messages API request (`/v1/messages`) is sent. |
| `Extraction:Vision:TimeoutMilliseconds` | `30000` | Past this, extraction produced nothing and the cascade goes on. |
| `TemporaryReceipts:RootPath` | `<app dir>/receipts-temp` | Where captures wait to be confirmed, distinct from the permanent receipt store. |
| `TemporaryReceipts:Sweep:Interval` | `1.00:00:00` | How often the orphan-capture sweep runs. |
| `TemporaryReceipts:Sweep:MaxAge` | `1.00:00:00` | How old an unconfirmed capture must be before the sweep removes it. |
| `Embedding:ModelPath` | *(none; the images set `/opt/expenses/embedding`)* | Directory holding the files in `Expenses.Infrastructure/Embedding/MODEL.md`. Missing files mean search matches by spelling only — not a startup failure. |
| `Embedding:Sweep:Enabled` | `false` (`true` in the API's `appsettings.json`) | Whether this host runs the embedding sweep. Only the API does, so one process writes vectors. |
| `Embedding:Sweep:Interval` | `00:01:00` | How long after one embedding pass the next starts; the first runs at startup. |

Extraction is synchronous now: a capture or a re-run runs the cascade directly in the request, so
there is no queue and nothing to configure about draining one.

### The vision engine

`ClaudeVisionReceiptExtractor` sends the receipt image to a Claude model over the Messages API
(`/v1/messages`) as inline base64 content, with a prompt asking for one JSON object shaped like the
cascade's own candidates — line items, quantities, units, tax rate, total, merchant name, plus a
per-field confidence for the values arithmetic cannot check. A missing `Extraction:Vision:ApiKey` is
not a startup failure: the stage simply produces nothing, exactly like every other optional stage
(`Extraction:Portal:BaseAddress` being unreachable, say). Every result records the engine name and
version (the configured model id), so results from different engines, or from a fixture used in
tests, stay identifiable from one another.

`PlaceholderReceiptExtractor` performs **no image analysis** and is kept for tests that need a free,
deterministic engine: its output is derived from the content hash, so the same image always produces
the same lines and a different image produces different ones. Production wiring never selects it;
tests opt into it with the `Extraction:Vision:Engine` switch (`"placeholder"` — anything else, or
leaving it unset, resolves the real adapter).

Simulate each terminal state with `Extraction:Placeholder:Outcome` (only meaningful alongside
`Extraction:Vision:Engine: placeholder`):

- `Reconciling` — numbers that add up; the image ends `Extracted`.
- `NonReconciling` — numbers that do not add up. The failure is **real arithmetic**, not a simulated
  score, so it is reported for the reason a real engine's bad answer would be.
- `LowConfidence` — sound numbers with a description the engine is unsure of; the image ends
  `NeedsReview` with the value marked.
- `Failure` — no result at all; the image ends `Failed` with a reason, and the purchase and its
  image remain so lines can be entered by hand.

### Fiscal QR decoding: what was measured

Server-side decoding was **measured before it was specified**. A .NET spike ran ZXing over a real
photographed thermal receipt across roughly three hundred preprocessing combinations:

```
  full res                        1652 ms   miss
  downscale 0.50 / 0.35 / 0.25   150-294    miss
  bottom crop                      664 ms   miss
  tight crop, five scales           4-165   miss
  + Otsu, adaptive Otsu, dilation radius 1-3   miss
  ------------------------------------------------
  ~300 combinations                          0 hits
```

The code is not at fault and the crop is not at fault: all three finder patterns are intact. The
symbol is simply dense — roughly 69–73 modules, version 13 or 14 — printed on thermal paper where
black modules bleed together, photographed at about nine pixels per module. **This is a
signal-quality wall, not a tuning problem: do not re-derive it by adding more preprocessing.**

Stage 1 is therefore opportunistic by construction. It costs little, and when it hits — typically on
a flat, well-lit scan rather than a photograph — it yields an exactly-correct fiscal identity that
cross-checks the vision stage. Nothing depends on it hitting, and a decoder that throws is treated
as a decoder that missed.

**The stage that actually wants the QR is stage 0, in the browser, and it is the intended primary
path once `FE/` exists.** A live camera stream can autofocus, retry, and tell the user to hold
steady, which a single uploaded still cannot. The backend contract is already shaped for it: fiscal
identifiers are accepted alongside an upload, not only discovered from it.

## Connecting an MCP client

The MCP host is a second process; it never talks to the HTTP host. stdio is the default and is the
natural local-assistant experience. What the assistant can then *do* — every tool, its arguments and
what it returns — is [Expenses.Mcp/README.md](Expenses.Mcp/README.md).

```jsonc
// claude_desktop_config.json, or any MCP client's server list
{
  "mcpServers": {
    "expenses": {
      "command": "dotnet",
      "args": ["run", "--project", "C:/Projects/expenses/BE/Expenses.Mcp"],
      "env": {
        "ConnectionStrings__Expenses": "Host=localhost;Port=5432;Database=expenses;Username=expenses;Password=expenses",
        "EXPENSES_MCP_KEY": "exk_…"
      }
    }
  }
}
```

**The host acts as the user whose key it is given (add-users).** Generate the key in the browser
client: Settings → MCP key. Over stdio, `EXPENSES_MCP_KEY` is required: without it, or with a key
that belongs to nobody, the host refuses to start, and the message names the setting, never the
key. A key regenerated while the host runs is refused from its next tool call.

Publish it (`dotnet publish -c Release`) and point `command` at the executable to avoid paying for a
build on every start. Nothing but protocol traffic may go to stdout, so the host logs to stderr.

For a hosted deployment, set `EXPENSES_MCP_TRANSPORT=http` and the same host serves the MCP endpoint
over HTTP instead. That is what the `mcp` compose service does — a container cannot hand its stdin
to an MCP client — so a client that speaks HTTP can point at <http://localhost:5083> with no local
build at all. Over HTTP every request must carry the key as `Authorization: Bearer exk_…`; a
missing or unknown key is answered `401 auth.unauthenticated` before any tool runs.

Receipt images are **not** uploadable over MCP — that is HTTP-only, and no tool accepts image bytes.
The extraction tools reference images that are already stored.

## Test-first

Every behaviour in this repository arrived with a test that was **seen to fail first** (D21). The
loop is red, green, refactor, one behaviour at a time — not three tests and then three
implementations, because the feedback between each pair is the point.

- **Spec scenarios are the test cases.** The WHEN/THEN scenarios in
  [`openspec/changes/add-personal-expense-ledger/specs/`](../openspec/changes/add-personal-expense-ledger/specs/)
  are already in the shape of test names and assertions; each test is named after the scenario it
  implements, and each test class documents the requirements it covers.
- **A test that has never failed has not been shown to test anything.** Several rules here would
  pass a vacuous test happily — a reconciliation check that never runs, a decoder-miss path never
  taken. Requiring the failing run is what distinguishes those from working code.
- **What is exempt, and why:** solution and project scaffolding, package references,
  `docker-compose.yml` and the provisioning script, EF-generated migration files, OpenAPI
  generation, and documentation. They produce no behaviour of their own; everything they enable is
  tested elsewhere. The provisioning script is exempt — the startup check asserting the database was
  provisioned correctly is not.
- **The slow suite is not an excuse to write its tests late.** `Expenses.Integration.Tests` needs
  Docker and stays red for longer than the domain tests. It is still written before the feature it
  covers.

| Project | Scope | Needs |
| --- | --- | --- |
| `Expenses.Domain.Tests` | Entities, invariants | nothing |
| `Expenses.Application.Tests` | Use cases over in-memory fakes, the arithmetic oracle, architecture rules | nothing |
| `Expenses.Integration.Tests` | EF mappings, indexes, provisioning, collation, trigram search | Docker |
