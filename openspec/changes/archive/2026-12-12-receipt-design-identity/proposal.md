# Proposal

## Why

The client works, but it has no visual identity of its own: system fonts, an off-white page, white panels, a forest-green accent and one corner radius on everything. It could be any form app. Every flow in it starts from a thermal receipt, and that object already has the layout this data needs: a narrow column, figures right-aligned in one column, rules between groups, and a total line. The first round of fixes (shared buttons, styled capture states, the running line balance, app icon) is done. This change gives the client a look taken from the receipt, and makes two placement changes that round could not make because the current spec requires the opposite.

## What Changes

- **New look across every screen.** A cool paper page with white receipt slips, near-black ink, faded grey for secondary text, and one indigo accent ("Carbon", the colour of carbon-copy ink) replacing green. Amber and red keep their meanings. One typeface, Atkinson Hyperlegible Next, self-hosted, in two weights, with tabular figures for every amount. The app icon is recoloured to match.
- **Home reads as one receipt.** The month total is set as the receipt's total line rather than a caption over a large number. Recent purchases are grouped under day headings ("Today", "Yesterday", a date) instead of repeating the day in each row. Each row shows the merchant, its number of lines and whether it has a receipt, with amounts in one right-aligned column. The "A · B · C" metadata string goes away.
- **The review screen reads as one slip.** Expense lines become rows on a single white slip separated by hairlines, instead of a stack of bordered cards. The running line balance becomes the slip's footer, marked by the only dashed rule in the app.
- **The client follows the device's appearance.** It switches to a dark palette when the device is set to dark mode. The one animation, the balance changing to "Adds up", is dropped when the device asks for reduced motion.
- **BREAKING (spec): "Clear all" leaves the home screen.** The units screen becomes a Settings screen with two sections, Units (the alias management that exists today) and Ledger (Clear all). Home keeps two quiet tools, Settings and Export, beside capture. Clearing still works exactly as it does now: the same confirmation step, count check and messages.
- **BREAKING (spec): fiscal failure evidence is folded away.** When a scanned code fetches no invoice, the screen still states why and still offers the photograph. The QR code content and the fiscal site request move into a closed "Technical details" disclosure, so the reason and the next step are what the screen leads with. Nothing is removed, and the disclosure opens with one tap.
- **The running line balance is written into the spec.** It was added in the first round without a requirement.
- **Unchanged:** every flow, every API call, capture-first priority, touch targets, safe-area handling, and what the home screen reports.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `browser-client`:
  - Modified: recent purchases are grouped by day; unit aliases are managed from a Settings screen; the fiscal failure evidence sits behind a "Technical details" disclosure; clearing's confirmation scenarios refer to the screen it now lives on.
  - Removed: "The ledger can be cleared from the home screen".
  - Added: the ledger can be cleared from the Settings screen; the review screen shows how the lines stand against the total; the client follows the device's colour scheme and motion preferences.

## Impact

- **FE**: `styles/base.css` (tokens, dark palette, font), `styles/buttons.css`, every CSS module, `components/MonthHeader`, `components/RecentList` and `components/PurchaseRow` (day grouping), `routes/CaptureReviewForm` (slip layout, balance footer), `routes/Capture` (disclosure), `routes/Units` renamed to `routes/Settings` with a Ledger section, `routes/Home` (tools), `routes/routes.tsx` (`/settings`, `/units` redirects), `public/` icons, and their tests.
- **Dependencies**: adds `@fontsource/atkinson-hyperlegible-next` (fonts bundled with the app, no third-party font request).
- **e2e**: the capture specs use button names that do not change. Any selector on "Units" or "Clear all" from home needs updating.
- **BE, API, MCP, data**: none.
