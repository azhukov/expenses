# Design

## Context

All colour and spacing already comes from custom properties in `FE/src/styles/base.css`. Buttons come from the shared classes in `FE/src/styles/buttons.css`, which each CSS module pulls in with `composes: … from global`, and `src/test/setup.ts` loads that sheet so the touch-target tests can measure buttons. So a palette change is mostly a token change. What is not a token change is layout: `MonthHeader` (caption over a 2rem number), `PurchaseRow` (merchant over "Today · 2 lines · Receipt", amount right), and the review form's `.line` cards (bordered, rounded, one per line).

`structure.config.json` allows global stylesheets only in `src/styles/`, and a CSS module only beside its component. `Home.test.tsx` counts exactly four controls on Home. `Home.layout.test.tsx` reads computed styles from the loaded sheets: touch targets, `100dvh`, and `env(safe-area-inset-*)` in declarations. jsdom resolves neither `env()` nor custom properties, nor `prefers-color-scheme`. See proposal.md for motivation and the delta spec for the behaviour.

## Goals / Non-Goals

**Goals:**
- Every colour on every screen comes from a token, so the dark palette is one `@media` block that redefines the tokens.
- The receipt look is carried by layout and type, not by decoration: no paper texture, torn-edge graphics or monospace costume.
- One bold element only, the review balance footer. Everything else stays quiet.

**Non-Goals:**
- No in-app theme switch; the device decides.
- No change to any flow, API call, query, or the capture-first hierarchy.
- No restyle of the native camera or the date/number pickers.

## Decisions

**D1. Tokens are renamed for what they are on a receipt, and the dark palette redefines the same names.**

| Token | Light | Dark | Role |
|---|---|---|---|
| `--colour-page` (Paper) | `#F5F6F4` | `#16181C` | page, dock |
| `--colour-surface` (Slip) | `#FFFFFF` | `#1E2026` | header, list, review slip, dialogs |
| `--colour-ink` (Ink) | `#23252B` | `#E6E7EA` | text |
| `--colour-ink-muted` (Faded) | `#6B6F78` | `#A2A6AF` | secondary text, day headings |
| `--colour-line` | `#D9DBD6` | `#30333B` | hairlines (decorative, not text) |
| `--colour-accent` (Carbon) | `#3B3F9E` | `#A9ADF5` | primary action, focus ring |
| `--colour-accent-ink` | `#FFFFFF` | `#16181C` | text on Carbon |
| `--colour-attention` / `-surface` | `#8A5A00` / `#FDF4E0` | `#F2B85A` / `#2E2414` | review banner, balance off |
| `--colour-failure` | `#97231F` | `#FF8F87` | errors, danger button |

The names are kept (`--colour-page` and so on) so no module changes for the palette alone. Measured contrast: Faded on Paper is the weakest pairing at 4.65:1 (light) and 7.29:1 (dark), and every other text pairing is 5:1 or better, so all meet AA. `color-scheme: light dark` replaces `light` in `base.css` and the meta tag, so native controls follow. `theme-color` gets a second meta with `media="(prefers-color-scheme: dark)"`.
*Alternative:* keep the green. Rejected: green is the default for a money app and says nothing about receipts. Indigo carbon-copy ink is specific to receipts.
*Alternative:* invert the palette mechanically for dark. Rejected: Carbon at `#3B3F9E` on a dark slip is 1.85:1. Each dark value is chosen and measured.

**D2. One typeface, self-hosted: Atkinson Hyperlegible Next, weights 400 and 700, from `@fontsource/atkinson-hyperlegible-next`.** Its `400.css` and `700.css` are imported in `main.tsx` and in `src/test/setup.ts` beside `buttons.css`. It was designed to stay readable at a glance, its figures are distinct (no 1/l/I or 0/O confusion), and it has tabular figures. It is bundled, so the LAN and Railway deployments make no third-party request. Type scale at 1.25: 13 / 16 / 20 / 25 / 39px as `--text-1`…`--text-5`. Body stays 16px so iOS never zooms an input. Every amount sets `font-variant-numeric: tabular-nums`. The `system-ui` stack remains the fallback, with `font-display: swap`.
*Alternative:* a monospace face for figures. Rejected: it is the obvious receipt costume and a common template tell. Tabular figures line up just as well in the body face.
*Alternative:* a separate display face for the total. Rejected: a second family is more weight to load for one number.

**D3. The month total is set as a receipt's total line.** The header has the month name ("December 2026", Faded, `--text-1`) on its own line, then one row: "This month" left at `--text-2`, the amount right at `--text-5`, weight 700, baseline-aligned, with a 2px Ink rule under the row. The amount stays the one figure (spec: single figure, no breakdown).
*Alternative:* keep a large centred number. Rejected: a big number over a small label is the default hero, and a receipt prints its total as a labelled line.

**D4. Day grouping happens in `RecentList`, from the data it already has.** A pure function in `format/format.ts` groups `PurchaseView[]` (already most-recent-first) into `{ day: string, purchases }[]`, keyed by local calendar day through `parseOccurredAt`, and labelled by `describeWhen`. The list becomes one `<ul>` per day under an `<h2>` day heading (Faded, `--text-1`, weight 700, sentence case, not uppercase). `PurchaseRow` loses its `when` element and its middle dots. The second line becomes "2 lines" plus "Receipt" as plain Faded text separated by a gap, and the amount stays right in a fixed column.
*Alternative:* group in `month.ts` beside `recentPurchases`. Rejected: grouping is presentation, and `format` already owns the day arithmetic.
Tests that read `data-testid="when"` from a row move to the day heading.

**D5. The review lines become rows on one slip.** `.lines` gets the Slip background. Each `.line` loses its border, radius and own background and is separated by a 1px `--colour-line` hairline. The fixed two-column grid and the fixed height per line stay, so editing still never shifts the list. "Line 1" stays (receipt lines are a real sequence). The header (merchant, date, total) shares the same Slip with a hairline below it, so the screen reads top to bottom as one receipt.

**D6. The balance footer is the one bold element.** The dock's `.balance` row gets a 1px dashed `--colour-ink-muted` top border, the only dashed rule in the app, and the verdict moves to `--text-3` weight 700. While unbalanced the verdict is Amber. When it reaches zero, "Adds up" is Ink with a check glyph (`aria-hidden`), and the verdict fades in over 150ms. That fade is the app's only non-user-triggered animation, wrapped in `@media (prefers-reduced-motion: no-preference)` so a reduced-motion device gets no animation by construction rather than by override.

**D7. The units screen becomes `Settings`, at `/settings`, with `/units` redirecting.** `routes/Units.tsx` and its CSS module and test are renamed to `Settings.*` (FE003/FE005 need the names to match). The page has `<h1>Settings</h1>` and two `<section>`s with `<h2>`: "Units" (today's unit cards, their headings moving to `<h3>`) and "Ledger" (a sentence on what clearing does, and a "Clear all purchases" danger-outline button that opens the existing `ClearLedgerDialog` unchanged). `routes.tsx` adds `{ path: '/units', element: <Navigate to="/settings" replace /> }` so a home-screen bookmark or a history entry still works. Home's tools become "Settings" (link) and "Export" (button), right-aligned, and the `.apart` rule from the first round is deleted.
*Alternative:* keep the route at `/units` and only change the title. Rejected: the address would then name one section of the page.
*Alternative:* a "Ledger" menu on Home. Rejected: it adds a popover component for one rare action.

After a successful clear the dialog closes and Settings stays open. The purchases query is invalidated as today, so Home shows the empty state when the user goes back. This is why the clearing scenarios now say "when the user returns to it".

**D8. The fiscal evidence goes in a native `<details>`.** In `Capture.tsx` the existing `<dl>` moves inside `<details className={styles.technical}><summary>Technical details</summary>…</details>`, below the notice and above the retry and photograph controls. It is native, so it is keyboard and screen-reader operable with no state. The summary gets the 44px target. Testing Library's `getByText` still finds content in a closed `<details>` in jsdom, so the existing assertions that the content is in the document still pass unchanged. New tests assert that the `<details>` is not `open` by default, and that the notice and photograph control are outside it.

**D9. The icon is recoloured, not redrawn.** `public/favicon.svg` changes its two `#1f6f4a` fills to Carbon `#3B3F9E`, the PNGs are re-rendered from it with the same Playwright script used in the first round, and `manifest.webmanifest`'s colours follow D1.

**D10. Contrast is asserted on the token values, not on rendered pixels.** jsdom cannot evaluate `prefers-color-scheme` or custom properties (Context). A unit test reads `base.css` as text, extracts the light and dark token values, and checks the D1 text pairings against WCAG AA with the standard relative-luminance formula. The rendered dark mode is a manual device check, like the safe-area insets already are (D15 of the original client).
*Alternative:* Playwright with `colorScheme: 'dark'` and computed colours. Kept as a manual or e2e check. A unit test that fails on a bad token is cheaper and runs on every `npm test`.

## Risks / Trade-offs

- [The font adds to the first load on a phone: about 12 KB per weight for Latin, plus about 7 KB per weight for Latin Extended (č, ć, š, ž, đ on Montenegrin merchant names)] → the package's `unicode-range` rules mean a browser fetches a subset only when the page uses its characters, and `font-display: swap` shows text in the fallback immediately.
- [Moving "Clear all" makes it one tap further away for someone who uses it] → clearing is rare and irreversible. Settings is one tap from Home.
- [Folding the evidence hides it from someone diagnosing a bad code] → one tap opens it, and the stated reason stays visible. The disclosure is open in the DOM for tests and copy-paste.
- [Day headings add vertical space to a short list on a small phone] → headings are `--text-1` with tight spacing, and the list already scrolls under a fixed dock.
- [Dark mode can only be checked by eye in the test environment] → D10 guards the values, and the device checklist (`FE/DEVICE-CHECKLIST.md`) gains dark-mode and reduced-motion items.
- [e2e selectors on "Units" or "Clear all"] → none exist today (checked). The capture specs use "Confirm" and "Remove", which do not change.

## Migration Plan

Deploy the FE alone. `/units` redirects, so bookmarks keep working. Rollback is the previous FE build. There is no data or API change.
