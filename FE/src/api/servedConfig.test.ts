import { describe, expect, it } from 'vitest'

import { servedConfig, SIGN_IN_CLIENT_SETTING } from './servedConfig'

function settings(values: Record<string, string | undefined>) {
  return (key: string) => values[key]
}

describe('The client ID is served with the ledger address', () => {
  it('carries the client ID alongside the ledger address', () => {
    const config = servedConfig(
      settings({
        API_URL: 'http://ledger.test:9000/',
        GOOGLE_CLIENT_ID: 'abc.apps.googleusercontent.com',
      }),
    )

    expect(config).toEqual({
      apiUrl: 'http://ledger.test:9000',
      googleClientId: 'abc.apps.googleusercontent.com',
    })
  })

  it('reads the client ID from the setting the README names', () => {
    expect(SIGN_IN_CLIENT_SETTING).toBe('GOOGLE_CLIENT_ID')
  })
})

describe('No client ID means no sign-in', () => {
  it.each([undefined, '', '   '])('serves no client ID when the setting is %j', value => {
    const config = servedConfig(
      settings({ API_URL: 'http://ledger.test:9000', GOOGLE_CLIENT_ID: value }),
    )

    expect(config).toEqual({ apiUrl: 'http://ledger.test:9000' })
  })

  it('still refuses a missing ledger address', () => {
    expect(() => servedConfig(settings({ GOOGLE_CLIENT_ID: 'abc' }))).toThrow(/API_URL/)
  })
})
