import { expect, test, type APIRequestContext } from '@playwright/test'

/**
 * add-users, end to end: a key generated on the settings screen is the one the MCP host accepts.
 * The stack runs without Google sign-in (Development), so the client acts as the first
 * administrator, and so does the key it generates.
 */
const mcpUrl = process.env.MCP_URL ?? 'http://localhost:5083/'

const accept = 'application/json, text/event-stream'

/** A streamable-HTTP answer is either JSON or one server-sent event carrying it. */
async function payloadOf(response: Awaited<ReturnType<APIRequestContext['post']>>) {
  const body = await response.text()
  const data = body.split('\n').find(line => line.startsWith('data:'))

  return JSON.parse(data ? data.slice('data:'.length) : body) as {
    result?: { content?: { text: string }[]; isError?: boolean }
  }
}

test('a key generated on the settings screen is accepted by the MCP host', async ({
  page,
  request,
}) => {
  await page.goto('/settings')

  const panel = page.getByRole('region', { name: 'MCP key' })
  await panel.getByRole('button', { name: /generate a key|regenerate/i }).click()

  // A key already held from an earlier run asks first.
  const confirm = page.getByRole('button', { name: 'Regenerate key' })
  if (await confirm.isVisible()) {
    await confirm.click()
  }

  const key = (await panel.locator('code').textContent())?.trim() ?? ''
  expect(key).toMatch(/^exk_[A-Za-z0-9_-]{43}$/)

  const refused = await request.post(mcpUrl, {
    headers: { accept },
    data: { jsonrpc: '2.0', id: 1, method: 'tools/list' },
  })
  expect(refused.status()).toBe(401)

  const headers = { accept, authorization: `Bearer ${key}` }
  const initialized = await request.post(mcpUrl, {
    headers,
    data: {
      jsonrpc: '2.0',
      id: 1,
      method: 'initialize',
      params: {
        protocolVersion: '2025-06-18',
        capabilities: {},
        clientInfo: { name: 'e2e', version: '1.0' },
      },
    },
  })
  expect(initialized.ok()).toBe(true)

  const session = initialized.headers()['mcp-session-id']
  const sessionHeaders = session ? { ...headers, 'mcp-session-id': session } : headers

  await request.post(mcpUrl, {
    headers: sessionHeaders,
    data: { jsonrpc: '2.0', method: 'notifications/initialized' },
  })

  const counted = await request.post(mcpUrl, {
    headers: sessionHeaders,
    data: {
      jsonrpc: '2.0',
      id: 2,
      method: 'tools/call',
      params: { name: 'count_purchases', arguments: {} },
    },
  })
  expect(counted.ok()).toBe(true)

  const result = (await payloadOf(counted)).result
  expect(result?.isError ?? false).toBe(false)
  expect(JSON.parse(result?.content?.[0]?.text ?? '{}')).toHaveProperty('count')
})
