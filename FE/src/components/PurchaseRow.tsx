import { Link } from 'react-router'

import { formatAmount } from '../format/format'
import { accountName, merchantLabel } from '../labels/labels'
import type { MerchantView, PurchaseView } from '../api/types'

import styles from './PurchaseRow.module.css'

interface Props {
  purchase: PurchaseView
  merchants: MerchantView[]
}

function lineCount(count: number): string {
  return count === 1 ? '1 line' : `${count} lines`
}

/**
 * One entry, for recognising a purchase and opening it. The whole row is the link, so the thumb can
 * land anywhere on it, and it is reached and followed from the keyboard like any other link
 * (add-purchase-review-and-edit).
 */
export function PurchaseRow({ purchase, merchants }: Props) {
  return (
    <li>
      <Link to={`/purchases/${purchase.id}`} className={styles.row}>
        <div className={styles.identity}>
          <span className={styles.merchant}>{merchantLabel(purchase, merchants)}</span>
          {/* No day here: the heading above the row says it, once for the whole day. */}
          <span className={styles.detail}>
            <span>{lineCount(purchase.expenses.length)}</span>
            {purchase.hasReceiptImage || purchase.fiscal !== null ? <span>Receipt</span> : null}
            {purchase.isMine ? null : <span>{accountName(purchase.recordedBy)}</span>}
            {purchase.alsoRecordedBy === null ? null : (
              <span className={styles.twice}>Recorded twice</span>
            )}
          </span>
        </div>
        <span className={styles.amount}>{formatAmount(purchase.amount)}</span>
      </Link>
    </li>
  )
}
