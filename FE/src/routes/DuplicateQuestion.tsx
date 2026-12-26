import { useId } from 'react'

import type { RecordedPurchase } from '../api/types'
import { recorderOf, whenAndAmount } from '../capture/duplicates'

import styles from './DuplicateQuestion.module.css'

interface Props {
  match: RecordedPurchase
  isBusy: boolean
  onSame: () => void
  onDifferent: () => void
}

/**
 * Whether what is being saved is a purchase the family already has. Only the user can tell, so
 * neither answer is styled, focused or placed as the expected one: guessing "different" counts a
 * purchase twice, and guessing "same" loses one (add-families, D6).
 */
export function DuplicateQuestion({ match, isBusy, onSame, onDifferent }: Props) {
  const questionId = useId()

  return (
    <div role="group" aria-labelledby={questionId} className={styles.question}>
      <p role="alert">
        {recorderOf(match)} already recorded a purchase like this one: {whenAndAmount(match)}.
      </p>
      <p id={questionId} className={styles.asked}>
        Is it the same purchase?
      </p>
      <div className={styles.answers}>
        <button type="button" className={styles.answer} disabled={isBusy} onClick={onSame}>
          The same purchase
        </button>
        <button type="button" className={styles.answer} disabled={isBusy} onClick={onDifferent}>
          A different purchase
        </button>
      </div>
    </div>
  )
}
