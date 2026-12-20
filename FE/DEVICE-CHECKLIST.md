# Manual device checklist

Three things the home screen depends on cannot be observed in jsdom: whether the camera actually
opens, what the safe-area insets resolve to, and how the layout behaves as the browser toolbar
collapses. They are checked by hand on a real iPhone and a real Android device, not simulated
(D15). The rest of the behaviour is covered by `npm test`.

Run it with `FE_HOST=1 ./up.sh` from the repository root. It serves the page and the API over HTTPS
at `LAN_HOST` (`<machine-name>.local`, or an IPv4 address you set it to) and prints both URLs.
Over plain HTTP a LAN address is not a secure context, so check 1 would fail for that reason alone,
and the page's calls to the API would be blocked as mixed content.

Before the checks, on each device:

1. Open the API URL `up.sh` prints (`https://<LAN_HOST>:5443/openapi/v1.json`) and accept the
   certificate warning.
2. Open the page (`https://<LAN_HOST>:5173`) and accept its warning.

If home says the ledger could not be reached, step 1 has not taken. A request to a certificate
the device has not accepted fails with no warning at all, and iOS can forget an accepted exception
(after a browser restart, say). Open the API URL again and accept.

Record the outcome in the results table below each time the layout, the capture control or the
viewport handling changes.

## Checks

| # | Check | Why it cannot be automated |
| --- | --- | --- |
| 1 | Tapping **Capture a receipt** opens `/capture` with the rear camera live in a viewfinder, after at most the browser's own permission prompt. Refusing the prompt leaves **Photograph the receipt** on its own, with no error. | Needs a real camera and real permission UI; jsdom has neither. |
| 2 | Pointing the camera at a fiscal QR code reads it within a few seconds, releases the camera, and shows the fetched invoice for review with no photograph taken. Where the invoice cannot be fetched, the screen says so and offers the photograph. | Needs a real camera, a real code and a real portal. |
| 3 | **Photograph the receipt** opens the rear-facing camera directly — not a file browser — from that one tap, on iOS as well as Android; dismissing it leaves the capture screen as it was. | iOS grants camera access only to the interaction that requested it (D3); jsdom has no gesture model. |
| 4 | Scrolling the recent list collapses the browser toolbar, and the capture control stays fully visible and tappable throughout. | `100dvh` resolves against a viewport jsdom does not have. |
| 5 | The capture control clears the home indicator on a device that has one — no part of it sits under the indicator, and it is tappable along its whole width. | `env(safe-area-inset-bottom)` resolves to zero outside a real device. |
| 6 | The header is not cut off by the notch, the dynamic island or the rounded corners, in portrait and in landscape. | `env(safe-area-inset-top/left/right)`, as above. |
| 7 | Nothing scrolls horizontally, including with a purchase whose merchant name is very long. | Depends on real text metrics. |
| 8 | Tapping the capture control does not zoom the page, and text stays legible without pinching. | iOS zooms on focusing a control below 16px; jsdom has no zoom. |
| 9 | With the device set to dark mode, every screen (home, capture, review, settings, both dialogs) shows a dark page with light text, no white panel is left over, and the browser bar matches the header. Switching back to light while the app is open restyles it without a reload. | jsdom evaluates neither `prefers-color-scheme` nor custom properties; `contrast.test.ts` guards only the token values. |
| 10 | With reduced motion turned on, a review going from "€… left" to "Adds up" changes with no fade; with it off, the verdict fades in once. | jsdom evaluates no media query and runs no animation. |
| 11 | Signed in with a long address on the narrowest phone available, home names the account at the left of the tools row, cut short with an ellipsis; Settings and Export stay on the same row, fully visible and tappable. | Depends on real text metrics and viewport width. |

## Devices

Check on at least one of each. Android Chrome is more permissive about the camera gesture than iOS
Safari, so an Android pass is not evidence for check 1.

- iPhone, iOS Safari
- Android phone, Chrome

## Results

Not yet run. Record each run as a row: date, device, OS and browser version, and the outcome of
each numbered check.

| Date | Device | OS / browser | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | Notes |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2026-12-12 | Owner's phone | Not recorded | | | | | | | | | ✓ | ✓ | | `receipt-design-identity` 7.3: Home day groups and total line, Settings with Clear all, Technical details closed then opened, review "left" to "Adds up", in light, dark and reduced motion — reported fine by the owner. Checks 1–8 not re-run. |
| | | | | | | | | | | | | | | |
