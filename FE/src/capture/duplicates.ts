import { LedgerError } from '../api/client'
import type { RecordedPurchase } from '../api/types'
import { describeMoment, formatAmount } from '../format/format'
import { accountName } from '../labels/labels'

const INVOICE_ALREADY_RECORDED = 'purchase.invoice_already_recorded'
const POSSIBLE_DUPLICATE = 'purchase.possible_duplicate'

/**
 * What a refused save says about a purchase already in the family's ledger (add-families, D6): the
 * same receipt, which no answer can record again, or one that only looks the same, which the user
 * is asked about.
 */
export type Repeat =
  | { kind: 'recorded'; purchase: RecordedPurchase }
  | { kind: 'possible'; purchase: RecordedPurchase }

/**
 * The repeat a refusal names, or null where it was refused for another reason. A refusal that does
 * not name its purchase in full is null as well, and so is reported in the ledger's own words.
 */
export function repeatOf(error: unknown): Repeat | null {
  if (!(error instanceof LedgerError)) {
    return null
  }

  const { purchaseId, occurredAt, amount, recordedBy, isMine } = error.fields

  if (
    typeof purchaseId !== 'number' ||
    typeof occurredAt !== 'string' ||
    typeof amount !== 'number' ||
    typeof recordedBy !== 'string' ||
    typeof isMine !== 'boolean'
  ) {
    return null
  }

  const purchase = { purchaseId, occurredAt, amount, recordedBy, isMine }

  switch (error.code) {
    case INVOICE_ALREADY_RECORDED:
      return { kind: 'recorded', purchase }
    case POSSIBLE_DUPLICATE:
      return { kind: 'possible', purchase }
    default:
      return null
  }
}

/** Who recorded a purchase, as the start of a sentence said to the reader. */
export function recorderOf({ recordedBy, isMine }: RecordedPurchase): string {
  return isMine ? 'You' : accountName(recordedBy)
}

/** When a purchase was made and for how much. */
export function whenAndAmount({ occurredAt, amount }: RecordedPurchase): string {
  return `${describeMoment(occurredAt)}, ${formatAmount(amount)}`
}
