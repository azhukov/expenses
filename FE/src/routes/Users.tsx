import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useId, useState, type FormEvent } from 'react'
import { Link } from 'react-router'

import { LedgerError, NOT_ADMINISTRATOR } from '../api/client'
import {
  queryKeys,
  refreshAfterFamilyChange,
  useFamilies,
  useLostAdministrator,
  useMyAccount,
  useUsers,
} from '../api/queries'
import type { FamilyView, UserView } from '../api/types'
import { addUser, setAdministrator } from '../api/writes'
import { DeleteUserDialog } from '../components/DeleteUserDialog'
import { FamiliesPanel } from '../components/FamiliesPanel'
import { FamilyChoice } from '../components/FamilyChoice'
import { InvitationActions } from '../components/InvitationActions'

import styles from './Users.module.css'

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * Who may use the ledger, for administrators (add-users-screen). The account is read first and the
 * users only once it says the reader is an administrator. That spares everyone else a refused
 * request; it is the ledger, not this screen, that decides who may manage users.
 */
export function Users() {
  const account = useMyAccount()
  const isAdmin = account.data?.isAdmin ?? false
  const users = useUsers(isAdmin)
  const families = useFamilies(isAdmin)
  const lostAdministrator = useLostAdministrator()
  // A reader who has just lost administrator is told that, not offered another try.
  const isRefused = users.error instanceof LedgerError && users.error.code === NOT_ADMINISTRATOR
  const failed = account.isError ? account : isAdmin && users.isError && !isRefused ? users : null

  useEffect(() => {
    lostAdministrator(users.error)
  }, [lostAdministrator, users.error])

  useEffect(() => {
    lostAdministrator(families.error)
  }, [lostAdministrator, families.error])

  return (
    <main className={styles.page}>
      <header className={styles.header}>
        <Link to="/settings" className={styles.back}>
          ← Back
        </Link>
        <h1 className={styles.title}>Users</h1>
      </header>

      {failed ? (
        <div className={styles.failed}>
          <p role="alert" className={styles.failure}>
            {messageOf(failed.error)}
          </p>
          <button type="button" className={styles.action} onClick={() => void failed.refetch()}>
            Try again
          </button>
        </div>
      ) : null}

      {account.data && !isAdmin ? <p>Only an administrator may manage users.</p> : null}

      {account.isPending || (isAdmin && users.isPending) ? (
        <p role="status">Loading users…</p>
      ) : null}

      {account.data && isAdmin && users.data ? (
        <>
          <AddUser users={users.data} />
          <ul className={styles.users}>
            {users.data.map(user => (
              <UserRow
                key={user.id}
                user={user}
                families={families.data ?? []}
                isSelf={user.email === account.data.email}
              />
            ))}
          </ul>
          <FamiliesPanel
            families={families.data}
            failure={families.isError ? messageOf(families.error) : null}
            onRetry={() => void families.refetch()}
          />
        </>
      ) : null}
    </main>
  )
}

interface AddProps {
  users: UserView[]
}

/**
 * Admitting someone. The address is judged by the ledger alone, so a rejection is always in its words
 * and what was typed is kept. Once admitted, their invitation is offered where the eye already is.
 */
function AddUser({ users }: AddProps) {
  const client = useQueryClient()
  const fieldId = useId()
  const failureId = useId()
  const [draft, setDraft] = useState('')
  const [failure, setFailure] = useState<string | null>(null)
  const [isSaving, setIsSaving] = useState(false)
  const [addedId, setAddedId] = useState<number | null>(null)
  const lostAdministrator = useLostAdministrator()

  // Looked up rather than remembered whole, so the notice goes when the user does.
  const added = users.find(user => user.id === addedId)

  async function add(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    const email = draft.trim()

    if (email === '') {
      return
    }

    setFailure(null)
    setAddedId(null)
    setIsSaving(true)

    try {
      const user = await addUser(email)
      setAddedId(user.id)
      setDraft('')
    } catch (error) {
      if (!lostAdministrator(error)) {
        setFailure(messageOf(error))
      }

      return
    } finally {
      setIsSaving(false)
    }

    await client.invalidateQueries({ queryKey: queryKeys.users })
  }

  return (
    <>
      <form className={styles.add} onSubmit={event => void add(event)}>
        <label htmlFor={fieldId}>Email address of their Google account</label>
        <div className={styles.entry}>
          <input
            id={fieldId}
            className={styles.input}
            inputMode="email"
            autoCapitalize="none"
            autoComplete="off"
            autoCorrect="off"
            spellCheck={false}
            aria-invalid={failure !== null}
            aria-describedby={failure === null ? undefined : failureId}
            value={draft}
            onChange={event => setDraft(event.target.value)}
          />
          <button type="submit" className={styles.submit} disabled={isSaving}>
            Add user
          </button>
        </div>
        {failure === null ? null : (
          <p id={failureId} role="alert" className={styles.failure}>
            {failure}
          </p>
        )}
      </form>

      {added ? (
        <div role="status" className={styles.added}>
          <p>{added.email} can now sign in. Let them know:</p>
          <InvitationActions email={added.email} />
        </div>
      ) : null}
    </>
  )
}

interface RowProps {
  user: UserView
  families: FamilyView[]
  isSelf: boolean
}

/**
 * One user. The reader's own row has no actions but the family, which costs them nothing: any other
 * a mistaken tap there would shut them out of this
 * screen or the whole ledger, and another administrator can do it for them (add-users-screen D6).
 */
function UserRow({ user, families, isSelf }: RowProps) {
  const client = useQueryClient()
  const headingId = useId()
  const [failure, setFailure] = useState<string | null>(null)
  const [isSaving, setIsSaving] = useState(false)
  const [isDeleting, setIsDeleting] = useState(false)
  const lostAdministrator = useLostAdministrator()

  const refresh = () => client.invalidateQueries({ queryKey: queryKeys.users })

  async function changeRole() {
    setFailure(null)
    setIsSaving(true)

    try {
      await setAdministrator(user.id, !user.isAdmin)
      await refresh()
    } catch (error) {
      if (!lostAdministrator(error)) {
        setFailure(messageOf(error))
      }
    } finally {
      setIsSaving(false)
    }
  }

  const roleChange = user.isAdmin ? 'Remove administrator' : 'Make administrator'

  return (
    <li className={styles.user} aria-labelledby={headingId}>
      <div className={styles.identity}>
        <h2 id={headingId} className={styles.email}>
          {user.email}
        </h2>
        {isSelf ? <span className={styles.mark}>You</span> : null}
        {user.isAdmin ? <span className={styles.mark}>Administrator</span> : null}
      </div>

      <FamilyChoice user={user} families={families} />

      {isSelf ? null : (
        <>
          <InvitationActions email={user.email} />
          <div className={styles.actions}>
            <button
              type="button"
              className={styles.action}
              aria-label={`${roleChange}: ${user.email}`}
              disabled={isSaving}
              onClick={() => void changeRole()}
            >
              {roleChange}
            </button>
            <button
              type="button"
              className={styles.delete}
              aria-label={`Delete ${user.email}`}
              disabled={isSaving}
              onClick={() => setIsDeleting(true)}
            >
              Delete
            </button>
          </div>
        </>
      )}

      {failure === null ? null : (
        <p role="alert" className={styles.failure}>
          {failure}
        </p>
      )}

      {isDeleting ? (
        <DeleteUserDialog
          user={user}
          onClose={() => setIsDeleting(false)}
          onDeleted={() => {
            setIsDeleting(false)
            // Their family, if they had one, has a member fewer.
            void refreshAfterFamilyChange(client)
          }}
        />
      ) : null}
    </li>
  )
}
