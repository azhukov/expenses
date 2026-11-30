import { useCategories, useUnits } from '../api/queries'

import { CaptureReviewForm, type ReviewProps } from './CaptureReviewForm'

/**
 * Holds the review back until the units and categories are there. The form seeds its lines once and
 * addresses both by code, so opening it early left every line without the unit it came with. Both
 * are waited for although a category is optional: going on without would drop one silently
 * (fix-review-unit-defaults, D3).
 *
 * Asked of the data before anything else: a list read earlier still serves when reading it again
 * fails (D2). The capture is held by the screen above, so waiting and retrying never lose it.
 */
export function CaptureReview(props: ReviewProps) {
  const categories = useCategories()
  const units = useUnits()

  if (categories.data !== undefined && units.data !== undefined) {
    return <CaptureReviewForm {...props} categories={categories.data} units={units.data} />
  }

  const missing = [categories, units].filter(query => query.data === undefined)

  if (missing.some(query => query.isError)) {
    return (
      <>
        <p role="alert">The units and categories could not be loaded.</p>
        <button
          type="button"
          onClick={() => {
            for (const query of missing) {
              void query.refetch()
            }
          }}
        >
          Try again
        </button>
      </>
    )
  }

  return <p role="status">Preparing the review…</p>
}
