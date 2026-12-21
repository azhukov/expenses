# Proposal

## Why

The ledger has no idea who it belongs to. Sign-in checks a token's email against a configured list
and forgets it, every purchase is everyone's, and the MCP host, which reads and writes the same
ledger, asks for no identity at all. Before a second person can use the ledger, each purchase needs
an owner, an administrator needs to decide who may sign in, and an assistant needs a credential of
its own.

## What Changes

- A `users` table holds each user's email address, whether they are an administrator, and the hash
  of their MCP key. User identifiers are `int`.
- Every purchase belongs to exactly one user. Its expense lines, receipt image and fiscal invoice
  belong to that user through the purchase. Categories, units, unit aliases and merchants stay
  shared by every user.
- **BREAKING** The users table becomes the sign-in gate. `Authentication:AllowedEmails` is
  retired. A single `Authentication:BootstrapAdmin` setting names the first administrator, and is
  used only while that user has not yet been claimed.
- The migration creates that first administrator and assigns every existing purchase to them, so
  nothing is left without an owner. The address comes from the environment, never from the
  repository.
- Every purchase read, write, search, count, export and clear sees only the caller's own purchases.
  The duplicate guard and the "already recorded" invoice warning look only at the caller's own
  purchases.
- Receipt files stay content-addressed and shared on disk. A file is removed only when no purchase
  of any user refers to it.
- Each user may hold one MCP key: a long, cryptographically random secret, stored only as a hash
  and shown once. A signed-in user regenerates their own key over HTTP, from a small panel in the
  browser client.
- **BREAKING** The MCP host requires a key on both transports. stdio reads it from configuration at
  startup and refuses to start without a valid one. http requires it as a bearer credential on every
  request. Each tool call acts as the key's user.
- Administrators manage users over HTTP: list them, add one by email, delete one, and grant or
  revoke administrator. A user who owns purchases cannot be deleted. The last administrator cannot
  be removed or demoted.
- With sign-in switched off in Development, requests act as the bootstrap administrator.

Out of scope: a users screen in the browser client (a later change), per-user reference data, and
sharing purchases between users.

## Capabilities

### New Capabilities

- `user-accounts`: who the users are, how the first administrator comes to exist, how
  administrators manage users, and how a user's MCP key is issued and checked.

### Modified Capabilities

- `access-control`: the gate becomes "a registered user" instead of "an address on the allowlist".
  The fail-closed settings change from the allowlist to the bootstrap administrator. Development
  without sign-in acts as that administrator. The MCP host requires a user key.
- `purchase-recording`: a purchase has an owner, and every operation sees only the caller's
  purchases. The duplicate guard, revision collisions, count and clear are scoped to the caller.
- `receipt-ingestion`: receipt images, temporary captures and the "already recorded" warning are
  scoped to their owner. The file-sharing rule counts references across all users.
- `ledger-search`: searches return only the caller's expense lines.
- `ledger-export`: an export contains only the caller's purchases.
- `api-surface`: HTTP endpoints for user management and for regenerating one's own MCP key.
- `browser-client`: the settings screen offers an "MCP key" panel that generates a key and shows it
  once.

## Impact

- **Database**: a new `users` table and a `purchases.user_id int NOT NULL` column (foreign key,
  restrict). The duplicate index becomes `(user_id, occurred_at, amount)`. A migration backfills
  existing purchases.
- **BE**: `Expenses.Domain` gets a `User` entity and `Purchase.UserId`. `Expenses.Application`
  gets an `ICurrentUser` port, a `UserService`, and repositories filtered by owner.
  `Expenses.Api` changes `SignIn.cs` (the users-table gate, the admin policy) and adds a users
  controller and a key endpoint. `Expenses.Mcp` adds key resolution for stdio and http.
  `Expenses.Infrastructure` changes the configurations and the startup that claims the bootstrap
  administrator. The temporary capture store gets per-user keys.
- **FE**: an MCP key panel on the settings screen and an API client for the key endpoint.
- **Deployment**: Railway replaces `Authentication__AllowedEmails__0` with
  `Authentication__BootstrapAdmin`. Every MCP client config needs `EXPENSES_MCP_KEY`. After the
  deploy, MCP stops working until the owner signs in and generates a key.
- **Tests**: the integration harness signs in as a registered user. New tests cover isolation
  between two users across every endpoint and tool.
