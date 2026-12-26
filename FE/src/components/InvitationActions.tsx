import { useState } from 'react'

import { invitationLink, invitationText } from '../api/invitation'

import styles from './InvitationActions.module.css'

interface Props {
  email: string
}

/**
 * The two ways to tell someone they have been admitted (add-users-screen D4). The first opens the
 * administrator's own mail app with the message written; whether it is then sent, this page cannot
 * know, so it never says so. Copying is beside it always, because a device with no mail app gives no
 * sign that the link did nothing.
 */
export function InvitationActions({ email }: Props) {
  const [copy, setCopy] = useState<'idle' | 'copied' | 'failed'>('idle')
  const origin = window.location.origin
  const text = invitationText(email, origin)

  async function copyText() {
    try {
      // Absent altogether on a page served over plain http, which lands in the same place.
      await navigator.clipboard.writeText(text)
      setCopy('copied')
    } catch {
      setCopy('failed')
    }
  }

  return (
    <div className={styles.invitation}>
      <div className={styles.actions}>
        <a
          className={styles.action}
          href={invitationLink(email, origin)}
          aria-label={`Send invitation to ${email}`}
        >
          Send invitation
        </a>
        <button
          type="button"
          className={styles.action}
          aria-label={copy === 'copied' ? `Copied for ${email}` : `Copy invitation for ${email}`}
          onClick={() => void copyText()}
        >
          {copy === 'copied' ? 'Copied' : 'Copy invitation'}
        </button>
      </div>

      {copy === 'failed' ? (
        <>
          <p role="alert" className={styles.failure}>
            The invitation could not be copied. Select the text below instead.
          </p>
          <textarea
            className={styles.text}
            aria-label={`Invitation for ${email}`}
            readOnly
            rows={8}
            value={text}
            onFocus={event => event.target.select()}
          />
        </>
      ) : null}
    </div>
  )
}
