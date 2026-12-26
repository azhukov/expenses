import { useQueryClient } from '@tanstack/react-query'
import { useId, useState } from 'react'

import { LedgerError } from '../api/client'
import { refreshAfterFamilyChange, useLostAdministrator } from '../api/queries'
import type { FamilyView } from '../api/types'
import { createFamily, deleteFamily, renameFamily } from '../api/writes'
import { FamilyNameForm } from './FamilyNameForm'

import styles from './FamiliesPanel.module.css'

interface Props {
  /** The families once read. */
  families: FamilyView[] | undefined
  /** Why they could not be read, in the ledger's words, or null. */
  failure: string | null
  onRetry: () => void
}

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

function membersOf(count: number): string {
  switch (count) {
    case 0:
      return 'No members'
    case 1:
      return '1 member'
    default:
      return `${count} members`
  }
}

/**
 * The families users can be put in (add-families). Failing to read them is reported here and leaves
 * the users as they are.
 */
export function FamiliesPanel({ families, failure, onRetry }: Props) {
  const client = useQueryClient()
  const headingId = useId()

  async function create(name: string) {
    await createFamily(name)
    await refreshAfterFamilyChange(client)
  }

  return (
    <section className={styles.panel} aria-labelledby={headingId}>
      <h2 id={headingId} className={styles.title}>
        Families
      </h2>
      <p className={styles.note}>
        Members of a family share a monthly total and see each other’s purchases.
      </p>

      {failure === null ? null : (
        <div className={styles.failed}>
          <p role="alert" className={styles.failure}>
            {failure}
          </p>
          <button type="button" className={styles.action} onClick={onRetry}>
            Try again
          </button>
        </div>
      )}

      {families && families.length > 0 ? (
        <ul className={styles.families}>
          {families.map(family => (
            <FamilyRow key={family.id} family={family} />
          ))}
        </ul>
      ) : null}

      <FamilyNameForm label="New family" submitLabel="Create family" onSubmit={create} />
    </section>
  )
}

/** One family. Deleting is offered only once it is empty, as the ledger would refuse it before. */
function FamilyRow({ family }: { family: FamilyView }) {
  const client = useQueryClient()
  const nameId = useId()
  const [isRenaming, setIsRenaming] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const [isDeleting, setIsDeleting] = useState(false)
  const lostAdministrator = useLostAdministrator()

  async function rename(name: string) {
    await renameFamily(family.id, name)
    await refreshAfterFamilyChange(client)
    setIsRenaming(false)
  }

  async function remove() {
    setFailure(null)
    setIsDeleting(true)

    try {
      await deleteFamily(family.id)
      await refreshAfterFamilyChange(client)
    } catch (error) {
      if (!lostAdministrator(error)) {
        setFailure(messageOf(error))
      }
    } finally {
      setIsDeleting(false)
    }
  }

  return (
    <li className={styles.family} aria-labelledby={nameId}>
      <div className={styles.identity}>
        <h3 id={nameId} className={styles.name}>
          {family.name}
        </h3>
        <span className={styles.note}>{membersOf(family.memberCount)}</span>
      </div>

      {isRenaming ? (
        <FamilyNameForm
          label="New name"
          submitLabel="Save"
          initial={family.name}
          onSubmit={rename}
          onCancel={() => setIsRenaming(false)}
        />
      ) : (
        <div className={styles.actions}>
          <button
            type="button"
            className={styles.action}
            aria-label={`Rename ${family.name}`}
            onClick={() => setIsRenaming(true)}
          >
            Rename
          </button>
          {family.memberCount === 0 ? (
            <button
              type="button"
              className={styles.delete}
              aria-label={`Delete ${family.name}`}
              disabled={isDeleting}
              onClick={() => void remove()}
            >
              Delete
            </button>
          ) : null}
        </div>
      )}

      {failure === null ? null : (
        <p role="alert" className={styles.failure}>
          {failure}
        </p>
      )}
    </li>
  )
}
