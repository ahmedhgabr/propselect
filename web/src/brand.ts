import type { CSSProperties } from 'react'

const channels = (color: string) => [1, 3, 5].map((i) => parseInt(color.slice(i, i + 2), 16))

/** How light a colour looks, from 0 to 1, as WCAG defines it. */
function luminance(color: string) {
  const [r, g, b] = channels(color).map((c) => (c / 255 <= 0.04045 ? c / 255 / 12.92 : ((c / 255 + 0.055) / 1.055) ** 2.4))
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

/**
 * Styles for a page in a developer's colour. Text on it is black or white, whichever is easier to read.
 * One of the two always reaches a contrast of 4.5, so every colour is usable.
 */
export function brandStyle(color: string | null): CSSProperties | undefined {
  if (!color || !/^#[0-9a-f]{6}$/i.test(color)) return undefined
  const light = luminance(color)
  const white = 1.05 / (light + 0.05) >= (light + 0.05) / 0.05
  const hover = channels(color).map((c) => Math.round(white ? c * 0.8 : c + (255 - c) * 0.35))
  return {
    '--brand': color,
    '--on-brand': white ? '#fff' : '#000',
    '--brand-hover': `rgb(${hover.join(' ')})`,
    // A pale button would disappear on a white page.
    '--brand-edge': 1.05 / (light + 0.05) < 3 ? 'inset 0 0 0 1px #0000008c' : 'none',
  } as CSSProperties
}
