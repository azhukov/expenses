import { Link } from 'react-router'

import styles from './ReviewBanner.module.css'

interface Props {
  count: number
}

/**
 * Present only when there is something to report. Where nothing needs review the banner is absent
 * entirely rather than showing a zero, because a zero is a thing to read and dismiss every time. It
 * leads to the review queue, because a count of unfinished work is only useful with a way to finish
 * it (add-purchase-review-and-edit).
 */
export function ReviewBanner({ count }: Props) {
  if (count === 0) {
    return null
  }

  return (
    <Link to="/review" className={styles.banner}>
      {count === 1 ? '1 receipt needs review' : `${count} receipts need review`}
      <span aria-hidden="true"> →</span>
    </Link>
  )
}
