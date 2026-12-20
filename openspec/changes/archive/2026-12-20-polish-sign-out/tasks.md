# Tasks

Run FE tests from the uppercase `C:\` path. From the lowercase `c:\` path every suite fails to load.

## 1. Settings shows the account first (D2)

- [x] 1.0 In `routes/Settings.test.tsx`, under "The user can see who is signed in and sign out", add the failing test for scenario "The account comes first": signed in, the Account section's heading comes before Units and Ledger in document order. Verify it fails with `npm test -- Settings`.
- [x] 1.1 Move the Account section above Units and Ledger in `routes/Settings.tsx`. Verify 1.0 passes, along with the existing "The signed-in account is shown" and "Signing out returns to sign-in" tests.

## 2. Home names the signed-in account (D1)

- [x] 2.0 In `routes/Home.test.tsx`, add failing tests for "The home screen names the signed-in account". Render inside `SignInGate` with a `SignIn` over `FakeGoogle` and an `idToken` for `owner@example.com`.
  - Scenario "The account is named on the home screen": `owner` is shown and `owner@example.com` is not.
  - Scenario "No sign-in, no name": with `signIn` null, no account name is rendered.
  - The name is not a link or a button.
  - Verify all three fail.
- [x] 2.1 Add the account name at the left of Home's tools row in `routes/Home.tsx` and `Home.module.css`, as D1 describes: the part before the `@`, muted, truncating with an ellipsis; Settings and Export grouped on the right. Verify 2.0 passes and `Home.layout.test.tsx` still passes.
- [x] 2.2 Add a check to `FE/DEVICE-CHECKLIST.md`: on a narrow phone, a long account name truncates without pushing Settings or Export off the row or wrapping it. Documentation only, so there is no test. Verify the row appears in the checks table.

## 3. Leaving sign-in drops the ledger data held (D3)

- [x] 3.0 Give `SignInGate.test.tsx`'s render helper a `QueryClientProvider`, keeping the existing tests green. Then add failing tests for "Leaving sign-in drops the ledger data held":
  - Scenario "Signing out drops what was loaded": seed the query cache, call `signIn.signOut()`, and the cache holds no queries.
  - Scenario "A refused account drops what was loaded": same, through `signIn.forbidden()`.
  - Through `signIn.expired()`: same.
  - Verify they fail.
- [x] 3.1 In `auth/SignInGate.tsx`, take the query client with `useQueryClient()` and clear it in an effect whenever the status is not `signed-in`. Verify 3.0 passes.
- [x] 3.2 Run the whole FE suite and add a `QueryClientProvider` to any other test that renders `SignInGate` without one (check `Capture.test.tsx`, `CaptureReview.signIn.test.tsx` and `Settings.test.tsx`). This only adjusts test harnesses, so it adds no behaviour test. Verify `npm test` passes.

## 4. Sign-in is shared between open tabs (D4)

- [x] 4.0 In `auth/signIn.test.ts`, add failing tests for "Sign-in is shared between open tabs". Each `SignIn` gets its own `EventTarget` as the storage-event source, and each test dispatches a `StorageEvent` for `expenses.signIn` after writing or removing the stored value.
  - Scenario "Signing out in one tab signs out the others": a signed-in `SignIn` receives a removal and its state becomes `signed-out`. `disableAutoSelect` is not called again.
  - Scenario "Signing in in one tab signs in the others": a signed-out `SignIn` receives a valid unexpired token and its state becomes `signed-in` with that email.
  - Scenario "A renewal in one tab answers a prompt in another": a pending `askUser()` and a pending `renew()` both resolve with the token from the event, and `asking` becomes false.
  - A token arriving already expired is ignored.
  - A `key: null` event (storage cleared) counts as a removal.
  - Adopting a token from another tab does not write to storage.
  - Verify they fail.
- [x] 4.1 Add `watchHeldToken(onChange, target)` to `auth/heldToken.ts`, validating the new value the way `readHeldToken` does. Verify the suite compiles and the 4.0 tests now fail only on `SignIn`'s state, not on a missing export.
- [x] 4.2 In `auth/signIn.ts`, subscribe in the constructor through an event-target parameter that defaults to `window`. Factor `accept` into `adopt(held)`, which does not write to storage, plus the write. Handle removal as D4 describes. Verify 4.0 passes.
- [x] 4.3 In `SignInGate.test.tsx`, add an integration test for scenario "Signing in in one tab signs in the others": the gate shows the sign-in screen, a storage event delivers a token, and the requested route is rendered with no reload. Verify it passes.
- [x] 4.4 In `CaptureReview.signIn.test.tsx`, add an integration test for scenario "A renewal in one tab answers a prompt in another": while the in-place prompt is over an edited review, a storage event delivers a token; the prompt closes, the confirm is repeated with that token, and the edits are still shown. Verify it passes.

## 5. Documentation and checks

- [x] 5.1 Update the Sign-in section of `FE/README.md`. Documentation only, so there is no test. Verify the section reads correctly against the code. It should say:
  - Settings shows the account first and Home names it;
  - leaving sign-in clears the query cache (the gate);
  - tabs share sign-in through the `storage` event on `expenses.signIn`, which the iOS home-screen app does not share with Safari.
- [x] 5.2 Run `npm run format`, `npm run lint` and `npm test` (the `fe-style-fix` skill clears what remains). Verify all three pass.

## Workflow follow-up

- Device check: sign out on desktop with two tabs open and confirm the second tab shows sign-in; confirm the Home name on a narrow phone (DEVICE-CHECKLIST row from 2.2).
- Archive the change once it has been deployed and checked.
