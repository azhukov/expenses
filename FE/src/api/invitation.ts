/**
 * What an administrator tells someone they have admitted (add-users-screen D4, D5). It informs and
 * grants nothing: being a user is what lets a person in, so the text carries no credential.
 */
const SUBJECT = "You're invited to Expenses"

/** The message itself, naming where the client is used and the address to sign in with. */
export function invitationText(email: string, origin: string): string {
  return [
    "Hi! I've given you access to Expenses, where you can track your spending by scanning receipts.",
    '',
    `Open ${origin} and choose "Sign in with Google", using this address: ${email}`,
    '',
    `Google may show ${new URL(origin).host} instead of the app's name. That's expected.`,
  ].join('\n')
}

/**
 * The invitation as a link that opens the administrator's own mail app. Every part is encoded, the
 * address included, so that a `?` or `&` in it cannot add a recipient. `URLSearchParams` is not used:
 * it writes a space as `+`, which mail apps show as it is. Lines end in CRLF, as RFC 6068 asks.
 */
export function invitationLink(email: string, origin: string): string {
  const body = invitationText(email, origin).replaceAll('\n', '\r\n')

  return (
    `mailto:${encodeURIComponent(email)}` +
    `?subject=${encodeURIComponent(SUBJECT)}&body=${encodeURIComponent(body)}`
  )
}
