/**
 * What the review screen is about, apart from how it is drawn: the shapes the user edits, the
 * reasons a capture wants a human, and the request confirming one produces. Kept out of the
 * component so that each can be read — and tested — without rendering anything.
 */
import type {
  CaptureResult,
  ExtractionCandidateView,
  MerchantView,
  PurchaseView,
} from '../api/types'
import type { RecordPurchaseRequest, UpdatePurchaseRequest } from '../api/writes'

/**
 * One line as the user is editing it. Every numeric field is held as the string the user typed:
 * a half-typed "3." is not a number, and parsing on every keystroke would fight the typing. The
 * matched identifiers are resolved to codes here because that is how the API addresses them, while
 * `categoryRaw`/`unitRaw` travel through untouched — a match must never erase what was printed.
 */
export interface EditableLine {
  key: number
  description: string
  amount: string
  quantity: string
  categoryCode: string
  unitCode: string
  categoryRaw: string | null
  unitRaw: string | null
  unitPrice: number | null
  listUnitPrice: number | null
  discountAmount: number | null
  /**
   * The unit is still the one extraction guessed from the quantity. Choosing a unit clears it;
   * editing the quantity does not guess again, since the mark stays on screen to prompt a look.
   */
  unitInferred: boolean
  /**
   * The unit may still be guessed from the quantity on this screen: the line was entered by hand and
   * no one has given it a unit yet. An empty `unitCode` cannot say that, since the user may have
   * cleared it or extraction left it so (fix-review-unit-defaults, D5). Never sent.
   */
  unitGuessable: boolean
}

export function asText(value: number | null | undefined): string {
  return value === null || value === undefined ? '' : String(value)
}

/**
 * The occurred-at date as a `datetime-local` input wants it. The API's timestamps are offset-less
 * wall-clock time (D12), so the value is trimmed rather than converted through a time zone.
 */
export function asLocalInput(timestamp: string | null): string {
  return timestamp === null ? '' : timestamp.replace(' ', 'T').slice(0, 16)
}

export function emptyLine(key: number): EditableLine {
  return {
    key,
    description: '',
    amount: '',
    quantity: '',
    categoryCode: '',
    unitCode: '',
    categoryRaw: null,
    unitRaw: null,
    unitPrice: null,
    listUnitPrice: null,
    discountAmount: null,
    unitInferred: false,
    unitGuessable: true,
  }
}

export function lineOf(
  candidate: ExtractionCandidateView,
  codeOfCategory: (id: number | null) => string,
  codeOfUnit: (id: number | null) => string,
): EditableLine {
  return {
    key: candidate.lineNumber,
    description: candidate.description ?? '',
    amount: asText(candidate.amount),
    quantity: asText(candidate.quantity),
    categoryCode: codeOfCategory(candidate.categoryId),
    unitCode: codeOfUnit(candidate.unitId),
    categoryRaw: candidate.categoryRaw,
    unitRaw: candidate.unitRaw,
    unitPrice: candidate.unitPrice,
    listUnitPrice: candidate.listUnitPrice,
    discountAmount: candidate.discountAmount,
    unitInferred: candidate.unitInferred,
    unitGuessable: false,
  }
}

/**
 * A line with one field changed as the user typed it. Choosing a unit is the user saying what the
 * line is in, so a guessed unit stops being a guess — and, confirmed, teaches its alias.
 */
export function withChange(
  line: EditableLine,
  field: 'description' | 'amount' | 'quantity' | 'categoryCode' | 'unitCode',
  value: string,
): EditableLine {
  return field === 'unitCode'
    ? { ...line, unitCode: value, unitInferred: false, unitGuessable: false }
    : { ...line, [field]: value }
}

/**
 * A hand-entered line with its unit guessed from its quantity, once: pieces for a whole number,
 * kilograms otherwise. Extraction's lines are guessed by the ledger, by the same rule, and never
 * here. For when the quantity is left rather than typed, since 0.482 begins as a whole "0".
 */
export function withGuessedUnit(line: EditableLine, unitCodes: string[]): EditableLine {
  if (!line.unitGuessable || numberProblem(line.quantity, 'A quantity') !== undefined) {
    return line
  }

  const unitCode = Number.isInteger(Number(line.quantity)) ? PIECE : KILOGRAM

  return unitCodes.includes(unitCode)
    ? { ...line, unitCode, unitInferred: true, unitGuessable: false }
    : line
}

/** The date the receipt itself established, where a fiscal code decoded one. */
export function fiscalCreatedAt(capture: CaptureResult): string | null {
  return capture.extracted.createdAt ?? capture.supplied.createdAt
}

/**
 * The values no arithmetic can decide, and so the only ones extraction's own reported confidence
 * is consulted for — everything numeric is proved by the arithmetic checks instead. The keys and
 * the threshold are the API's (D20); a value it did not consider low is not flagged here either.
 */
const UNVERIFIABLE: Record<string, string> = {
  description: 'the description',
  merchant_name: 'the merchant name',
  category_guess: 'the category',
  unit_guess: 'the unit',
}

const CONFIDENCE_THRESHOLD = 0.7

/** The names of the values a run reported low confidence in, in the words a reader knows them by. */
export function lowConfidence(reported: Record<string, number> | undefined): string[] {
  return Object.entries(reported ?? {})
    .filter(([value, confidence]) => value in UNVERIFIABLE && confidence < CONFIDENCE_THRESHOLD)
    .map(([value]) => UNVERIFIABLE[value])
}

/**
 * Why this capture wants a human, in the response's own words. Three independent reasons, each
 * stated as itself: a generic "please check this" is exactly what the API took care not to report.
 */
export function reviewReasons(capture: CaptureResult): string[] {
  const reasons: string[] = []

  for (const check of capture.validation?.checks ?? []) {
    if (check.outcome === 'Failed') {
      reasons.push(check.description)
    }
  }

  const unsure = [
    ...lowConfidence(capture.result?.reportedConfidence),
    ...(capture.result?.candidates ?? []).flatMap(each => lowConfidence(each.reportedConfidence)),
  ]

  for (const value of new Set(unsure)) {
    reasons.push(`Extraction was unsure of ${value}.`)
  }

  // There is no disagreement to report any more. A payload supplied at capture is preferred
  // outright and the image is never read for a second opinion, so the two readings that used to be
  // compared here are now one reading (D31).
  return reasons
}

/** Why the ledger would refuse a money value, or nothing. Mirrors `Expense`'s own rule (D7). */
function moneyProblem(value: number): string | undefined {
  if (value < 0) {
    return 'it is negative'
  }

  const [, fraction = ''] = String(value).split('.')

  return fraction.length > 2 ? 'it has more than two decimal places' : undefined
}

/**
 * The values of a line this screen carries but does not show — unit price, list price, discount —
 * that the ledger will not keep, each as a sentence. They are warnings and never refusals: nothing
 * on this screen could correct them, so confirming goes ahead and the server drops them, naming
 * them in its answer the same way. The rules are the ledger's, restated so the user hears them
 * before confirming rather than after (D2).
 */
export function unseenWarnings(lines: EditableLine[]): string[] {
  const warnings: string[] = []

  lines.forEach((line, index) => {
    const name = `Line ${index + 1}`
    const unitPrice = line.unitPrice === null ? undefined : moneyProblem(line.unitPrice)

    if (unitPrice !== undefined) {
      warnings.push(`${name}: the unit price ${line.unitPrice} will not be kept, as ${unitPrice}.`)
    }

    const { listUnitPrice: list, discountAmount: discount } = line

    if (list === null && discount === null) {
      return
    }

    const discountProblem =
      list === null || discount === null
        ? 'only one of the list price and the discount was read'
        : (moneyProblem(list) ?? moneyProblem(discount))

    if (discountProblem !== undefined) {
      warnings.push(
        `${name}: the discount (list price ${list ?? 'none'}, discount ${discount ?? 'none'}) will not be kept, as ${discountProblem}.`,
      )
    }
  })

  return warnings
}

/**
 * The longest description the ledger stores — `Expense`'s own limit, restated here so the user
 * hears it on the field rather than as a rejection after a round trip. The duplication is
 * deliberate (D2): if the two ever disagree, the ledger's refusal still reaches the screen.
 */
const DESCRIPTION_MAX_LENGTH = 200

/** The code of the one unit that is only ever counted whole. Codes are stable identity (D8). */
const PIECE = 'PCS'

/** The code of the unit a fractional quantity is guessed to be in. */
const KILOGRAM = 'KG'

/** The fields of a line the screen can refuse, and what is wrong with each. */
export type LineErrors = Partial<Record<'description' | 'amount' | 'quantity' | 'unitCode', string>>

/**
 * Everything wrong with what the user has entered, all of it at once: a first fault is no reason
 * to stop looking, since the user would then correct one value per attempt.
 */
export interface Errors {
  amount?: string
  occurredAt?: string
  /** The purchase has no lines at all, which is not a fault of any one input. */
  lines?: string
  byLine: Map<number, LineErrors>
}

/**
 * A number as the user typed it. Absence, nonsense and a negative are each refused; zero is not,
 * because a line can legitimately come to nothing and the ledger accepts it.
 */
function numberProblem(value: string, name: string): string | undefined {
  if (value.trim() === '') {
    return `${name} is required.`
  }

  const parsed = Number(value)

  if (!Number.isFinite(parsed)) {
    return `${name} must be a number.`
  }

  return parsed < 0 ? `${name} cannot be negative.` : undefined
}

function lineProblems(line: EditableLine): LineErrors {
  const errors: LineErrors = {}
  const description = line.description.trim()

  if (description === '') {
    errors.description = 'A description is required.'
  } else if (description.length > DESCRIPTION_MAX_LENGTH) {
    errors.description = `A description is at most ${DESCRIPTION_MAX_LENGTH} characters.`
  }

  const amount = numberProblem(line.amount, 'An amount')
  if (amount !== undefined) {
    errors.amount = amount
  }

  const quantity = numberProblem(line.quantity, 'A quantity')
  if (quantity !== undefined) {
    errors.quantity = quantity
  }

  if (line.unitCode === '') {
    errors.unitCode = 'A unit is required.'
  } else if (
    line.unitCode === PIECE &&
    quantity === undefined &&
    !Number.isInteger(Number(line.quantity))
  ) {
    // A screen rule, not a ledger one (default-unit-from-quantity, D5): it catches a weighed line
    // left in pieces, which is what a fiscal "KOM" with a fraction or a hand edit produces.
    errors.unitCode = 'Pieces need a whole-number quantity.'
  }

  return errors
}

/**
 * What the review screen refuses to submit, and why. `fiscalDate` is the date the receipt itself
 * established, if any: where there is one and the user has not overridden it, confirmation carries
 * no date at all and the ledger resolves it, so an empty date input is not a fault.
 *
 * The rules the ledger enforces are restated here rather than shared with it (D2). The merchant
 * and a line's category are absent on purpose: both are optional, and nothing decides that twice.
 */
export function validate(edits: Edits, fiscalDate: string | null = null): Errors {
  const errors: Errors = { byLine: new Map() }

  const amount = numberProblem(edits.amount, 'A total amount')
  if (amount !== undefined) {
    errors.amount = amount
  }

  if (edits.occurredAt.trim() === '' && (edits.dateEdited || fiscalDate === null)) {
    errors.occurredAt = 'A date is required.'
  }

  if (edits.lines.length === 0) {
    errors.lines = 'At least one expense line is required.'
  }

  for (const line of edits.lines) {
    const problems = lineProblems(line)

    if (Object.keys(problems).length > 0) {
      errors.byLine.set(line.key, problems)
    }
  }

  return errors
}

/** Whether anything at all is wrong — what the screen asks before submitting. */
export function isValid(errors: Errors): boolean {
  return (
    errors.amount === undefined &&
    errors.occurredAt === undefined &&
    errors.lines === undefined &&
    errors.byLine.size === 0
  )
}

/** A typed amount in whole cents, or null where it is not a number yet. */
function cents(value: string): number | null {
  if (value.trim() === '') {
    return null
  }

  const parsed = Number(value)

  return Number.isFinite(parsed) ? Math.round(parsed * 100) : null
}

/** How the lines stand against the purchase total, in euro. */
export interface LineBalance {
  assigned: number
  total: number
  /** Positive while lines are still short of the total, negative once they exceed it. */
  remaining: number
}

/**
 * The running sum the review screen shows beside Confirm, because the ledger accepts a purchase only
 * when its lines add up to its total exactly, and finding that out from a refused Confirm is too
 * late. Counted in whole cents so that 0.1 + 0.2 is 0.30 and not a rounding error.
 *
 * Information, not a rule: nothing here blocks confirming — the ledger is what refuses, in its own
 * words (D2). A line with no amount yet counts as nothing; a total that is not a number yet leaves
 * nothing to compare against, and so no balance at all.
 */
export function lineBalance(edits: Pick<Edits, 'lines' | 'amount'>): LineBalance | null {
  const total = cents(edits.amount)

  if (total === null) {
    return null
  }

  const assigned = edits.lines.reduce((sum, line) => sum + (cents(line.amount) ?? 0), 0)

  return { assigned: assigned / 100, total: total / 100, remaining: (total - assigned) / 100 }
}

/** What the user is asserting about the receipt, as against what extraction proposed. */
export interface Edits {
  lines: EditableLine[]
  amount: string
  merchant: string
  occurredAt: string
  /** False while the date is still the one the receipt established, which the API resolves itself. */
  dateEdited: boolean
}

function asNumber(value: string): number | null {
  if (value.trim() === '') {
    return null
  }

  const parsed = Number(value)

  // Left to the API to refuse: rejecting it here would be a second place that decides what a
  // purchase may contain, and the ledger's own message is the better one for the user.
  return Number.isNaN(parsed) ? null : parsed
}

/**
 * The confirmation request: the user's values for everything they can edit, and the capture's own
 * outcome echoed back exactly as it arrived. The echo is taken from the capture, never rebuilt
 * from the edits — the server holds nothing to correct it against.
 *
 * `occurredAt` is omitted where the receipt established a date the user left alone, which is the
 * one case the API can resolve a date by itself.
 */
export function confirmationOf(capture: CaptureResult, edits: Edits): RecordPurchaseRequest {
  const fiscalDate = fiscalCreatedAt(capture)

  return {
    amount: asNumber(edits.amount) ?? 0,
    merchant: edits.merchant.trim() === '' ? null : { text: edits.merchant },
    ...(edits.dateEdited || fiscalDate === null ? { occurredAt: edits.occurredAt } : {}),
    expenses: edits.lines.map(line => ({
      description: line.description,
      amount: asNumber(line.amount) ?? 0,
      quantity: asNumber(line.quantity),
      unitCode: line.unitCode === '' ? null : line.unitCode,
      unitPrice: line.unitPrice,
      categoryCode: line.categoryCode === '' ? null : line.categoryCode,
      categoryRaw: line.categoryRaw,
      unitRaw: line.unitRaw,
      listUnitPrice: line.listUnitPrice,
      discountAmount: line.discountAmount,
      unitInferred: line.unitInferred,
    })),
    capture: {
      // An image capture is identified by its key; a fiscal one stored nothing and has none, so its
      // payload below identifies it instead (D38).
      ...(capture.tempKey === null ? {} : { tempKey: capture.tempKey }),
      state: capture.state,
      failureReason: capture.failureReason,
      // Three members where there were six: the payload states the invoice code, the issuer tax
      // number, the creation timestamp and the total, so the client hands back the string it was
      // given rather than fields parsed out of it (D30, D32).
      jikr: capture.extracted.jikr ?? capture.supplied.jikr,
      fiscalSource: capture.fiscalSource,
      fiscalPayload: capture.fiscalPayload,
    },
  }
}

/**
 * The merchant text a saved purchase is edited from: what the receipt printed, or the dictionary's
 * name where nothing was printed.
 */
function merchantTextOf(purchase: PurchaseView, merchants: MerchantView[]): string {
  return (
    purchase.merchantRaw ??
    merchants.find(merchant => merchant.id === purchase.merchantId)?.name ??
    ''
  )
}

/**
 * A saved purchase as the edit form starts from it (add-purchase-review-and-edit, D9). Its units are
 * the user's already, so none is marked as a guess and none is guessed again: whether a unit was
 * once inferred is not stored, and the ledger itself decides what a saved line may teach.
 */
export function editsFromPurchase(
  purchase: PurchaseView,
  codeOfCategory: (id: number | null) => string,
  codeOfUnit: (id: number | null) => string,
  merchants: MerchantView[],
): Edits {
  return {
    lines: purchase.expenses.map((expense, index) => ({
      key: index + 1,
      description: expense.description,
      amount: asText(expense.amount),
      quantity: asText(expense.quantity),
      categoryCode: codeOfCategory(expense.categoryId),
      unitCode: codeOfUnit(expense.unitId),
      categoryRaw: expense.categoryRaw,
      unitRaw: expense.unitRaw,
      unitPrice: expense.unitPrice,
      listUnitPrice: expense.listUnitPrice,
      discountAmount: expense.discountAmount,
      unitInferred: false,
      unitGuessable: false,
    })),
    amount: asText(purchase.amount),
    merchant: merchantTextOf(purchase, merchants),
    occurredAt: asLocalInput(purchase.occurredAt),
    dateEdited: false,
  }
}

/**
 * The revision request: the user's values for everything, stated whole. While the merchant text is
 * the one the purchase had, its tax number goes with it, because the ledger matches a merchant by
 * tax number first and by name only without one — and a printed name is rarely the dictionary's,
 * so the text alone would add a second merchant for the same shop (add-purchase-review-and-edit,
 * D11).
 */
export function revisionOf(
  edits: Edits,
  purchase: PurchaseView,
  merchants: MerchantView[],
): UpdatePurchaseRequest {
  const text = edits.merchant.trim()
  const unchanged = edits.merchant === merchantTextOf(purchase, merchants)
  const taxId = merchants.find(merchant => merchant.id === purchase.merchantId)?.taxId ?? null

  return {
    occurredAt: edits.occurredAt,
    amount: asNumber(edits.amount) ?? 0,
    merchant:
      text === ''
        ? null
        : unchanged && taxId !== null
          ? { text: edits.merchant, taxId }
          : { text: edits.merchant },
    expenses: edits.lines.map(line => ({
      description: line.description,
      amount: asNumber(line.amount) ?? 0,
      quantity: asNumber(line.quantity),
      unitCode: line.unitCode === '' ? null : line.unitCode,
      unitPrice: line.unitPrice,
      categoryCode: line.categoryCode === '' ? null : line.categoryCode,
      categoryRaw: line.categoryRaw,
      unitRaw: line.unitRaw,
      listUnitPrice: line.listUnitPrice,
      discountAmount: line.discountAmount,
    })),
  }
}
