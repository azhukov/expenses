import { expect, test } from '@playwright/test'

/**
 * add-users-screen, end to end: an administrator admits someone, has an invitation for them, changes
 * their role and deletes them, against the real ledger. The stack runs without Google sign-in
 * (Development), so the client acts as the first administrator.
 */
test('an administrator adds, invites, promotes and deletes a user', async ({ page, baseURL }) => {
  // Unique to the run, so that a stack kept from an earlier one does not already know them.
  const email = `friend-${Date.now()}@example.com`

  await page.goto('/settings')
  await page.getByRole('link', { name: 'Manage users' }).click()
  await expect(page).toHaveURL(/\/settings\/users$/)

  const own = page.getByRole('listitem').filter({ hasText: 'You' })
  await expect(own.getByText('Administrator')).toBeVisible()
  await expect(own.getByRole('button')).toHaveCount(0)

  await page.getByLabel(/email address/i).fill(email)
  await page.getByRole('button', { name: 'Add user' }).click()
  await expect(page.getByRole('status')).toContainText(`${email} can now sign in`)

  const row = page.getByRole('listitem', { name: email })
  const invitation = await row.getByRole('link', { name: /send invitation/i }).getAttribute('href')
  expect(invitation?.startsWith(`mailto:${encodeURIComponent(email)}?`)).toBe(true)
  expect(decodeURIComponent(invitation ?? '')).toContain(new URL(baseURL ?? '').origin)

  // The ledger's own refusal reaches the field.
  await page.getByLabel(/email address/i).fill(email)
  await page.getByRole('button', { name: 'Add user' }).click()
  await expect(page.getByRole('alert')).toContainText('already a user')

  await row.getByRole('button', { name: /make administrator/i }).click()
  await expect(row.getByText('Administrator', { exact: true })).toBeVisible()
  await row.getByRole('button', { name: /remove administrator/i }).click()
  await expect(row.getByText('Administrator', { exact: true })).toHaveCount(0)

  await row.getByRole('button', { name: /^delete/i }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete user' }).click()
  await expect(row).toHaveCount(0)

  await page.reload()
  await expect(own).toBeVisible()
  await expect(row).toHaveCount(0)
})
