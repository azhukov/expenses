import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { LedgerError, NOT_ADMINISTRATOR } from '../api/client'
import { invitationLink, invitationText } from '../api/invitation'
import type { FamilyView, UserView } from '../api/types'

import { routes } from './routes'

/**
 * Scenarios from browser-client (add-users-screen). The ledger calls are mocked at the call, so the
 * screen's own reading, refetching and reporting are what is specified here.
 */
vi.mock('../api/reads', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/reads')>()),
  readMyAccount: vi.fn(),
  listUsers: vi.fn(),
  listFamilies: vi.fn(),
}))
vi.mock('../api/writes', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/writes')>()),
  addUser: vi.fn(),
  setAdministrator: vi.fn(),
  deleteUser: vi.fn(),
  createFamily: vi.fn(),
  renameFamily: vi.fn(),
  deleteFamily: vi.fn(),
  setFamily: vi.fn(),
}))

const { readMyAccount, listUsers, listFamilies } = await import('../api/reads')
const {
  addUser,
  setAdministrator,
  deleteUser,
  createFamily,
  renameFamily,
  deleteFamily,
  setFamily,
} = await import('../api/writes')

const account = vi.mocked(readMyAccount)
const list = vi.mocked(listUsers)
const add = vi.mocked(addUser)
const setAdmin = vi.mocked(setAdministrator)
const remove = vi.mocked(deleteUser)

function user(id: number, email: string, isAdmin = false): UserView {
  return { id, email, isAdmin, hasMcpKey: false, family: null }
}

const owner = user(1, 'owner@example.com', true)
const friend = user(2, 'friend@example.com')

const unreachable = new LedgerError('The ledger could not be reached.')

function signedInAs({ email, isAdmin }: UserView) {
  account.mockResolvedValue({ email, isAdmin, hasMcpKey: false, family: null })
}

function renderUsers() {
  const router = createMemoryRouter(routes, { initialEntries: ['/settings/users'] })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )

  return router
}

/** One user's row, found by the address it is headed with. */
function rowOf(email: string) {
  return screen.findByRole('listitem', { name: email })
}

beforeEach(() => {
  signedInAs(owner)
  list.mockResolvedValue([owner, friend])
  vi.mocked(listFamilies).mockResolvedValue([])
})

afterEach(() => {
  vi.resetAllMocks()
})

describe('Administrators reach a users screen from settings', () => {
  it('Another user opens its address', async () => {
    signedInAs(friend)
    renderUsers()

    expect(await screen.findByText(/only an administrator may manage users/i)).toBeInTheDocument()
    expect(screen.queryByRole('listitem')).not.toBeInTheDocument()
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument()
    expect(list).not.toHaveBeenCalled()
  })

  it('leads back to settings', async () => {
    renderUsers()

    expect(await screen.findByRole('link', { name: /back/i })).toHaveAttribute('href', '/settings')
  })
})

describe('The users screen lists every user', () => {
  it('Users are listed', async () => {
    renderUsers()

    const own = await rowOf('owner@example.com')
    expect(within(own).getByText('Administrator')).toBeInTheDocument()
    expect(within(own).getByText('You')).toBeInTheDocument()

    const other = await rowOf('friend@example.com')
    expect(within(other).queryByText('Administrator')).not.toBeInTheDocument()
    expect(within(other).queryByText('You')).not.toBeInTheDocument()
  })

  it('The users cannot be read', async () => {
    list.mockRejectedValueOnce(unreachable)
    renderUsers()

    expect(await screen.findByRole('alert')).toHaveTextContent(/could not be reached/i)

    await userEvent.click(screen.getByRole('button', { name: /try again/i }))

    expect(await rowOf('friend@example.com')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('reports an account that cannot be read, and tries that again too', async () => {
    account.mockRejectedValueOnce(unreachable)
    renderUsers()

    expect(await screen.findByRole('alert')).toHaveTextContent(/could not be reached/i)

    await userEvent.click(screen.getByRole('button', { name: /try again/i }))

    expect(await rowOf('friend@example.com')).toBeInTheDocument()
  })
})

describe('An administrator adds a user by email address', () => {
  async function submit(email: string) {
    await userEvent.type(await screen.findByLabelText(/email address/i), email)
    await userEvent.click(screen.getByRole('button', { name: /add user/i }))
  }

  it('Adding a user', async () => {
    list.mockResolvedValueOnce([owner])
    add.mockResolvedValue(friend)
    renderUsers()

    await submit('friend@example.com')

    expect(add).toHaveBeenCalledWith('friend@example.com')
    expect(await rowOf('friend@example.com')).toBeInTheDocument()
    const notice = screen.getByRole('status')
    expect(notice).toHaveTextContent('friend@example.com can now sign in')
    expect(within(notice).getByRole('link', { name: /send invitation/i })).toHaveAttribute(
      'href',
      invitationLink('friend@example.com', window.location.origin),
    )
    expect(screen.getByLabelText(/email address/i)).toHaveValue('')
  })

  it('Adding someone who is already a user', async () => {
    add.mockRejectedValue(
      new LedgerError('friend@example.com is already a user.', {
        code: 'user.exists',
        status: 409,
      }),
    )
    renderUsers()

    await submit('friend@example.com')

    const field = screen.getByLabelText(/email address/i)
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'friend@example.com is already a user.',
    )
    expect(field).toHaveAccessibleDescription('friend@example.com is already a user.')
    expect(field).toHaveValue('friend@example.com')
  })

  it('An empty address sends nothing', async () => {
    renderUsers()

    await submit('   ')

    expect(add).not.toHaveBeenCalled()
  })
})

describe("An invitation is sent from the administrator's own mail app", () => {
  it('Inviting someone added earlier, by a link that sends nothing to the ledger', async () => {
    renderUsers()

    const row = await rowOf('friend@example.com')

    expect(within(row).getByRole('link', { name: /send invitation/i })).toHaveAttribute(
      'href',
      invitationLink('friend@example.com', window.location.origin),
    )
    expect(add).not.toHaveBeenCalled()
  })

  it('offers no invitation on the reader’s own row', async () => {
    renderUsers()

    await within(await rowOf('friend@example.com')).findByRole('link', { name: /invitation/i })
    const own = await rowOf('owner@example.com')

    expect(within(own).queryByRole('link')).not.toBeInTheDocument()
    expect(within(own).queryByRole('button', { name: /invitation/i })).not.toBeInTheDocument()
  })
})

describe('An invitation can be copied', () => {
  const text = invitationText('friend@example.com', window.location.origin)

  it('Copying an invitation', async () => {
    const pointer = userEvent.setup()
    renderUsers()
    const row = await rowOf('friend@example.com')

    await pointer.click(within(row).getByRole('button', { name: /copy invitation/i }))

    expect(await within(row).findByRole('button', { name: /copied/i })).toBeInTheDocument()
    expect(await navigator.clipboard.readText()).toBe(text)
  })

  it.each([
    ['refuses', { writeText: () => Promise.reject(new Error('denied')) }],
    // What a page served over plain http, such as the LAN client, is given.
    ['is missing', undefined],
  ])('The clipboard is unavailable: it %s', async (_, clipboard) => {
    const pointer = userEvent.setup()
    renderUsers()
    const row = await rowOf('friend@example.com')
    const original = Object.getOwnPropertyDescriptor(navigator, 'clipboard')
    Object.defineProperty(navigator, 'clipboard', { value: clipboard, configurable: true })

    try {
      await pointer.click(within(row).getByRole('button', { name: /copy invitation/i }))

      expect(await within(row).findByRole('alert')).toHaveTextContent(/could not be copied/i)
      await waitFor(() =>
        expect(within(row).getByRole('textbox', { name: /invitation/i })).toHaveValue(text),
      )
    } finally {
      if (original) {
        Object.defineProperty(navigator, 'clipboard', original)
      } else {
        Reflect.deleteProperty(navigator, 'clipboard')
      }
    }
  })
})

describe('An administrator grants and revokes administrator', () => {
  const promoted = { ...friend, isAdmin: true }

  it('Granting administrator', async () => {
    setAdmin.mockResolvedValue(promoted)
    renderUsers()
    const row = await rowOf('friend@example.com')

    list.mockResolvedValue([owner, promoted])
    await userEvent.click(within(row).getByRole('button', { name: /make administrator/i }))

    expect(setAdmin).toHaveBeenCalledWith(2, true)
    expect(await within(row).findByText('Administrator')).toBeInTheDocument()
  })

  it('Revoking administrator', async () => {
    list.mockResolvedValue([owner, promoted])
    setAdmin.mockResolvedValue(friend)
    renderUsers()
    const row = await rowOf('friend@example.com')

    list.mockResolvedValue([owner, friend])
    await userEvent.click(within(row).getByRole('button', { name: /remove administrator/i }))

    expect(setAdmin).toHaveBeenCalledWith(2, false)
    await waitFor(() => expect(within(row).queryByText('Administrator')).not.toBeInTheDocument())
  })

  it('A change that fails', async () => {
    setAdmin.mockRejectedValue(unreachable)
    renderUsers()
    const row = await rowOf('friend@example.com')

    await userEvent.click(within(row).getByRole('button', { name: /make administrator/i }))

    expect(await within(row).findByRole('alert')).toHaveTextContent(/could not be reached/i)
    expect(within(row).queryByText('Administrator')).not.toBeInTheDocument()
  })
})

describe('A user is deleted after confirmation', () => {
  async function askToDelete() {
    const row = await rowOf('friend@example.com')
    await userEvent.click(within(row).getByRole('button', { name: /delete/i }))

    return screen.getByRole('alertdialog')
  }

  it('Deleting a user', async () => {
    remove.mockResolvedValue()
    renderUsers()
    const dialog = await askToDelete()
    expect(dialog).toHaveTextContent('friend@example.com')
    expect(remove).not.toHaveBeenCalled()

    list.mockResolvedValue([owner])
    await userEvent.click(within(dialog).getByRole('button', { name: /delete user/i }))

    expect(remove).toHaveBeenCalledWith(2)
    await waitFor(() =>
      expect(
        screen.queryByRole('listitem', { name: 'friend@example.com' }),
      ).not.toBeInTheDocument(),
    )
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })

  it('Cancelling a deletion', async () => {
    renderUsers()
    const dialog = await askToDelete()
    const cancel = within(dialog).getByRole('button', { name: /cancel/i })
    expect(cancel).toHaveFocus()

    await userEvent.click(cancel)

    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(remove).not.toHaveBeenCalled()
    expect(await rowOf('friend@example.com')).toBeInTheDocument()
  })

  it('The user owns purchases', async () => {
    remove.mockRejectedValue(
      new LedgerError('friend@example.com owns 3 purchases, so cannot be deleted.', {
        code: 'user.owns_purchases',
        status: 409,
      }),
    )
    renderUsers()
    const dialog = await askToDelete()

    await userEvent.click(within(dialog).getByRole('button', { name: /delete user/i }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('owns 3 purchases')
    expect(await rowOf('friend@example.com')).toBeInTheDocument()
  })
})

describe('Administrators cannot remove themselves on the users screen', () => {
  it("One's own row", async () => {
    list.mockResolvedValue([owner, { ...friend, isAdmin: true }])
    renderUsers()

    const other = await rowOf('friend@example.com')
    expect(within(other).getByRole('button', { name: /remove administrator/i })).toBeInTheDocument()
    expect(within(other).getByRole('button', { name: /delete/i })).toBeInTheDocument()

    expect(within(await rowOf('owner@example.com')).queryByRole('button')).not.toBeInTheDocument()
  })
})

describe('Losing administrator does not end sign-in', () => {
  const refused = new LedgerError('Only an administrator may manage users.', {
    code: NOT_ADMINISTRATOR,
    status: 403,
  })

  async function expectNoLongerManaging() {
    await waitFor(() => expect(screen.queryByRole('listitem')).not.toBeInTheDocument())
    expect(await screen.findByText(/only an administrator may manage users/i)).toBeInTheDocument()
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument()
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  }

  it.each([
    [
      'adding a user',
      async () => {
        add.mockRejectedValue(refused)
        await userEvent.type(screen.getByLabelText(/email address/i), 'new@example.com')
        await userEvent.click(screen.getByRole('button', { name: /add user/i }))
      },
    ],
    [
      'changing a role',
      async () => {
        setAdmin.mockRejectedValue(refused)
        await userEvent.click(screen.getByRole('button', { name: /make administrator/i }))
      },
    ],
    [
      'deleting a user',
      async () => {
        remove.mockRejectedValue(refused)
        await userEvent.click(screen.getByRole('button', { name: /delete/i }))
        await userEvent.click(screen.getByRole('button', { name: /delete user/i }))
      },
    ],
  ])('Demoted while the users screen is open, then %s', async (_, act) => {
    renderUsers()
    await rowOf('friend@example.com')

    signedInAs({ ...owner, isAdmin: false })
    list.mockRejectedValue(refused)
    await act()

    await expectNoLongerManaging()
  })

  it('Demoted just before the users are read', async () => {
    list.mockImplementation(() => {
      signedInAs({ ...owner, isAdmin: false })

      return Promise.reject(refused)
    })
    renderUsers()

    await expectNoLongerManaging()
    expect(screen.queryByRole('button', { name: /try again/i })).not.toBeInTheDocument()
  })
})

/** browser-client, "Administrators manage families on the users screen" (add-families). */
describe('Administrators manage families on the users screen', () => {
  const home: FamilyView = { id: 1, name: 'Home', memberCount: 2 }
  const parents: FamilyView = { id: 2, name: 'Parents', memberCount: 0 }

  const nameInUse = new LedgerError('There is already a family called Home.', {
    code: 'family.exists',
    status: 409,
  })

  function givenFamilies(...families: FamilyView[]) {
    vi.mocked(listFamilies).mockResolvedValue(families)
  }

  function familyOf(row: HTMLElement) {
    return within(row).getByRole('combobox', { name: /family/i })
  }

  it('Creating a family', async () => {
    vi.mocked(createFamily).mockResolvedValue({ ...home, memberCount: 0 })
    renderUsers()

    await userEvent.type(await screen.findByLabelText(/new family/i), 'Home')
    givenFamilies({ ...home, memberCount: 0 })
    await userEvent.click(screen.getByRole('button', { name: /create family/i }))

    expect(createFamily).toHaveBeenCalledWith('Home')
    expect(await screen.findByRole('listitem', { name: 'Home' })).toBeInTheDocument()
    for (const email of ['owner@example.com', 'friend@example.com']) {
      expect(
        within(familyOf(await rowOf(email))).getByRole('option', { name: 'Home' }),
      ).toBeInTheDocument()
    }
    expect(screen.getByLabelText(/new family/i)).toHaveValue('')
  })

  it('Renaming a family', async () => {
    const misspelt = { ...home, name: 'Hmoe' }
    givenFamilies(misspelt)
    list.mockResolvedValue([owner, { ...friend, family: { id: 1, name: 'Hmoe' } }])
    vi.mocked(renameFamily).mockResolvedValue(home)
    renderUsers()

    const listed = await screen.findByRole('listitem', { name: 'Hmoe' })
    await userEvent.click(within(listed).getByRole('button', { name: /rename/i }))
    const field = within(listed).getByRole('textbox')
    expect(field).toHaveValue('Hmoe')
    await userEvent.clear(field)
    await userEvent.type(field, 'Home')
    givenFamilies(home)
    list.mockResolvedValue([owner, { ...friend, family: { id: 1, name: 'Home' } }])
    await userEvent.click(within(listed).getByRole('button', { name: /save/i }))

    expect(renameFamily).toHaveBeenCalledWith(1, 'Home')
    expect(await screen.findByRole('listitem', { name: 'Home' })).toBeInTheDocument()
    expect(familyOf(await rowOf('friend@example.com'))).toHaveDisplayValue('Home')
  })

  it('Only an empty family can be deleted', async () => {
    givenFamilies(home, parents)
    vi.mocked(deleteFamily).mockResolvedValue()
    renderUsers()

    const full = await screen.findByRole('listitem', { name: 'Home' })
    const empty = await screen.findByRole('listitem', { name: 'Parents' })
    expect(full).toHaveTextContent('2 members')
    expect(within(full).queryByRole('button', { name: /delete/i })).not.toBeInTheDocument()

    givenFamilies(home)
    await userEvent.click(within(empty).getByRole('button', { name: /delete/i }))

    expect(deleteFamily).toHaveBeenCalledWith(2)
    await waitFor(() =>
      expect(screen.queryByRole('listitem', { name: 'Parents' })).not.toBeInTheDocument(),
    )
  })

  it('A rejected name, creating', async () => {
    vi.mocked(createFamily).mockRejectedValue(nameInUse)
    renderUsers()

    const field = await screen.findByLabelText(/new family/i)
    await userEvent.type(field, 'home')
    await userEvent.click(screen.getByRole('button', { name: /create family/i }))

    expect(await screen.findByRole('alert')).toHaveTextContent('already a family called Home')
    expect(field).toHaveAccessibleDescription('There is already a family called Home.')
    expect(field).toHaveValue('home')
  })

  it('A rejected name, renaming', async () => {
    givenFamilies(home, parents)
    vi.mocked(renameFamily).mockRejectedValue(nameInUse)
    renderUsers()

    const listed = await screen.findByRole('listitem', { name: 'Parents' })
    await userEvent.click(within(listed).getByRole('button', { name: /rename/i }))
    const field = within(listed).getByRole('textbox')
    await userEvent.clear(field)
    await userEvent.type(field, 'Home')
    await userEvent.click(within(listed).getByRole('button', { name: /save/i }))

    expect(await within(listed).findByRole('alert')).toHaveTextContent('already a family')
    expect(field).toHaveValue('Home')
  })

  async function choose(email: string, family: string) {
    givenFamilies(home)
    renderUsers()
    const row = await rowOf(email)
    await within(row).findByRole('option', { name: 'Home' })
    await userEvent.selectOptions(familyOf(row), family)

    return row
  }

  it('Confirming', async () => {
    vi.mocked(setFamily).mockResolvedValue({ ...friend, family: { id: 1, name: 'Home' } })
    const row = await choose('friend@example.com', 'Home')

    const dialog = screen.getByRole('alertdialog')
    expect(dialog).toHaveTextContent('friend@example.com')
    expect(dialog).toHaveTextContent('Home')
    expect(dialog).toHaveTextContent(/all of each other’s purchases, past ones included/i)
    expect(setFamily).not.toHaveBeenCalled()

    list.mockResolvedValue([owner, { ...friend, family: { id: 1, name: 'Home' } }])
    await userEvent.click(within(dialog).getByRole('button', { name: /put in family/i }))

    expect(setFamily).toHaveBeenCalledWith(2, 1)
    await waitFor(() => expect(familyOf(row)).toHaveDisplayValue('Home'))
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })

  it('Cancelling', async () => {
    const row = await choose('friend@example.com', 'Home')

    await userEvent.click(screen.getByRole('button', { name: /cancel/i }))

    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(setFamily).not.toHaveBeenCalled()
    expect(familyOf(row)).toHaveDisplayValue('No family')
  })

  it('One’s own row can be put in a family too', async () => {
    vi.mocked(setFamily).mockResolvedValue({ ...owner, family: { id: 1, name: 'Home' } })
    await choose('owner@example.com', 'Home')

    await userEvent.click(screen.getByRole('button', { name: /put in family/i }))

    expect(setFamily).toHaveBeenCalledWith(1, 1)
  })

  it('clears a family without asking, and reports a change that fails beside it', async () => {
    list.mockResolvedValue([owner, { ...friend, family: { id: 1, name: 'Home' } }])
    vi.mocked(setFamily).mockRejectedValue(unreachable)
    const row = await choose('friend@example.com', 'No family')

    expect(setFamily).toHaveBeenCalledWith(2, null)
    expect(await within(row).findByRole('alert')).toHaveTextContent(/could not be reached/i)
    expect(familyOf(row)).toHaveDisplayValue('Home')
  })

  it('families that cannot be read leave the users as they are', async () => {
    list.mockResolvedValue([owner, { ...friend, family: { id: 1, name: 'Home' } }])
    vi.mocked(listFamilies).mockRejectedValueOnce(unreachable)
    renderUsers()

    expect(await screen.findByRole('alert')).toHaveTextContent(/could not be reached/i)
    expect(familyOf(await rowOf('friend@example.com'))).toHaveDisplayValue('Home')

    givenFamilies(home)
    await userEvent.click(screen.getByRole('button', { name: /try again/i }))

    expect(await screen.findByRole('listitem', { name: 'Home' })).toBeInTheDocument()
  })
})
