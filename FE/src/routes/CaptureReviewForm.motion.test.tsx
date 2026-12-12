import { describe, expect, it } from 'vitest'

import css from './CaptureReviewForm.module.css?raw'

/**
 * Scenario from browser-client: "Reduced motion is requested" (The client respects a request for
 * reduced motion). jsdom evaluates no media query and runs no animation, so what is held is the
 * stylesheet's shape: every animation or transition is declared inside a
 * `prefers-reduced-motion: no-preference` block, so a device asking for reduced motion never matches
 * one at all (receipt-design-identity, D6, D10).
 */
const MOTION = /^\s*(animation|transition)(-[a-z-]+)?\s*:/

const NO_PREFERENCE = /@media[^{]*prefers-reduced-motion:\s*no-preference/

/** Each motion declaration, with whether it sits inside a no-preference block. */
function motionDeclarations(sheet: string): { declaration: string; guarded: boolean }[] {
  const found: { declaration: string; guarded: boolean }[] = []
  const blocks: boolean[] = []
  let pending = ''

  for (const character of sheet.replace(/\/\*[\s\S]*?\*\//g, '')) {
    if (character === '{') {
      blocks.push(NO_PREFERENCE.test(pending))
      pending = ''
    } else if (character === '}') {
      blocks.pop()
      pending = ''
    } else if (character === ';') {
      if (MOTION.test(pending)) {
        found.push({ declaration: pending.trim(), guarded: blocks.includes(true) })
      }
      pending = ''
    } else {
      pending += character
    }
  }

  return found
}

describe('Reduced motion is requested', () => {
  it('declares every animation and transition only for a device with no motion preference', () => {
    const unguarded = motionDeclarations(css).filter(each => !each.guarded)

    expect(unguarded).toEqual([])
  })

  it('finds an unguarded transition, and passes a guarded one', () => {
    expect(motionDeclarations('.a { transition: opacity 1s; }')).toEqual([
      { declaration: 'transition: opacity 1s', guarded: false },
    ])
    expect(
      motionDeclarations(
        '@media (prefers-reduced-motion: no-preference) { .a { animation: fade 1s; } }',
      ),
    ).toEqual([{ declaration: 'animation: fade 1s', guarded: true }])
  })
})
