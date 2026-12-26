import { formatAmount, formatMonth } from '../format/format'

import styles from './MonthHeader.module.css'

interface Props {
  /** What the reader's own purchases this month come to. */
  own: number
  /** The reader's family and what everyone in it spent this month, or null outside one. */
  family: { name: string; total: number } | null
}

/**
 * One figure, and deliberately only one; for someone in a family it is the family's, with their own
 * share of it beneath in small (add-families, D11). No breakdown, no comparison, no chart: nobody opened this
 * app to read them, and each would need the aggregation question answered before it could show
 * anything real (D1).
 *
 * Set as a receipt sets its total: a labelled line, the label left and the figure right on one
 * baseline, ruled off below (receipt-design-identity, D3).
 */
export function MonthHeader({ own, family }: Props) {
  const today = new Date()

  return (
    <header className={styles.header} data-testid="month-header">
      <span className={styles.month}>
        {formatMonth({ year: today.getFullYear(), month: today.getMonth() + 1 })}
      </span>
      <span className={styles.line}>
        <span className={styles.caption}>{family?.name ?? 'This month'}</span>
        <span className={styles.total}>{formatAmount(family?.total ?? own)}</span>
      </span>
      {family === null ? null : (
        <span className={styles.share}>
          <span>Your share</span>
          <span className={styles.figure}>{formatAmount(own)}</span>
        </span>
      )}
    </header>
  )
}
