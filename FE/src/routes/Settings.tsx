import { useQueryClient } from '@tanstack/react-query'
import { useId, useState, type FormEvent } from 'react'
import { Link } from 'react-router'

import { LedgerError } from '../api/client'
import { queryKeys, useMyAccount, useUnits } from '../api/queries'
import type { UnitView } from '../api/types'
import { addUnitAlias, removeUnitAlias } from '../api/writes'
import { useSignIn } from '../auth/useSignIn'
import { ClearLedgerDialog } from '../components/ClearLedgerDialog'
import { McpKeyPanel } from '../components/McpKeyPanel'

import styles from './Settings.module.css'

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * The settings screen: the things that are changed rarely and on purpose, kept off the home screen
 * so that it stays a launcher for capture (receipt-design-identity, D7). The unit aliases, the ledger
 * as a whole, the key an assistant uses (add-users), an administrator's way to the users, and — where the client signs in — the account
 * (add-google-sign-in).
 */
export function Settings() {
  const unitsId = useId()
  const ledgerId = useId()
  const accountId = useId()
  const mcpKeyId = useId()
  const usersId = useId()
  const { signIn, state } = useSignIn()
  const account = useMyAccount()

  return (
    <main className={styles.page}>
      <header className={styles.header}>
        <Link to="/" className={styles.back}>
          ← Back
        </Link>
        <h1 className={styles.title}>Settings</h1>
      </header>

      {/* First, so the account and sign-out are not below every unit's aliases (polish-sign-out). */}
      {signIn && state ? (
        <section className={styles.section} aria-labelledby={accountId}>
          <h2 id={accountId} className={styles.heading}>
            Account
          </h2>
          <p className={styles.account}>
            Signed in as <span className={styles.email}>{state.email}</span>
          </p>
          <button type="button" className={styles.signOut} onClick={() => signIn.signOut()}>
            Sign out
          </button>
        </section>
      ) : null}

      <section className={styles.section} aria-labelledby={mcpKeyId}>
        <h2 id={mcpKeyId} className={styles.heading}>
          MCP key
        </h2>
        <McpKeyPanel />
      </section>

      {/* A convenience, not a guard: the ledger decides who may manage users (add-users-screen). */}
      {account.data?.isAdmin ? (
        <section className={styles.section} aria-labelledby={usersId}>
          <h2 id={usersId} className={styles.heading}>
            Users
          </h2>
          <p className={styles.explanation}>
            Choose who may use the ledger. Everyone sees only their own purchases.
          </p>
          <Link to="/settings/users" className={styles.manage}>
            Manage users
          </Link>
        </section>
      ) : null}

      <section className={styles.section} aria-labelledby={unitsId}>
        <h2 id={unitsId} className={styles.heading}>
          Units
        </h2>
        <Units />
      </section>

      <section className={styles.section} aria-labelledby={ledgerId}>
        <h2 id={ledgerId} className={styles.heading}>
          Ledger
        </h2>
        <Ledger />
      </section>
    </main>
  )
}

/**
 * The unit dictionary and the spellings a receipt may print for each unit. Units themselves are
 * fixed; their aliases are what the user changes here — including undoing one a confirmation
 * taught by mistake.
 *
 * After every change the dictionary is invalidated rather than patched from the response: aliases
 * are also learned elsewhere, while confirming, and the ledger's listing is the one account of them.
 */
function Units() {
  const units = useUnits()

  return (
    <>
      {units.isError ? (
        <p role="alert" className={styles.failure}>
          {messageOf(units.error)}
        </p>
      ) : null}

      {units.isPending ? <p role="status">Loading units…</p> : null}

      {(units.data ?? []).map(unit => (
        <UnitAliases key={unit.code} unit={unit} />
      ))}
    </>
  )
}

/**
 * Clearing the whole ledger. The confirmation step is the one Home used to open, unchanged: it
 * reads the count, confirms against it, and invalidates the purchases so Home is current when the
 * user goes back. Here the screen stays put once it closes.
 */
function Ledger() {
  const [isClearing, setIsClearing] = useState(false)

  return (
    <>
      <p className={styles.explanation}>
        Delete every recorded purchase, in every month. Categories, units and merchants are kept.
      </p>
      <button type="button" className={styles.clear} onClick={() => setIsClearing(true)}>
        Clear all purchases
      </button>

      {isClearing ? <ClearLedgerDialog onClose={() => setIsClearing(false)} /> : null}
    </>
  )
}

interface Props {
  unit: UnitView
}

/**
 * One unit's aliases, with its own input and its own failure: a rejection is reported beside the
 * unit it concerns, and what the user typed is kept until the ledger accepts it.
 */
function UnitAliases({ unit }: Props) {
  const client = useQueryClient()
  const [draft, setDraft] = useState('')
  const [failure, setFailure] = useState<string | null>(null)
  const [isSaving, setIsSaving] = useState(false)

  const headingId = `unit-${unit.code}`

  async function change(action: () => Promise<unknown>): Promise<boolean> {
    setFailure(null)
    setIsSaving(true)

    try {
      await action()
    } catch (error) {
      setFailure(messageOf(error))

      return false
    } finally {
      setIsSaving(false)
    }

    await client.invalidateQueries({ queryKey: queryKeys.units })

    return true
  }

  async function add(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (draft.trim() === '') {
      return
    }

    if (await change(() => addUnitAlias(unit.code, draft))) {
      setDraft('')
    }
  }

  return (
    <section className={styles.unit} aria-labelledby={headingId}>
      <h3 id={headingId} className={styles.name}>
        {unit.name} <span className={styles.symbol}>{unit.symbol}</span>
      </h3>

      {unit.aliases.length === 0 ? (
        <p className={styles.none}>No aliases</p>
      ) : (
        <ul className={styles.aliases}>
          {unit.aliases.map(alias => (
            <li key={alias} className={styles.alias}>
              <span>{alias}</span>
              <button
                type="button"
                className={styles.remove}
                aria-label={`Remove ${alias} from ${unit.name}`}
                disabled={isSaving}
                onClick={() => void change(() => removeUnitAlias(unit.code, alias))}
              >
                ×
              </button>
            </li>
          ))}
        </ul>
      )}

      <form className={styles.add} onSubmit={event => void add(event)}>
        <input
          className={styles.input}
          aria-label={`New alias for ${unit.name}`}
          value={draft}
          onChange={event => setDraft(event.target.value)}
          autoCapitalize="none"
          autoCorrect="off"
        />
        <button type="submit" className={styles.submit} disabled={isSaving}>
          Add
        </button>
      </form>

      {failure === null ? null : (
        <p role="alert" className={styles.failure}>
          {failure}
        </p>
      )}
    </section>
  )
}
