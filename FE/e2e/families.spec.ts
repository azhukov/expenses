import { expect, type Page, test } from '@playwright/test'

import { aimedAt, confirmByHand, formatted, payloadFor, receipt, uniqueAmount } from './steps.js'

/**
 * add-families, end to end: an administrator creates a family, joins it, sees its total on the home
 * screen, and cannot record one receipt twice. The stack runs without Google sign-in (Development),
 * so there is only the one signed-in user; what a second member sees and may do is covered by the
 * API's own tests, which can sign in as several people.
 */
// The receipt's code is read from a camera, as in fiscal-capture.spec.ts.
test.use({
  permissions: ['camera'],
  launchOptions: { args: ['--use-fake-device-for-media-stream', '--use-fake-ui-for-media-stream'] },
})

/** Scans the code, which the stub portal has no invoice for, and photographs the receipt instead. */
async function captureReceipt(page: Page) {
  await page.goto('/')
  await page.getByRole('link', { name: 'Capture a receipt' }).click()
  await expect(page.getByText(/no record of this invoice/i)).toBeVisible({ timeout: 20_000 })
  await page.getByLabel('Photograph the receipt').setInputFiles(receipt)
}

test('a family shares a total and records one receipt once', async ({ page }) => {
  // Unique to the run, so that a stack kept from an earlier one does not already know them.
  const family = `Home ${Date.now()}`
  const amount = uniqueAmount()
  await aimedAt(page, payloadFor(`E2EFAMILY${Date.now()}`))

  await page.goto('/settings/users')
  await page.getByLabel('New family').fill(family)
  await page.getByRole('button', { name: 'Create family' }).click()
  const listed = page.getByRole('listitem', { name: family })
  await expect(listed).toContainText('No members')

  // Scoped to the row marked as the reader's own, which may join a family like any other.
  const own = page.getByRole('listitem').filter({ hasText: 'You' })
  await own.getByLabel('Family').selectOption({ label: family })
  const confirmation = page.getByRole('alertdialog')
  await expect(confirmation).toContainText('past ones included')
  await confirmation.getByRole('button', { name: 'Put in family' }).click()
  await expect(listed).toContainText('1 member')

  await captureReceipt(page)
  const merchant = `E2E Family ${Date.now()}`
  await confirmByHand(page, merchant, amount)

  const header = page.getByTestId('month-header')
  await expect(header).toContainText(family)
  await expect(header).toContainText('Your share')
  await expect(header.getByText(/€/)).toHaveCount(2)

  // The same receipt again. The code is exact on both sides, so there is nothing to override.
  await captureReceipt(page)
  const blocked = page.getByTestId('already-recorded')
  await expect(blocked).toContainText('already recorded this receipt', { timeout: 45_000 })
  await expect(blocked).toContainText(formatted(amount))
  await expect(page.getByRole('button', { name: 'Confirm' })).toBeDisabled()

  await blocked.getByRole('link', { name: 'Open that purchase' }).click()
  await expect(page).toHaveURL(/\/purchases\/\d+$/)
  await expect(page.getByRole('heading', { name: merchant })).toBeVisible()

  // Left as it was found: leaving asks nothing, and the family can go once it is empty.
  await page.goto('/settings/users')
  await own.getByLabel('Family').selectOption({ label: 'No family' })
  await listed.getByRole('button', { name: /^delete/i }).click()
  await expect(listed).toHaveCount(0)
})
