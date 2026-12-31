import { area, type Point } from './outline.ts'
import { traceAt } from './trace.ts'

/**
 * The drawing as pixels, to find buildings by their colour. Nothing leaves the browser.
 * Vector drawings work too, for buildings that are part of a picture inside the file.
 */
export type Picture = { image: HTMLImageElement; width: number; height: number; canvas?: HTMLCanvasElement }

const longSide = 4000 // The largest picture the server keeps.

/** @param ratio Width divided by height. A vector drawing has no size of its own. */
export async function loadPicture(url: string, isSvg: boolean, ratio: number): Promise<Picture> {
  const image = new Image()
  image.src = url
  await image.decode()
  if (!isSvg) return { image, width: image.naturalWidth, height: image.naturalHeight }
  return { image, width: Math.round(Math.min(longSide, longSide * ratio)), height: Math.round(Math.min(longSide, longSide / ratio)) }
}

/** Outlines at a point, the likeliest first. All positions are from 0 to 1. */
export function outlinesIn(picture: Picture, at: Point): Point[][] {
  const { width, height } = picture
  try {
    if (!picture.canvas) {
      const canvas = document.createElement('canvas')
      canvas.width = width
      canvas.height = height
      canvas.getContext('2d', { willReadFrequently: true })!.drawImage(picture.image, 0, 0, width, height)
      picture.canvas = canvas
    }
    // Most buildings are small. Only a large one needs a wider look, at half the size to stay quick.
    const found = around(picture.canvas, at, 250, 1)
    return found.length ? found : around(picture.canvas, at, 800, 0.5)
  } catch {
    return [] // The browser cannot read the pixels, for example because memory ran out. Corners can still be drawn.
  }
}

function around(source: HTMLCanvasElement, at: Point, reach: number, scale: number): Point[][] {
  const { width, height } = source
  const left = Math.max(0, Math.round(at.x * width) - reach)
  const top = Math.max(0, Math.round(at.y * height) - reach)
  const w = Math.min(width - left, reach * 2)
  const h = Math.min(height - top, reach * 2)
  let context = source.getContext('2d')!
  if (scale !== 1) {
    const smaller = document.createElement('canvas')
    smaller.width = Math.max(1, Math.round(w * scale))
    smaller.height = Math.max(1, Math.round(h * scale))
    context = smaller.getContext('2d')!
    context.drawImage(source, left, top, w, h, 0, 0, smaller.width, smaller.height)
  }
  const pixels = scale === 1 ? context.getImageData(left, top, w, h) : context.getImageData(0, 0, context.canvas.width, context.canvas.height)
  return traceAt(pixels, { x: (at.x * width - left) * scale, y: (at.y * height - top) * scale })
    .map((outline) => outline.map((p) => ({ x: (left + p.x / scale) / width, y: (top + p.y / scale) / height })))
    .filter((outline) => area(outline) >= 0.00002 && area(outline) <= 0.05) // Specks and backgrounds.
}
