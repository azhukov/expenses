/**
 * Reading the palette out of `base.css` and measuring it, for the test beside this file. jsdom
 * resolves neither custom properties nor `prefers-color-scheme`, so the token values themselves are
 * what can be asserted on; the rendered result is a manual device check (receipt-design-identity,
 * D10).
 */

export type Scheme = 'light' | 'dark'

const DARK_BLOCK = /@media\s*\(prefers-color-scheme:\s*dark\)\s*\{\s*:root\s*\{([^}]*)\}/

const TOKEN = /--colour-([a-z-]+):\s*(#[0-9a-fA-F]{6})\b/g

/** The first `:root { … }` block, which holds the light palette. */
function lightBlock(css: string): string {
  return /:root\s*\{([^}]*)\}/.exec(css)?.[1] ?? ''
}

/** Each `--colour-*` token a scheme defines, by name without the prefix: `ink`, `ink-muted`. */
export function paletteOf(css: string, scheme: Scheme): Map<string, string> {
  const block = scheme === 'light' ? lightBlock(css) : (DARK_BLOCK.exec(css)?.[1] ?? '')

  return new Map([...block.matchAll(TOKEN)].map(([, name, hex]) => [name, hex.toLowerCase()]))
}

function channel(value: number): number {
  const srgb = value / 255

  return srgb <= 0.03928 ? srgb / 12.92 : ((srgb + 0.055) / 1.055) ** 2.4
}

/** WCAG 2 relative luminance of a `#rrggbb` colour. */
export function luminance(hex: string): number {
  const [r, g, b] = [1, 3, 5].map(at => channel(Number.parseInt(hex.slice(at, at + 2), 16)))

  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

/** WCAG 2 contrast ratio between two `#rrggbb` colours, from 1 to 21. */
export function contrastRatio(a: string, b: string): number {
  const [lighter, darker] = [luminance(a), luminance(b)].sort((x, y) => y - x)

  return (lighter + 0.05) / (darker + 0.05)
}
