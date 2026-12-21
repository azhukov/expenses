# Tasks

## 1. Schema and domain scaffolding (no behaviour; exempt from test-first)

- [x] 1.1 Add the `User` entity to `Expenses.Domain` (design D3: lower-cased email, `IsAdmin`, `McpKeyHash`, private setters) and `int UserId` on `Purchase`, set only through `Purchase.Record`. Add `UserConfiguration` and change `PurchaseConfiguration` per design D1 (FK restrict, unique `(user_id, occurred_at, amount)`, lower-case check, partial unique on `mcp_key_hash`). Verify `dotnet build BE/Expenses.sln` succeeds.
- [x] 1.2 Generate the `AddUsers` migration, then hand-edit it per design D2: create `users`, insert the `bootstrap@unclaimed.invalid` placeholder as id 1 and an administrator, add `purchases.user_id` nullable, backfill to 1, set NOT NULL, swap the duplicate index. Write a down migration that reverses it. Verify by applying it to a copy of a populated dev database: every purchase has `user_id = 1` and the counts are unchanged.
- [x] 1.3 Add `ICurrentUser`, `IUserRepository` and `UserRepository` (design D4), with no behaviour wired yet. Verify the build and that the existing suites still pass.

## 2. Bootstrap administrator (BE)

- [x] 2.0 Write failing integration tests for the `user-accounts` scenarios "A fresh ledger gets its administrator", "The setting is ignored once claimed" and "An existing ledger is handed to its owner", and the `access-control` scenarios "An unclaimed ledger without a bootstrap administrator stops the host", "A claimed ledger needs no bootstrap administrator" and "A malformed bootstrap administrator stops the host". Run them and see each fail for the expected reason.
- [x] 2.1 Add `Authentication:BootstrapAdmin` to `SignIn.Read` (format check only), and implement the claim in `DatabaseStartup` after `Migrate()` (design D2, D13). Point the integration harness at `BootstrapAdmin = GoogleTokens.Owner`. (Retiring `AllowedEmails` moved to 3.1: until the users-table gate exists it is the only thing guarding the host.) Verify the 2.0 tests pass, then the full BE suite.
- [x] 2.2 Set `developer@example.com` as the bootstrap administrator in `appsettings.Development.json`, which every compose stack reads since they all run the API as Development (design D13). Verified by running the API in Development against a freshly provisioned scratch database (not `./up.sh`, to leave the dev volumes alone): `select email from users` shows that address.

## 3. The users-table gate and the current user (BE)

- [x] 3.0 Write failing integration tests for the `access-control` scenarios "An allowed address is accepted", "Letter case does not matter", "Another Google account is forbidden" (all three now against the users table), "A newly added user is admitted without a restart" (inserting the user directly for now), "Development without sign-in accepts requests" (it lists the first administrator's purchases) and "Two users in turn" (seeding two users' purchases directly). Run them and see each fail.
- [x] 3.1 Replace the allowlist assertion with `RegisteredUserHandler` and retire `AllowedEmails` from settings, with a startup warning when it is still present (and the allowlist scenarios of the removed "Sign-in settings fail closed" requirement leave `SignInSettingsTests`), and implement the API's `ICurrentUser` for sign-in on (from the token) and off (the first administrator) (design D4). Verify the 3.0 tests other than "Two users in turn" pass.

## 4. Purchases are owned and scoped (BE)

- [x] 4.0 Write failing tests for the `purchase-recording` scenarios "Recording assigns the caller", "Retrieving another user's purchase", "Deleting another user's purchase", "Listing shows only one's own purchases", "Another user's identical purchase is not a duplicate", "Another user's purchases are not counted", "Another user's purchases survive a clear", "Another user recording does not block a clear" and "Matching another user's purchase is not a collision". Add an Application-level test that `Purchase.Record` keeps the owner through a revision. Run them and see each fail.
- [x] 4.1 Add `int ownerId` to every purchase method of `IPurchaseRepository` and pass `ICurrentUser.Id` from `PurchaseService` (design D5, D6, D7). Fix every call site the compiler reports. Verify the 4.0 tests and "Two users in turn" pass, then the full BE suite.

## 5. Receipts and captures are scoped (BE)

- [x] 5.0 Write failing tests for the `receipt-ingestion` scenarios "Another user's receipt image", "Re-running another user's extraction", "Confirming someone else's capture", "The same invoice recorded by another user", "Two users photograph the same receipt" and "Confirming a capture assigns the caller". Run them and see each fail.
- [x] 5.1 Scope receipt content, receipt removal, extraction read/re-run/confirm/discard and the IKOF lookup by owner. Leave the `StorageKey` reference count global, with a comment citing design D8. Verify the 5.0 tests "Another user's receipt image", "Re-running another user's extraction", "The same invoice recorded by another user" and "Two users photograph the same receipt" pass.
- [x] 5.2 Move `TemporaryReceiptFileStore` to `{root}/{userId}/{guid}` keys, and make the orphan sweep walk every user directory (design D10). Update `TemporaryReceiptFileStore`'s own tests first so that they fail, then pass. Verify "Confirming someone else's capture" and "Confirming a capture assigns the caller" pass, then the full BE suite.

## 6. Search and export are scoped (BE)

- [x] 6.0 Write failing integration tests for the `ledger-search` scenarios "Another user's line is not found" and "A shared description counts only the caller's lines", and the `ledger-export` scenario "Exporting everything as one of two users". Run them and see each fail.
- [x] 6.1 Add the owner predicate to the expense candidate CTEs and the lines query in `PostgresLedgerSearch`, and to the export query. Leave `text_embeddings` global (design D8). Verify the 6.0 tests pass, plus the existing search suite.

## 7. Users and keys over HTTP (BE)

- [x] 7.0 Write failing Domain/Application tests for `McpKeys`: "Keys are distinct and well formed" (prefix, URL-safe, 256 bits) and hashing to 32 bytes. Run them and see them fail.
- [x] 7.1 Implement `McpKeys.Generate()` / `Hash()` with `RandomNumberGenerator` and `SHA256` (design D9). Verify the 7.0 tests pass.
- [x] 7.2 Write failing integration tests for the `user-accounts` scenarios "Letter case does not make a second user", "An address is reported in lower case", "An administrator admits a new user", "An administrator grants administrator", "A user who is not an administrator is refused", "A malformed address is refused", "Deleting a user with purchases", "Deleting a user without purchases", "The only administrator demotes themselves", "One of two administrators steps down", "Reading one's own account", "Generating a first key" (HTTP half: a key is returned and `hasMcpKey` becomes true), "A key is never shown again" and "The database does not hold the key". Also write the `api-surface` scenarios "Adding a user over HTTP", "Adding an existing address over HTTP", "A non-administrator over HTTP", "Deleting a user who owns purchases over HTTP", "Generating a key over HTTP" (including `Cache-Control: no-store`) and "Reading one's own account over HTTP". Run them and see each fail.
- [x] 7.3 Implement `UserService` (add, delete with the owns-purchases conflict, grant/revoke with a `FOR UPDATE` last-administrator guard, regenerate key, read self), plus `UsersController` and `MeController` with the `Administrator` policy and the error codes of design D11. Verify the 7.2 tests pass.
- [x] 7.4 Write a failing test where two administrators demote each other concurrently and exactly one demotion succeeds. Make it pass through the lock of 7.3. If it already passes, check that it actually exercises the race (for example, by removing the lock and seeing it fail), and record that.

## 8. MCP requires a key (BE)

- [x] 8.0 Write failing tests for the `access-control` scenarios "stdio without a key does not start", "stdio with an unknown key does not start", "An HTTP tool call without a key is refused", "A tool call acts as the key's user", "A regenerated key takes effect over HTTP at once", "A regenerated key takes effect over stdio at once" and "A refused key is not echoed". Also write the `user-accounts` scenarios "Generating a first key" (MCP half) and "Regenerating replaces the old key", and the `api-surface` scenarios "Duplicate guard spans interfaces" and "Users and keys are not managed over MCP". Run them and see each fail.
- [x] 8.1 Implement `McpCurrentUser`: stdio reads `EXPENSES_MCP_KEY`, resolves the key at startup, and checks it again on every tool call; http uses the `McpKey` bearer scheme and a fallback policy (design D9). Verify the 8.0 tests pass, then the full BE suite, including the existing MCP tool tests (given a seeded key).
- [x] 8.2 Extend the two-user isolation test class to call every MCP tool as the second user against the first user's data, and verify that nothing of the first user's is returned or changed.

## 9. MCP key panel (FE)

- [x] 9.0 Write failing component tests for the `browser-client` scenarios "No key yet", "Regenerating asks first", "The new key is shown and copied", "Leaving the screen discards the key", "The key is not stored by the browser" and "The ledger cannot be reached". Run them from the uppercase `C:\` path and see each fail.
- [x] 9.1 Add the API client calls for `GET /me` and `POST /me/mcp-key`, and the `McpKeyPanel` on the settings screen. Hold the key in component state only (design D12). Verify the 9.0 tests pass, and that `npm run style` and `npm test` are clean.
- [x] 9.2 Add an e2e check: sign in, generate a key on the settings screen, and use it for an MCP HTTP call that lists purchases. Verify `./test-e2e.sh` passes.

## 10. Documentation and deployment (no behaviour; exempt from test-first)

- [x] 10.1 Update `BE/README.md`: replace `AllowedEmails` with `BootstrapAdmin` in the settings and Railway tables, remove "The MCP host has no sign-in", document `EXPENSES_MCP_KEY` under "Connecting an MCP client", and add the local-dev note from design Risks. Update `Expenses.Mcp/README.md` and `FE/README.md` to match. Verify every setting name matches code.
- [x] 10.2 Update `BE/ARCHITECTURE.md`: add `User`, `ICurrentUser` and `IUserRepository` to the rings diagram. Verify `ProjectReferenceRulesTests` still pass.
- [x] 10.3 Run `./test-be.sh`, `./test-fe.sh` and `./test-e2e.sh` together, and record their results. Recorded 2026-12-21: BE 1082 passed, 0 failed, 2 skipped (the two manual-only Claude API tests); `ProjectReferenceRulesTests` 7/7. FE 510/510 across 34 files, and `npm run style` clean. e2e 7/7, including `mcp-key.spec.ts` against an `mcp` service added to the e2e stack.

## Workflow follow-up

- Deploy per design Migration Plan: set `Authentication__BootstrapAdmin` and remove `Authentication__AllowedEmails__0` on Railway **before** deploying; then sign in, generate the MCP key, and set `EXPENSES_MCP_KEY` in each MCP client.
- Archive the change once it is deployed and verified.
- A later change: a users screen in the browser client.
