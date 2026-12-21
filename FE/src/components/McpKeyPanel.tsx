import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState } from 'react'

import { LedgerError } from '../api/client'
import { queryKeys, useMyAccount } from '../api/queries'
import { regenerateMcpKey } from '../api/writes'

import styles from './McpKeyPanel.module.css'

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * The signed-in user's MCP key (add-users D12): whether one exists, and a way to generate one. A
 * generated key is shown once and held in this component's state alone — never in the query cache
 * or browser storage — so it is gone as soon as the panel unmounts, which leaving the settings screen
 * or signing out does. Regenerating replaces a key an assistant may still be using, so it asks first.
 */
export function McpKeyPanel() {
  const client = useQueryClient()
  const account = useMyAccount()
  const [key, setKey] = useState<string | null>(null)
  const [isConfirming, setIsConfirming] = useState(false)
  const [isGenerating, setIsGenerating] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)
  const [isCopied, setIsCopied] = useState(false)

  async function generate() {
    setIsConfirming(false)
    setFailure(null)
    setIsCopied(false)
    setIsGenerating(true)

    try {
      const generated = await regenerateMcpKey()
      setKey(generated.key)
    } catch (error) {
      setFailure(messageOf(error))

      return
    } finally {
      setIsGenerating(false)
    }

    await client.invalidateQueries({ queryKey: queryKeys.account })
  }

  async function copy(text: string) {
    await navigator.clipboard.writeText(text)
    setIsCopied(true)
  }

  const hasKey = account.data?.hasMcpKey ?? false

  return (
    <div className={styles.panel}>
      <p className={styles.explanation}>
        An assistant connected over MCP uses this key to read and record purchases as you.
      </p>

      {account.isPending ? <p role="status">Checking for a key…</p> : null}

      {account.isError ? (
        <p role="alert" className={styles.failure}>
          {messageOf(account.error)}
        </p>
      ) : null}

      {key === null ? (
        account.data ? (
          <p className={styles.state}>{hasKey ? 'An MCP key exists.' : 'No MCP key yet.'}</p>
        ) : null
      ) : (
        <div className={styles.revealed}>
          <code className={styles.key}>{key}</code>
          <p className={styles.warning}>
            Copy it now: it will not be shown again. Put it in the assistant&apos;s configuration as
            EXPENSES_MCP_KEY.
          </p>
          <button type="button" className={styles.copy} onClick={() => void copy(key)}>
            {isCopied ? 'Copied' : 'Copy key'}
          </button>
        </div>
      )}

      {failure === null ? null : (
        <div className={styles.failed}>
          <p role="alert" className={styles.failure}>
            {failure}
          </p>
          <button type="button" className={styles.action} onClick={() => void generate()}>
            Try again
          </button>
        </div>
      )}

      {account.data && failure === null ? (
        hasKey || key !== null ? (
          <button
            type="button"
            className={styles.action}
            disabled={isGenerating}
            onClick={() => setIsConfirming(true)}
          >
            Regenerate the key…
          </button>
        ) : (
          <button
            type="button"
            className={styles.primary}
            disabled={isGenerating}
            onClick={() => void generate()}
          >
            Generate a key
          </button>
        )
      ) : null}

      {isConfirming ? (
        <RegenerateConfirmation
          onCancel={() => setIsConfirming(false)}
          onConfirm={() => void generate()}
        />
      ) : null}
    </div>
  )
}

interface ConfirmationProps {
  onCancel: () => void
  onConfirm: () => void
}

/** The step between "Regenerate" and a key an assistant can no longer use. Focus starts on Cancel. */
function RegenerateConfirmation({ onCancel, onConfirm }: ConfirmationProps) {
  const cancel = useRef<HTMLButtonElement>(null)
  const headingId = useId()
  const bodyId = useId()

  useEffect(() => {
    cancel.current?.focus()
  }, [])

  return (
    <div className={styles.backdrop}>
      <div
        role="alertdialog"
        aria-modal="true"
        aria-labelledby={headingId}
        aria-describedby={bodyId}
        className={styles.dialog}
        onKeyDown={event => {
          if (event.key === 'Escape') {
            onCancel()
          }
        }}
      >
        <h2 id={headingId} className={styles.title}>
          Regenerate the MCP key?
        </h2>
        <p id={bodyId}>
          The current key will stop working at once. Any assistant using it must be given the new
          one.
        </p>
        <div className={styles.actions}>
          <button ref={cancel} type="button" className={styles.cancel} onClick={onCancel}>
            Cancel
          </button>
          <button type="button" className={styles.confirm} onClick={onConfirm}>
            Regenerate key
          </button>
        </div>
      </div>
    </div>
  )
}
