import { describe, expect, it } from 'vitest'

import baseCss from './base.css?raw'
import { contrastRatio, paletteOf, type Scheme } from './contrast'

/**
 * Scenario from browser-client: "Contrast holds in both" (The client follows the device's colour
 * scheme). Every text pairing the screens use, against AA's 4.5:1 for body text.
 */
const AA = 4.5

const PAIRS: [foreground: string, background: string][] = [
  ['ink', 'page'],
  ['ink', 'surface'],
  ['ink-muted', 'page'],
  ['ink-muted', 'surface'],
  ['attention', 'attention-surface'],
  ['failure', 'page'],
  ['failure', 'surface'],
  ['accent-ink', 'accent'],
  ['accent-ink', 'failure'],
]

describe('The palette is measured as specified', () => {
  it('computes the WCAG ratio of black on white as 21', () => {
    expect(contrastRatio('#000000', '#ffffff')).toBeCloseTo(21, 5)
  })

  it('computes a colour against itself as 1', () => {
    expect(contrastRatio('#3b3f9e', '#3b3f9e')).toBeCloseTo(1, 5)
  })
})

describe.each<Scheme>(['light', 'dark'])('Contrast holds in both: the %s scheme', scheme => {
  const palette = paletteOf(baseCss, scheme)

  it('defines every colour the text pairings use', () => {
    const missing = [...new Set(PAIRS.flat())].filter(name => !palette.has(name))

    expect(missing).toEqual([])
  })

  it.each(PAIRS)('meets AA for %s on %s', (foreground, background) => {
    const ratio = contrastRatio(palette.get(foreground) ?? '', palette.get(background) ?? '')

    expect(ratio).toBeGreaterThanOrEqual(AA)
  })
})
