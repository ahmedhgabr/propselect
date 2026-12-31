import type { Point } from './outline.ts'

/** The balance point of a shape. It stays in place when the shape turns. */
export function middle(points: Point[]): Point {
  let [size, x, y] = [0, 0, 0]
  points.forEach((p, i) => {
    const q = points[(i + 1) % points.length]
    const part = p.x * q.y - q.x * p.y
    size += part
    x += (p.x + q.x) * part
    y += (p.y + q.y) * part
  })
  if (Math.abs(size) > 1e-9) return { x: x / size / 3, y: y / size / 3 }
  return { x: points.reduce((s, p) => s + p.x, 0) / points.length, y: points.reduce((s, p) => s + p.y, 0) / points.length }
}

/** Moves a shape, stopping at the edge of the plan so it never changes form. */
export function moveBy(points: Point[], x: number, y: number): Point[] {
  const [xs, ys] = [points.map((p) => p.x), points.map((p) => p.y)]
  const dx = Math.max(-Math.min(...xs), Math.min(1 - Math.max(...xs), x))
  const dy = Math.max(-Math.min(...ys), Math.min(1 - Math.max(...ys), y))
  return points.map((p) => ({ x: p.x + dx, y: p.y + dy }))
}

export function moveTo(points: Point[], at: Point): Point[] {
  const from = middle(points)
  return moveBy(points, at.x - from.x, at.y - from.y)
}

/** @param ratio Width divided by height. Without it, a turned shape on a wide plan would be stretched. */
export function turn(points: Point[], degrees: number, ratio: number): Point[] {
  const c = middle(points)
  const [sin, cos] = [Math.sin((degrees * Math.PI) / 180), Math.cos((degrees * Math.PI) / 180)]
  return points.map((p) => {
    const [x, y] = [(p.x - c.x) * ratio, p.y - c.y]
    return { x: c.x + (x * cos - y * sin) / ratio, y: c.y + x * sin + y * cos }
  })
}

export function flip(points: Point[]): Point[] {
  const c = middle(points)
  return points.map((p) => ({ x: 2 * c.x - p.x, y: p.y }))
}

export const fits = (points: Point[]) => points.every((p) => p.x >= -1e-9 && p.x <= 1 + 1e-9 && p.y >= -1e-9 && p.y <= 1 + 1e-9)
