import { formatAmount, formatMonth } from '../format/format'

import styles from './MonthHeader.module.css'

interface Props {
  total: number
}

/**
 * One figure, and deliberately only one. No breakdown, no comparison, no chart: nobody opened this
 * app to read them, and each would need the aggregation question answered before it could show
 * anything real (D1).
 *
 * Set as a receipt sets its total: a labelled line, the label left and the figure right on one
 * baseline, ruled off below (receipt-design-identity, D3).
 */
export function MonthHeader({ total }: Props) {
  const today = new Date()

  return (
    <header className={styles.header} data-testid="month-header">
      <span className={styles.month}>
        {formatMonth({ year: today.getFullYear(), month: today.getMonth() + 1 })}
      </span>
      <span className={styles.line}>
        <span className={styles.caption}>This month</span>
        <span className={styles.total}>{formatAmount(total)}</span>
      </span>
    </header>
  )
}
