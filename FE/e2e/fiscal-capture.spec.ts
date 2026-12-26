import { expect, test } from '@playwright/test'

import {
  aimedAt,
  confirmByHand,
  forgetInvoice,
  payloadFor,
  receipt,
  uniqueAmount,
} from './steps.js'

/**
 * QR-first capture with a live camera (D40): the code is read and sent on its own. Where the
 * verification service holds the invoice, it goes straight to review with no photograph; where it
 * does not, the screen falls back to a photograph that carries the payload with it. Its own file
 * because a fake camera is a launch option, which Playwright applies per worker, not per test.
 *
 * The service is docker-compose.e2e.yml's stub portal, which holds exactly one invoice — the one
 * recorded from the real portal for the fixture receipt — and has no record of any other.
 */
// A fake camera stream, and permission to use it without a prompt. What the camera "sees" is
// decided by the detector installed below, not by the stream.
test.use({
  permissions: ['camera'],
  launchOptions: { args: ['--use-fake-device-for-media-stream', '--use-fake-ui-for-media-stream'] },
})

/** The one invoice the stub portal holds (BE/tests/.../Fixtures/verify-32AA….json). */
const recordedIkof = '32AA324CFF5030271E16D59F7F8EF636'

/** The invoice code the stub portal refuses with a 500 (e2e/portal/server.mjs). */
const refusedIkof = 'E2EPORTALREFUSES500'

test('a code whose invoice is fetched goes to review and is confirmed with no photograph', async ({
  page,
  request,
}) => {
  // The stub portal holds one invoice, and the ledger takes it once (add-families, D5): on a stack
  // kept from an earlier run it is there already, so that run's purchase goes first.
  await forgetInvoice(request, recordedIkof)

  const payload = payloadFor(recordedIkof)
  const captured = await aimedAt(page, payload)

  await page.goto('/')
  await page.getByRole('link', { name: 'Capture a receipt' }).click()

  // The code is read, sent on its own, and the stub portal answers with the invoice ("The invoice
  // is fetched"): review follows, and no photograph is asked for.
  await expect(page.getByRole('button', { name: 'Confirm' })).toBeVisible({ timeout: 20_000 })
  await expect(page.getByLabel('Photograph the receipt')).toHaveCount(0)

  const fiscal = captured.get('/receipts/capture-fiscal')
  expect(fiscal?.state).toBe('Extracted')
  expect(fiscal?.fiscalPayload).toBe(payload)

  await confirmByHand(page, `E2E Invoice ${Date.now()}`, uniqueAmount())

  // Confirmed from the payload alone: no image was ever uploaded.
  expect(captured.has('/receipts/capture')).toBe(false)
})

test('a code whose invoice cannot be fetched falls back to a photograph that carries it', async ({
  page,
}) => {
  const payload = payloadFor(`E2E${Date.now()}`)
  const captured = await aimedAt(page, payload)

  await page.goto('/')
  await page.getByRole('link', { name: 'Capture a receipt' }).click()

  // The stub portal has no record of this invoice, so the code is read, sent on its own, and comes
  // back with no invoice ("The invoice is not fetched"), and the screen says that is why (D47).
  await expect(page.getByText(/no record of this invoice/i)).toBeVisible({ timeout: 20_000 })
  expect(captured.get('/receipts/capture-fiscal')?.fiscalPayload).toBe(payload)

  await page.getByLabel('Photograph the receipt').setInputFiles(receipt)

  await confirmByHand(page, `E2E Fiscal ${Date.now()}`, uniqueAmount())

  // The payload the camera read went with the photograph, so the ledger could still ask the
  // service about it rather than decoding the photograph for a second opinion (D31).
  const upload = captured.get('/receipts/capture')
  expect(upload?.fiscalPayload).toBe(payload)
  expect(upload?.supplied.ikof).toMatch(/^E2E/)
})

test('a code the fiscal service refuses names the refusal and still offers a photograph', async ({
  page,
}) => {
  const captured = await aimedAt(page, payloadFor(refusedIkof))

  await page.goto('/')
  await page.getByRole('link', { name: 'Capture a receipt' }).click()

  // "The verification service refused or answered unreadably": the reason, with its status, in
  // place of one sentence for every cause.
  await expect(page.getByText(/refused the request \(HTTP 500\)/i)).toBeVisible({ timeout: 20_000 })
  await expect(page.getByLabel('Photograph the receipt')).toBeAttached()
  expect(captured.get('/receipts/capture-fiscal')?.state).toBe('Failed')

  // What the camera read, and the request the ledger actually sent the (stub) fiscal site — folded
  // under "Technical details" until asked for (receipt-design-identity: "The evidence is folded
  // away until asked for"), so it is hidden first and shown once opened.
  await expect(page.getByText(payloadFor(refusedIkof), { exact: true })).toBeHidden()
  await page.getByText('Technical details', { exact: true }).click()
  await expect(page.getByText(payloadFor(refusedIkof), { exact: true })).toBeVisible()
  await expect(page.getByText(/^POST http:\/\/portal:8080\/ic\/api\/verifyInvoice$/)).toBeVisible()
  await expect(page.getByText(`iic=${refusedIkof}`, { exact: true })).toBeVisible()
})
