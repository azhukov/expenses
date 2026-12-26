import { type ReactNode, useRef, useState } from 'react'
import { Link } from 'react-router'

import type { CaptureResult, CategoryView, RecordedPurchase, UnitView } from '../api/types'
import { recorderOf, whenAndAmount } from '../capture/duplicates'
import { formatAmount } from '../format/format'
import {
  asLocalInput,
  asText,
  type EditableLine,
  type Edits,
  emptyLine,
  type Errors,
  fiscalCreatedAt,
  isValid,
  type LineBalance,
  lineBalance,
  lineOf,
  lowConfidence,
  reviewReasons,
  unseenWarnings,
  validate,
  withChange,
  withGuessedUnit,
} from '../capture/review'

import styles from './CaptureReviewForm.module.css'
import { DuplicateQuestion } from './DuplicateQuestion'

const NOTHING_MARKED: Errors = { byLine: new Map() }

/**
 * What an input needs in order to be marked: the invalid state and the message, announced together
 * rather than shown only in ink. The id is derived from the field's own name so the message keeps
 * the same identity across renders.
 */
function marked(id: string, message: string | undefined) {
  return {
    'aria-invalid': message !== undefined,
    'aria-describedby': message === undefined ? undefined : id,
  }
}

/**
 * What is wrong with one input, beside the input. Rendered even when there is nothing to say, so
 * that marking a line does not push the lines below it down the screen.
 */
function Message({ id, text }: { id: string; text: string | undefined }) {
  return (
    <span className={styles.message} id={id} data-testid={text === undefined ? undefined : id}>
      {text ?? ' '}
    </span>
  )
}

/**
 * How the lines stand against the total, in words, beside Confirm: the ledger refuses a purchase
 * whose lines do not add up to its total exactly, and this is where that is found out before it
 * refuses. Said in words as well as colour, like every other mark on this screen.
 */
function Balance({ balance }: { balance: LineBalance | null }) {
  if (balance === null) {
    return null
  }

  const { assigned, total, remaining } = balance

  const verdict =
    remaining === 0
      ? 'Adds up'
      : remaining > 0
        ? `${formatAmount(remaining)} left`
        : `${formatAmount(-remaining)} over`

  return (
    <p
      className={`${styles.balance} ${remaining === 0 ? '' : styles.unbalanced}`}
      data-testid="line-balance"
    >
      <span>
        Lines {formatAmount(assigned)} of {formatAmount(total)}
      </span>
      <span className={styles.verdict}>
        {remaining === 0 ? <span aria-hidden="true">✓ </span> : null}
        {verdict}
      </span>
    </p>
  )
}

export interface ReviewProps {
  /**
   * The capture under review. Absent when the form edits a purchase already recorded, which has no
   * extraction reading to show, no reasons to give and no outcome to echo back.
   */
  capture?: CaptureResult
  /** Where the form starts when it edits a recorded purchase, in place of the capture's reading. */
  initial?: Edits
  onConfirm: (edits: Edits) => void
  failure: string | null
  /** Something to do about the failure, shown beside it: a link to the purchase it collided with. */
  failureAction?: ReactNode
  /** The purchase a refused save says holds this very receipt. Nothing entered here can change that. */
  recorded?: RecordedPurchase | null
  /** The purchase a refused save may repeat, which the user is asked about. */
  question?: {
    match: RecordedPurchase
    onSame: () => void
    /** Given the values as they now stand, once they are valid, as confirming is. */
    onDifferent: (edits: Edits) => void
  } | null
  isConfirming: boolean
  /** What submitting is called. Confirm for a capture; an edit saves. */
  submitLabel?: string
  /** Offered only where leaving is a choice of this form's own, as it is when editing. */
  onCancel?: () => void
}

interface ReviewFormProps extends ReviewProps {
  categories: CategoryView[]
  units: UnitView[]
}

/**
 * The review screen. It holds the capture result untouched beside the user's edits and never
 * re-derives one from the other: the server keeps nothing about a capture after answering, so the
 * echoed outcome has to be the response's own, whatever the user has since changed.
 *
 * The dictionaries are required rather than read here: the lines are seeded once, so a list that
 * arrived after that would be too late to name the unit a line came with (fix-review-unit-defaults,
 * D1). `CaptureReview` is what waits for them.
 */
export function CaptureReviewForm({
  capture,
  initial,
  categories,
  units,
  onConfirm,
  failure,
  failureAction,
  recorded = null,
  question = null,
  isConfirming,
  submitLabel = 'Confirm',
  onCancel,
}: ReviewFormProps) {
  const codeOfCategory = (id: number | null) =>
    categories.find(category => category.id === id)?.code ?? ''
  const codeOfUnit = (id: number | null) => units.find(unit => unit.id === id)?.code ?? ''

  const candidates = capture?.result?.candidates ?? []
  const fiscalDate = capture === undefined ? null : fiscalCreatedAt(capture)

  // Seeded once: after the first render these are the user's values, and re-deriving them from the
  // capture would silently discard an edit.
  const [lines, setLines] = useState<EditableLine[]>(() =>
    initial !== undefined
      ? initial.lines
      : candidates.length > 0
        ? candidates.map(each => lineOf(each, codeOfCategory, codeOfUnit))
        : [emptyLine(1)],
  )
  const [amount, setAmount] = useState(() => initial?.amount ?? asText(capture?.result?.total))
  const [merchant, setMerchant] = useState(
    () => initial?.merchant ?? capture?.result?.merchantName ?? '',
  )
  const [occurredAt, setOccurredAt] = useState(
    () =>
      initial?.occurredAt ??
      // A fiscal date is exact and the API resolves it by itself; a date read off the image is only
      // a prefill, sent back as the user's own because nothing server-side can resolve it.
      asLocalInput(fiscalDate ?? capture?.result?.occurredAt ?? null),
  )
  const [dateEdited, setDateEdited] = useState(false)

  const nextKey = useRef((initial?.lines.length ?? candidates.length) + 1)

  const reasons = capture === undefined ? [] : reviewReasons(capture)

  // Recomputed from the current lines, so removing a line takes its warning with it. Never part of
  // `validate`: these are about values this screen cannot show, so they cannot block confirming.
  const warnings = unseenWarnings(lines)

  // Per line as well as in the list of reasons: which line the unsure value is on is what the user
  // needs in order to correct it, and a reason on its own does not say.
  const unsureOn = new Map(
    candidates.map(each => [each.lineNumber, lowConfidence(each.reportedConfidence)]),
  )

  const failureReason = capture?.failureReason ?? null
  const flagged = capture?.alreadyRecorded ?? null

  // Known from the capture, or only once saving was refused: a family member may have recorded the
  // receipt while it was being reviewed.
  const blocking = recorded ?? (flagged?.preventsConfirmation ? flagged : null)
  const appearing = blocking === null ? flagged : null

  const hasAlert =
    failureReason !== null ||
    failure !== null ||
    reasons.length > 0 ||
    warnings.length > 0 ||
    blocking !== null ||
    appearing !== null ||
    question !== null

  // Marked only once the user has tried to confirm, and recomputed from the current values on
  // every render after that — which is what clears a mark as a value is corrected, with no second
  // mechanism and no state that can fall out of step with what is on the screen (D3).
  const [attempted, setAttempted] = useState(false)
  const edits: Edits = { lines, amount, merchant, occurredAt, dateEdited }
  const errors = validate(edits, fiscalDate)
  const marks = attempted ? errors : NOTHING_MARKED

  function change(key: number, field: Parameters<typeof withChange>[1], value: string) {
    setLines(current =>
      current.map(line => (line.key === key ? withChange(line, field, value) : line)),
    )
  }

  function leaveQuantity(key: number) {
    const codes = units.map(unit => unit.code)

    setLines(current =>
      current.map(line => (line.key === key ? withGuessedUnit(line, codes) : line)),
    )
  }

  function submit(send: (edits: Edits) => void) {
    setAttempted(true)

    if (isValid(errors)) {
      send(edits)
    }
  }

  return (
    <form
      className={styles.page}
      noValidate
      onSubmit={event => {
        event.preventDefault()

        if (blocking === null) {
          submit(onConfirm)
        }
      }}
    >
      <header className={styles.header}>
        {/*
          Above everything it qualifies: which reading the user is correcting. Taken from the
          response's own engine name and nothing else — where extraction produced no result there
          is no name to infer, and saying so is better than a blank (D7).
        */}
        {capture === undefined ? null : (
          <p className={styles.engine} data-testid="engine">
            {capture.result === null
              ? 'No extraction engine reading available. Fill in the details below.'
              : `Read by ${capture.result.engineName}`}
          </p>
        )}

        <label className={styles.field}>
          <span className={styles.caption}>Merchant</span>
          <input
            className={`${styles.input} ${styles.provider}`}
            value={merchant}
            placeholder="Unknown merchant"
            onChange={event => setMerchant(event.target.value)}
          />
        </label>

        <div className={styles.meta}>
          <div className={styles.field}>
            <label className={styles.control}>
              <span className={styles.caption}>Date</span>
              <input
                className={styles.input}
                type="datetime-local"
                value={occurredAt}
                onChange={event => {
                  setDateEdited(true)
                  setOccurredAt(event.target.value)
                }}
                {...marked('occurred-at-error', marks.occurredAt)}
              />
            </label>
            <Message id="occurred-at-error" text={marks.occurredAt} />
          </div>

          <div className={styles.field}>
            <label className={styles.control}>
              <span className={styles.caption}>Total amount</span>
              <input
                className={`${styles.input} ${styles.number}`}
                type="number"
                step="0.01"
                value={amount}
                onChange={event => setAmount(event.target.value)}
                {...marked('amount-error', marks.amount)}
              />
            </label>
            <Message id="amount-error" text={marks.amount} />
          </div>
        </div>
      </header>

      {hasAlert && (
        <div className={styles.alerts}>
          {failureReason !== null && (
            <p className={styles.failure} role="alert">
              {failureReason}
            </p>
          )}

          {failure !== null && (
            <p className={styles.failure} role="alert">
              {failure} {failureAction}
            </p>
          )}

          {/*
           * A refusal where both sides carry the exact invoice code, since that is the same receipt
           * (add-families, D5). Where a code was only read off print it may be misread, so it is a
           * warning and the user decides.
           */}
          {blocking !== null && (
            <p className={styles.failure} role="alert" data-testid="already-recorded">
              {recorderOf(blocking)} already recorded this receipt: {whenAndAmount(blocking)}.{' '}
              <Link to={`/purchases/${blocking.purchaseId}`}>Open that purchase</Link>
            </p>
          )}

          {appearing !== null && (
            <p className={styles.reasons} data-testid="already-recorded">
              <span>
                This receipt appears to be recorded already. {recorderOf(appearing)} recorded one
                with the same invoice: {whenAndAmount(appearing)}.{' '}
                <Link to={`/purchases/${appearing.purchaseId}`}>Open that purchase</Link>
              </span>
            </p>
          )}

          {question !== null && (
            <DuplicateQuestion
              match={question.match}
              isBusy={isConfirming}
              onSame={question.onSame}
              onDifferent={() => submit(question.onDifferent)}
            />
          )}

          {reasons.length > 0 && (
            <ul className={styles.reasons} data-testid="review-reasons">
              {reasons.map(reason => (
                <li key={reason}>{reason}</li>
              ))}
            </ul>
          )}

          {warnings.length > 0 && (
            <ul className={styles.reasons} data-testid="unseen-warnings">
              {warnings.map(warning => (
                <li key={warning}>{warning}</li>
              ))}
            </ul>
          )}
        </div>
      )}

      {marks.lines !== undefined && (
        <p className={styles.failure} role="alert" data-testid="lines-error">
          {marks.lines}
        </p>
      )}

      <ul className={styles.lines}>
        {lines.map((line, index) => (
          <li className={styles.line} key={line.key} data-testid="line">
            <div className={styles.lineHead}>
              <span className={styles.ordinal}>Line {index + 1}</span>

              <button
                className={styles.remove}
                type="button"
                onClick={() => setLines(current => current.filter(each => each.key !== line.key))}
              >
                Remove
              </button>
            </div>

            {(unsureOn.get(line.key)?.length ?? 0) > 0 && (
              <p className={styles.unsure} data-testid="low-confidence">
                Extraction was unsure of {unsureOn.get(line.key)?.join(', ')}.
              </p>
            )}

            <div className={`${styles.field} ${styles.span}`}>
              <label className={styles.control}>
                <span className={styles.caption}>Description</span>
                <input
                  className={styles.input}
                  value={line.description}
                  onChange={event => change(line.key, 'description', event.target.value)}
                  {...marked(
                    `line-${line.key}-description-error`,
                    marks.byLine.get(line.key)?.description,
                  )}
                />
              </label>
              <Message
                id={`line-${line.key}-description-error`}
                text={marks.byLine.get(line.key)?.description}
              />
            </div>

            <div className={styles.field}>
              <label className={styles.control}>
                <span className={styles.caption}>Amount</span>
                <input
                  className={`${styles.input} ${styles.number}`}
                  type="number"
                  step="0.01"
                  value={line.amount}
                  onChange={event => change(line.key, 'amount', event.target.value)}
                  {...marked(`line-${line.key}-amount-error`, marks.byLine.get(line.key)?.amount)}
                />
              </label>
              <Message
                id={`line-${line.key}-amount-error`}
                text={marks.byLine.get(line.key)?.amount}
              />
            </div>

            <div className={styles.field}>
              <label className={styles.control}>
                <span className={styles.caption}>Quantity</span>
                <input
                  className={`${styles.input} ${styles.number}`}
                  type="number"
                  step="0.001"
                  value={line.quantity}
                  onChange={event => change(line.key, 'quantity', event.target.value)}
                  onBlur={() => leaveQuantity(line.key)}
                  {...marked(
                    `line-${line.key}-quantity-error`,
                    marks.byLine.get(line.key)?.quantity,
                  )}
                />
              </label>
              <Message
                id={`line-${line.key}-quantity-error`}
                text={marks.byLine.get(line.key)?.quantity}
              />
            </div>

            <label className={styles.field}>
              <span className={styles.caption}>Category</span>
              <select
                className={styles.input}
                value={line.categoryCode}
                onChange={event => change(line.key, 'categoryCode', event.target.value)}
              >
                <option value="">Uncategorised</option>
                {categories.map(category => (
                  <option key={category.id} value={category.code}>
                    {category.name}
                  </option>
                ))}
              </select>
            </label>

            <div className={styles.field}>
              <label className={styles.control}>
                <span className={styles.caption}>Unit</span>
                <select
                  className={styles.input}
                  value={line.unitCode}
                  onChange={event => change(line.key, 'unitCode', event.target.value)}
                  {...marked(`line-${line.key}-unit-error`, marks.byLine.get(line.key)?.unitCode)}
                >
                  <option value="">None</option>
                  {units.map(unit => (
                    <option key={unit.id} value={unit.code}>
                      {unit.name}
                    </option>
                  ))}
                </select>
              </label>
              {line.unitInferred && <span className={styles.hint}>Guessed from the quantity</span>}
              <Message
                id={`line-${line.key}-unit-error`}
                text={marks.byLine.get(line.key)?.unitCode}
              />
            </div>
          </li>
        ))}
      </ul>

      <div className={styles.dock}>
        <Balance balance={lineBalance(edits)} />

        <button
          className={styles.add}
          type="button"
          onClick={() => setLines(current => [...current, emptyLine(nextKey.current++)])}
        >
          Add a line
        </button>

        {onCancel === undefined ? null : (
          <button className={styles.add} type="button" onClick={onCancel}>
            Cancel
          </button>
        )}

        <button
          className={styles.confirm}
          type="submit"
          disabled={isConfirming || blocking !== null}
        >
          {submitLabel}
        </button>
      </div>
    </form>
  )
}
