# Tasks

Run FE tests from PowerShell in `C:\Projects\expenses\FE` (uppercase drive letter), or every suite fails to load. Run `npm run style` after each section; use the `fe-style-fix` skill if it is not clean.

## 1. Foundations: font and tokens

- [x] 1.1 Add `@fontsource/atkinson-hyperlegible-next` and import its `400.css` and `700.css` in `FE/src/main.tsx` and `FE/src/test/setup.ts` (design D2). Dependency setup, so no test; verify `npm run build` succeeds and the built CSS contains `@font-face` rules for both weights with `latin` and `latin-ext` `unicode-range`s.
- [x] 1.2 Add the type scale `--text-1`…`--text-5`, set the body font stack with the fallback, and set `font-variant-numeric: tabular-nums` on the amount classes (design D2). Presentation with no spec behaviour, so no test; verify `npm test` still passes unchanged.

## 2. The client follows the device's colour scheme

- [x] 2.0 Write a failing test, `FE/src/styles/contrast.test.ts` reading `base.css` as text (design D10), for the scenario "Contrast holds in both": extract the light tokens and the `prefers-color-scheme: dark` tokens, and assert AA (4.5:1) for Ink, Faded, Attention and Failure on Paper and Slip, and Accent-ink on Accent. Run it and see it fail because there is no dark block. Structure FE001 permits only `.ts`/`.tsx`/`.css` in `src/`, and FE007 needs an implementation beside a test, so add `FE/src/styles/contrast.ts` holding the luminance helper, with the test beside it, and add `styles` to `layers` at rank 0 in `structure.config.json` if FE008 requires it.
- [x] 2.1 Set the light token values and add the dark `@media (prefers-color-scheme: dark)` block from design D1, change `color-scheme` to `light dark` in `base.css` and `FE/index.html`, and add the dark `theme-color` meta. Replace every remaining literal colour in CSS modules with a token (`grep -rn "#[0-9a-fA-F]\{3,6\}\|rgb(" FE/src --include=*.css` returns only `base.css`, plus the viewfinder's `#000`, which stays). Verify 2.0 passes.
- [x] 2.2 Recolour `FE/public/favicon.svg` to Carbon, re-render `apple-touch-icon.png`, `icon-192.png` and `icon-512.png`, and update `manifest.webmanifest`'s colours (design D9). An asset, so no test; verify by opening the 512px PNG.
- [x] 2.3 Add dark-mode and reduced-motion items to `FE/DEVICE-CHECKLIST.md`, and list "Contrast holds in both" with its test under a `receipt-design-identity` heading in `BE/tests/SCENARIO-COVERAGE.md`. Documentation, so no test; verify both files name the scenario.

## 3. Home reads as one receipt

- [x] 3.0 Write failing tests. In `FE/src/format/format.test.ts`, test the day grouping function from design D4: purchases on one day share a group, the groups keep most-recent-first order, and a 21:00 purchase stays on its own day. In `FE/src/routes/Home.test.tsx`, test the scenarios "Purchases are grouped by day", "A recent date is described in relative terms" and "An older date is shown as a date" (one "Today" heading over two rows, a "Yesterday" heading over one, no row repeating its day), and "Recent purchases are shown" as amended. Introduce the grouping function as a stub returning one group, run the tests, and see them fail on the assertions.
- [x] 3.1 Implement the grouping in `format.ts`, render one list per day under an `<h2>` heading in `RecentList`, and remove the `when` element and middle dots from `PurchaseRow` (design D4). Move existing assertions on `data-testid="when"` to the heading. Verify 3.0 passes, and that `Home.layout.test.tsx`'s "constrains a long merchant name" and touch-target tests pass unaltered.
- [x] 3.2 Restyle `MonthHeader` as the total line (design D3). Presentation, covered by the existing "The total reflects the current month", "No purchases this month" and "No breakdown accompanies the total" tests; verify they and the safe-area header test pass unaltered.
- [x] 3.3 Add this section's scenarios and tests to the `receipt-design-identity` heading in `BE/tests/SCENARIO-COVERAGE.md`. Documentation, so no test; verify every scenario of the amended "Recent purchases are listed for recognition" and "Amounts and dates are formatted for reading" is listed.

## 4. Settings holds the units and clearing

- [x] 4.0 Write failing tests. Rename `FE/src/routes/Units.test.tsx` to `Settings.test.tsx` (it imports `./Settings` and renders `/settings`). Add the scenarios "The control is reachable from settings", "Activating the control deletes nothing", "Nothing to clear", "Confirming clears the ledger" (the dialog closes, Settings stays, the purchases query is invalidated) and "The count cannot be read" (the units section stays usable), mocking `countPurchases`/`clearLedger` as `Home.test.tsx` does today. Also add "The former units address still leads there" through the real `router` config. In `Home.test.tsx`, add "The home screen offers no way to clear", change "gives no other control the prominence of capture" to three controls (Settings, Export, capture), and change "leads to the units screen from home" to the Settings link. Run them and see them fail.
- [x] 4.1 Rename `routes/Units.tsx` and `Units.module.css` to `Settings.*`. Add the `<h1>Settings</h1>`, the Units and Ledger sections and "Clear all purchases" opening `ClearLedgerDialog`, add `/settings` and the `/units` redirect to `routes.tsx`, and change Home's tools to Settings and Export, removing `.apart` (design D7). Move Home's four "The ledger can be cleared" tests into `Settings.test.tsx` as the 4.0 versions, rather than keeping both. Verify 4.0, `ClearLedgerDialog.test.tsx` and `npm run structure` pass.
- [x] 4.2 Add this section's scenarios and tests to the `receipt-design-identity` heading in `BE/tests/SCENARIO-COVERAGE.md`, and mark "The ledger can be cleared from the home screen" as removed there. Documentation, so no test; verify every scenario of "The ledger can be cleared from the settings screen", the amended "Unit aliases can be managed from the client", "Clearing is confirmed against the number of purchases" and "A rejected clear is reported in the confirmation step" is listed.

## 5. Fiscal evidence behind "Technical details"

- [x] 5.0 Write failing tests in `FE/src/routes/Capture.test.tsx` for the scenario "The evidence is folded away until asked for": after a Failed fiscal capture, a `group` named "Technical details" exists and is not `open`, and the notice and the photograph control are not inside it. Amend "shows the QR code content and the request the fiscal site was sent" to open the disclosure first with `userEvent.click` on its summary. Run them and see the new test fail because there is no disclosure.
- [x] 5.1 Wrap the evidence `<dl>` in `<details>`/`<summary>Technical details</summary>` in `Capture.tsx`, with a 44px summary target (design D8). Verify 5.0 and every existing fiscal-failure test in `Capture.test.tsx` pass.
- [x] 5.2 Add this section's scenarios and tests to the `receipt-design-identity` heading in `BE/tests/SCENARIO-COVERAGE.md`. Documentation, so no test; verify every scenario of the amended "A photograph is taken only when the code produces no invoice" is listed.

## 6. The review screen reads as one slip

- [x] 6.0 Write failing tests in `FE/src/routes/CaptureReview.test.tsx` for the scenarios "A balance that does not add up does not block confirming" (if not already covered by the first round's "says how much is left… and still confirms", record that it passes at once as a guard) and "Decimal amounts add up exactly" through the screen (total 0.30, lines 0.10 and 0.20, "Adds up"). Run them and record which fail.
- [x] 6.1 Make any changes 6.0 needs in `CaptureReviewForm.tsx` or `review.ts`, and verify 6.0 passes.
- [x] 6.2 Restyle the review as one slip: header and lines on one Slip surface, lines as hairline-separated rows with no border or radius, and the balance footer with the dashed top rule and `--text-3` verdict (design D5, D6). Presentation, covered by the existing review tests; verify they all pass unaltered.
- [x] 6.3 Write a failing test for the scenario "Reduced motion is requested": read `CaptureReviewForm.module.css` as text, and assert that every `animation` or `transition` declaration in it sits inside a `@media (prefers-reduced-motion: no-preference)` block (jsdom cannot evaluate the media query, per design D10). Run it against a temporary unguarded rule to see it fail, then remove that rule.
- [x] 6.4 Add the "Adds up" fade inside `@media (prefers-reduced-motion: no-preference)` (design D6). Verify 6.3 passes.
- [x] 6.5 Add this section's scenarios and tests, and those of "The review screen shows how the lines stand against the total", to the `receipt-design-identity` heading in `BE/tests/SCENARIO-COVERAGE.md`. Documentation, so no test; verify every scenario of both added requirements is listed.

## 7. Integration checks

- [x] 7.1 Run `npm test`, `npm run style` and `npm run build` in `FE` and confirm all are clean. Report the output.
- [x] 7.2 Run `./test-e2e.sh` and confirm the capture specs pass.
- [x] 7.3 Work through the new `FE/DEVICE-CHECKLIST.md` items on a phone, in light mode, dark mode and with reduced motion on: Home day groups and total line, Settings with Clear all, a failed fiscal scan with Technical details closed then opened, and a review going from "€… left" to "Adds up". Take a screenshot of each, and confirm no text is clipped and the dock is above the home indicator.

## Workflow follow-up

- Archive with `/opsx:archive receipt-design-identity` after implementation, which syncs the delta into `openspec/specs/browser-client`.
