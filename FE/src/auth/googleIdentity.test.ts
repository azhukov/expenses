import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  deferredGoogleIdentity,
  GOOGLE_IDENTITY_SCRIPT,
  loadGoogleIdentity,
} from './googleIdentity'

interface Notification {
  isNotDisplayed?: () => boolean
  isSkippedMoment?: () => boolean
  isDismissedMoment?: () => boolean
}

function fakeAccountsId() {
  return {
    initialize: vi.fn(),
    prompt: vi.fn<(listener?: (notification: Notification) => void) => void>(),
    cancel: vi.fn(),
    renderButton: vi.fn(),
    disableAutoSelect: vi.fn(),
  }
}

function scripts() {
  return [...document.querySelectorAll('script')].filter(
    script => script.src === GOOGLE_IDENTITY_SCRIPT,
  )
}

async function loaded() {
  const id = fakeAccountsId()
  const loading = loadGoogleIdentity()
  window.google = { accounts: { id } }
  scripts()[0].dispatchEvent(new Event('load'))

  return { id, google: await loading }
}

afterEach(() => {
  scripts().forEach(script => script.remove())
  delete window.google
})

describe("Loading Google's library", () => {
  it('adds the library once and adapts it when it has loaded', async () => {
    const { id, google } = await loaded()
    const onCredential = vi.fn()

    google.initialize('client.apps.googleusercontent.com', onCredential)

    expect(scripts()).toHaveLength(1)
    expect(id.initialize).toHaveBeenCalledWith(
      expect.objectContaining({
        client_id: 'client.apps.googleusercontent.com',
        auto_select: true,
      }),
    )

    const { callback } = id.initialize.mock.calls[0][0] as {
      callback: (response: { credential: string }) => void
    }
    callback({ credential: 'token' })
    expect(onCredential).toHaveBeenCalledWith('token')
  })

  it('reports a prompt Google skipped or was not allowed to show', async () => {
    const { id, google } = await loaded()

    for (const notification of [
      { isSkippedMoment: () => true },
      { isNotDisplayed: () => true },
      { isDismissedMoment: () => true },
    ]) {
      const onSkipped = vi.fn()
      id.prompt.mockImplementationOnce(listener => listener?.(notification))

      google.prompt(onSkipped)

      expect(onSkipped).toHaveBeenCalled()
    }
  })

  it('fails when the library cannot be loaded', async () => {
    const loading = loadGoogleIdentity()
    scripts()[0].dispatchEvent(new Event('error'))

    await expect(loading).rejects.toThrow(/sign-in/i)
  })
})

describe('Using Google before its library has loaded', () => {
  function fakeIdentity() {
    return {
      initialize: vi.fn(),
      prompt: vi.fn(),
      cancel: vi.fn(),
      renderButton: vi.fn(),
      disableAutoSelect: vi.fn(),
    }
  }

  it('holds calls until the library arrives, then makes them in order', async () => {
    const real = fakeIdentity()
    let arrive!: (identity: typeof real) => void
    const google = deferredGoogleIdentity(new Promise(resolve => (arrive = resolve)))
    const onCredential = vi.fn()
    const slot = document.createElement('div')

    google.initialize('client', onCredential)
    google.renderButton(slot)
    expect(real.initialize).not.toHaveBeenCalled()

    arrive(real)
    await Promise.resolve()
    await Promise.resolve()

    expect(real.initialize).toHaveBeenCalledWith('client', onCredential)
    expect(real.renderButton).toHaveBeenCalledWith(slot)
  })

  it('treats a prompt as skipped when the library never arrives', async () => {
    const google = deferredGoogleIdentity(Promise.reject(new Error('blocked')))
    const onSkipped = vi.fn()

    google.prompt(onSkipped)
    await vi.waitFor(() => expect(onSkipped).toHaveBeenCalled())
  })
})
