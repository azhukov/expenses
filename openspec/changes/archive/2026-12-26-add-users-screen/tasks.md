# Tasks

Run the FE tests from an uppercase `C:\` path, or every suite fails to load.

## 1. A refusal to manage users keeps the user signed in

- [x] 1.0 In `FE/src/api/client.signIn.test.ts`, write failing tests from "Losing administrator does not end sign-in" (D3): a 403 with `auth.not_administrator` does not call `session.forbidden()`, and the thrown `LedgerError` still carries the code and message. Add guards that a 403 with an unknown code, and one with no JSON body, still call it. Verify the first fails because `forbidden()` was called; the guards pass from the start and are there to pin today's behaviour
- [x] 1.1 Exempt `auth.not_administrator` in `ledgerFetch`, reading the code from a clone of the response. Verify 1.0 and the existing "An account that is not allowed" test pass
- [x] 1.2 Correct the sentence on 403 in the "Sign-in" section of `FE/README.md` and the comment on `ledgerFetch` (documentation, no test). Verify both name the two codes

## 2. Client calls for users

- [x] 2.0 In `FE/src/api/reads.test.ts` and `writes.test.ts`, write failing tests for listing users, adding one, setting administrator (`PUT` with `{ isAdmin }`) and deleting one (204, no body read), each also surfacing the ledger's own message on a rejection. Verify they fail because the functions do not exist
- [x] 2.1 Add `UserView` to `types.ts`, the four calls to `reads.ts` and `writes.ts`, and `queryKeys.users` with a `useUsers` hook that takes `enabled` to `queries.ts` (D2). Verify 2.0 passes

## 3. The invitation text and link

- [x] 3.0 Write a failing `FE/src/api/invitation.test.ts` from "What the invitation contains" and "An address with reserved characters": the text names the origin, the host, the address and "Sign in with Google"; the link has one recipient and only `subject` and `body`, encodes spaces as `%20` and line breaks as `%0D%0A`, and decodes back to the same text. Verify it fails because the module does not exist
- [x] 3.1 Implement `FE/src/api/invitation.ts` with the wording in D5. Verify 3.0 passes

## 4. Reaching and reading the users screen

- [x] 4.0 Write failing tests in `FE/src/routes/Settings.test.tsx` ("An administrator is offered the users screen", "Another user is not offered it") and a new `FE/src/routes/Users.test.tsx` ("Another user opens its address", asserting that `/users` is never requested; "Users are listed"; "The users cannot be read", including trying again). Verify each fails for the missing link or route
- [x] 4.1 Add `routes/Users.tsx` with its stylesheet and the `/settings/users` route, showing the list, the reader's own mark, and the not-an-administrator, loading and failed states (D1, D2). Verify the `Users.test.tsx` cases pass
- [x] 4.2 Add the "Users" section to `Settings.tsx`, shown only when the account reports `isAdmin`. Verify the `Settings.test.tsx` cases pass

## 5. Adding and inviting

- [x] 5.0 In `Users.test.tsx`, write failing tests from "Adding a user", "Adding someone who is already a user", "An empty address sends nothing", "Sending an invitation" (the link's `href`), "Inviting someone added earlier", "Copying an invitation" and "The clipboard is unavailable", plus one that the reader's own row offers no invitation. Verify each fails for the missing control
- [x] 5.1 Add the form, with the rejection beside the field and the "can now sign in" notice. Verify the three adding tests pass
- [x] 5.2 Add `components/InvitationActions.tsx` with "Send invitation" and "Copy invitation", used by each row and by the notice (D4). Verify the remaining 5.0 tests pass

## 6. Roles and deletion

- [x] 6.0 In `Users.test.tsx`, write failing tests from "Granting administrator", "Revoking administrator", "A change that fails", "Deleting a user", "Cancelling a deletion", "The user owns purchases", "One's own row" and "Demoted while the users screen is open". Verify each fails for the missing control or state
- [x] 6.1 Add the role control to every row but the reader's own, with its failure beside the row (D6, D7). Verify the role tests and "One's own row" pass
- [x] 6.2 Add `components/DeleteUserDialog.tsx`, following `DeletePurchaseDialog`, and open it from the row. Verify the three deletion tests pass
- [x] 6.3 On `auth.not_administrator` from any call on the screen, refresh the account and drop the cached users (D3). Verify "Demoted while the users screen is open" passes
- [x] 6.4 Describe the users screen and the invitation in `FE/README.md` (documentation, no test). Verify it says that no email is sent by the system

## 7. Google sign-in instructions

- [x] 7.1 Rewrite the "Google sign-in" paragraph of `BE/README.md` (documentation, no test): the consent screen settings from the Migration Plan, that people need not be test users, that name and picture arrive in the token but are never read, and that showing an app name needs brand verification with an owned domain. Verify no instruction to add test users remains

## 8. Integration

- [x] 8.1 Add `FE/e2e/users.spec.ts`: from settings, open the users screen, add a user with an address unique to the run, check the invitation link, grant and revoke administrator, delete them, and see them gone. The behaviour is already specified above, so this checks the real stack rather than driving the code. Verify with `./test-e2e.sh`
- [x] 8.2 Verify `npm run style`, `npm test` and `npm run build` pass in `FE`

## Workflow follow-up

- After deploying, the owner sets up the consent screen and checks sign-in with a second Google account, as in design.md's Migration Plan.
- Archive the change once that check has passed.
