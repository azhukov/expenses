import { readFileSync } from 'node:fs'

import { expect, test, type APIRequestContext } from '@playwright/test'

import { formatted, localNow, receipt, uniqueAmount } from './steps.js'

/**
 * Reviewing and correcting a purchase after it was recorded (add-purchase-review-and-edit): from
 * the home screen's review banner to the queue, into a purchase, through the edit form, and back to
 * a queue that no longer lists it; then deleting a purchase from its own screen.
 *
 * Which state extraction reaches for the fixture receipt is not this test's to decide, so the one
 * purchase that needs review is arranged through the ledger's public HTTP interface: a real capture
 * of the fixture image, confirmed with NeedsReview as its reported outcome — the outcome a capture
 * echoes back is the caller's to state (D12). Everything after that is the browser.
 */
const api = process.env.API_URL ?? 'http://localhost:5082'

async function recordNeedingReview(request: APIRequestContext, merchant: string, amount: number) {
  const captured = await request.post(`${api}/receipts/capture`, {
    multipart: {
      file: { name: 'receipt.jpg', mimeType: 'image/jpeg', buffer: readFileSync(receipt) },
    },
  })
  expect(captured.ok()).toBe(true)
  const { tempKey } = (await captured.json()) as { tempKey: string }

  const recorded = await request.post(`${api}/purchases`, {
    data: {
      occurredAt: localNow(),
      amount,
      merchant: { text: merchant },
      expenses: [{ description: 'Unchecked line', amount, quantity: 1, unitCode: 'PCS' }],
      capture: { tempKey, state: 'NeedsReview' },
    },
  })
  expect(recorded.status()).toBe(201)
}

test('a purchase needing review is found from the banner, corrected, and leaves the queue', async ({
  page,
  request,
}) => {
  const merchant = `E2E Review ${Date.now()}`
  await recordNeedingReview(request, merchant, uniqueAmount())

  await page.goto('/')
  await page.getByRole('link', { name: /needs? review/ }).click()
  await expect(page).toHaveURL(/\/review$/)

  await page.getByRole('link', { name: new RegExp(merchant) }).click()
  await expect(page.getByTestId('needs-review')).toBeVisible()
  await expect(page.getByRole('img', { name: 'Receipt' })).toBeVisible()

  await page.getByRole('link', { name: 'Edit' }).click()
  const line = page.getByTestId('line').first()
  await line.getByLabel('Description').fill('Checked line')
  await page.getByRole('button', { name: 'Save' }).click()

  // Back on the purchase's screen, read again from the ledger: corrected, and reviewed by saving.
  await expect(page.getByTestId('purchase-line')).toContainText('Checked line')
  await expect(page.getByTestId('reviewed')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Looks right' })).toHaveCount(0)

  await page.getByRole('button', { name: /back/i }).click()
  await expect(page).toHaveURL(/\/review$/)
  await expect(page.getByRole('link', { name: new RegExp(merchant) })).toHaveCount(0)
})

test('a purchase deleted from its screen is gone from the home list', async ({ page, request }) => {
  const merchant = `E2E Delete ${Date.now()}`
  const amount = uniqueAmount()
  await recordNeedingReview(request, merchant, amount)

  await page.goto('/')
  const row = page.getByTestId('recent').getByRole('link', { name: new RegExp(merchant) })
  await expect(row).toContainText(formatted(amount))
  await row.click()

  await page.getByRole('button', { name: 'Delete' }).click()
  const dialog = page.getByRole('alertdialog')
  await expect(dialog).toContainText('cannot be undone')
  await dialog.getByRole('button', { name: 'Delete purchase' }).click()

  await expect(page).toHaveURL(/\/$/)
  await expect(
    page.getByTestId('recent').getByRole('link', { name: new RegExp(merchant) }),
  ).toHaveCount(0)
})
