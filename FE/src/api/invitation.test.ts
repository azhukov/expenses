import { describe, expect, it } from 'vitest'

import { invitationLink, invitationText } from './invitation'

/**
 * Scenarios from browser-client: "The invitation says where and how to sign in" and "An invitation
 * is sent from the administrator's own mail app" (add-users-screen D4, D5).
 */
const origin = 'https://ledger.example.com'

/** Splits a mailto link the way a mail app does, before decoding anything. */
function parts(link: string) {
  const [recipient, query] = link.replace(/^mailto:/, '').split('?')
  const fields = query.split('&').map(field => field.split('=').map(decodeURIComponent))

  return {
    recipient: decodeURIComponent(recipient),
    fields,
    questionMarks: link.split('?').length - 1,
  }
}

describe('The invitation says where and how to sign in', () => {
  it('What the invitation contains', () => {
    const text = invitationText('friend@example.com', origin)

    expect(text).toContain('https://ledger.example.com')
    expect(text).toContain('friend@example.com')
    expect(text).toContain('"Sign in with Google"')
    expect(text).toContain("Google may show ledger.example.com instead of the app's name")
  })
})

describe('The invitation link', () => {
  it('addresses the person, with the subject and the same text', () => {
    const { recipient, fields } = parts(invitationLink('friend@example.com', origin))

    expect(recipient).toBe('friend@example.com')
    expect(fields).toEqual([
      ['subject', "You're invited to Expenses"],
      ['body', invitationText('friend@example.com', origin).replaceAll('\n', '\r\n')],
    ])
  })

  it('writes spaces and line breaks the way mail apps read them', () => {
    const link = invitationLink('friend@example.com', origin)

    expect(link).toContain('%20')
    expect(link).toContain('%0D%0A')
    expect(link).not.toContain('+')
  })

  it('An address with reserved characters', () => {
    const { recipient, fields, questionMarks } = parts(
      invitationLink('a?bcc=b&c@example.com', origin),
    )

    expect(recipient).toBe('a?bcc=b&c@example.com')
    expect(fields.map(([name]) => name)).toEqual(['subject', 'body'])
    expect(questionMarks).toBe(1)
  })
})
