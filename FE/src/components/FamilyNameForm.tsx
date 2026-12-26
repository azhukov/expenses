import { useId, useState, type FormEvent } from 'react'

import { LedgerError } from '../api/client'
import { useLostAdministrator } from '../api/queries'

import styles from './FamilyNameForm.module.css'

interface Props {
  label: string
  submitLabel: string
  initial?: string
  /** Sends the name. A rejection is reported here, beside the field, with what was typed kept. */
  onSubmit: (name: string) => Promise<void>
  onCancel?: () => void
}

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/** A family's name, for creating one or renaming it. The ledger alone judges it. */
export function FamilyNameForm({ label, submitLabel, initial = '', onSubmit, onCancel }: Props) {
  const fieldId = useId()
  const failureId = useId()
  const [draft, setDraft] = useState(initial)
  const [failure, setFailure] = useState<string | null>(null)
  const [isSaving, setIsSaving] = useState(false)
  const lostAdministrator = useLostAdministrator()

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    const name = draft.trim()

    if (name === '') {
      return
    }

    setFailure(null)
    setIsSaving(true)

    try {
      await onSubmit(name)
      setDraft('')
    } catch (error) {
      if (!lostAdministrator(error)) {
        setFailure(messageOf(error))
      }
    } finally {
      setIsSaving(false)
    }
  }

  return (
    <form className={styles.form} onSubmit={event => void submit(event)}>
      <label htmlFor={fieldId}>{label}</label>
      <div className={styles.entry}>
        <input
          id={fieldId}
          className={styles.input}
          autoComplete="off"
          aria-invalid={failure !== null}
          aria-describedby={failure === null ? undefined : failureId}
          value={draft}
          onChange={event => setDraft(event.target.value)}
        />
        <button type="submit" className={styles.submit} disabled={isSaving}>
          {submitLabel}
        </button>
        {onCancel === undefined ? null : (
          <button type="button" className={styles.cancel} disabled={isSaving} onClick={onCancel}>
            Cancel
          </button>
        )}
      </div>
      {failure === null ? null : (
        <p id={failureId} role="alert" className={styles.failure}>
          {failure}
        </p>
      )}
    </form>
  )
}
