import { area, contains, simplify, type Point } from './outline.ts'
import { outerEdge } from './trace.ts'

/** Cells along the longer side of the drawing. */
const detail = 640

/** A building's shape and the zone it belongs to, if any. */
export type Placed = { zone: string | null; points: Point[] }

export type Border = { zone: string; parts: Point[][]; adjusted: boolean }

/** The borders to show: the adjusted ones as they are, and one around the buildings for every other zone. Zones without either have none. */
export function allBorders(zones: string[], placed: Placed[], adjusted: Record<string, Point[]>, ratio: number): Border[] {
  const drawn = bordersOf(placed, ratio)
  return zones.flatMap((zone) => {
    const parts = adjusted[zone] ? [adjusted[zone]] : drawn.get(zone)
    return parts?.length ? [{ zone, parts, adjusted: !!adjusted[zone] }] : []
  })
}

export const largest = (parts: Point[][]) => parts.reduce((a, b) => (area(b) > area(a) ? b : a))

/** Each name once, with 9 before 10. */
export const sortZones = (zones: (string | null)[]) =>
  [...new Set(zones.filter((z) => z !== null))].sort((a, b) => a.localeCompare(b, undefined, { numeric: true }))

/**
 * Draws a border around the buildings of each zone. It follows bent zones, and between two zones it runs halfway between their buildings,
 * so borders never cover each other. A zone whose buildings are far apart, with another zone in between, gets several parts.
 * @param ratio The drawing's width divided by its height.
 */
export function bordersOf(placed: Placed[], ratio: number): Map<string, Point[][]> {
  const zones = [...new Set(placed.flatMap((p) => p.zone ?? []))]
  const result = new Map<string, Point[][]>()
  if (!zones.length) return result

  const [across, down] = ratio >= 1 ? [detail, Math.round(detail / ratio)] : [Math.round(detail * ratio), detail]
  // Lengths follow the size of the buildings, so a plan of villas and a plan of towers both look right.
  const sizes = placed.map((p) => Math.sqrt(area(p.points) * across * down)).sort((a, b) => a - b)
  const size = Math.max(3, sizes[sizes.length >> 1])
  const margin = Math.max(2, size * 0.35)

  // Which zone each cell is nearest to. Buildings without a zone keep their own ground.
  const pad = Math.ceil(margin) + 1
  const whole = { left: -pad, top: -pad, w: across + 2 * pad, h: down + 2 * pad }
  const owners = new Int16Array(whole.w * whole.h).fill(-1)
  placed.forEach((p) => paint(p.points, across, down, whole, (i) => (owners[i] = p.zone === null ? zones.length : zones.indexOf(p.zone))))
  const nearest = distances(owners, whole.w, whole.h).owner

  zones.forEach((zone, z) => {
    const mine = placed.filter((p) => p.zone === zone)
    // Gaps between buildings are filled by growing the buildings and shrinking the result again, in larger steps until the zone is in one piece.
    let parts: Point[][] = []
    for (let reach = size * 1.6, tries = 0; tries < 5; reach *= 1.5, tries++) {
      parts = around(mine, z, reach)
      if (parts.length === 1) break
    }
    result.set(zone, parts)
  })
  return result

  function around(mine: Placed[], z: number, reach: number): Point[][] {
    const all = mine.flatMap((p) => p.points)
    const edge = Math.ceil(reach) + 2
    const left = Math.floor(Math.min(...all.map((p) => p.x)) * across) - edge
    const top = Math.floor(Math.min(...all.map((p) => p.y)) * down) - edge
    const box = { left, top, w: Math.ceil(Math.max(...all.map((p) => p.x)) * across) + edge - left, h: Math.ceil(Math.max(...all.map((p) => p.y)) * down) + edge - top }
    const cells = new Int16Array(box.w * box.h).fill(-1)
    mine.forEach((p) => paint(p.points, across, down, box, (i) => (cells[i] = 0)))
    const grown = distances(cells, box.w, box.h).squared
    const outside = Int16Array.from(grown, (d) => (d <= reach ** 2 ? -1 : 0))
    const inward = distances(outside, box.w, box.h).squared
    const region = new Uint8Array(box.w * box.h)
    for (let y = 0; y < box.h; y++) {
      for (let x = 0; x < box.w; x++) {
        const [gx, gy] = [x + left - whole.left, y + top - whole.top]
        if (gx < 0 || gy < 0 || gx >= whole.w || gy >= whole.h || nearest[gy * whole.w + gx] !== z) continue
        const i = y * box.w + x
        if (inward[i] > (reach - margin) ** 2) region[i] = 1
      }
    }
    return pieces(region, box.w, box.h)
      .filter((piece) => cells.some((c, i) => c === 0 && piece[i]))
      .flatMap((piece) => {
        const outline = smooth(outerEdge(piece, box.w, box.h), Math.round(size * 0.4))
        const border = simplify(outline.map((p) => ({ x: clamp((p.x + left) / across), y: clamp((p.y + top) / down) })), 0.0012)
        return border ? [border] : []
      })
  }
}

type Box = { left: number; top: number; w: number; h: number }

/** Calls back for each cell a shape covers. */
function paint(points: Point[], across: number, down: number, box: Box, cell: (index: number) => void) {
  const xs = points.map((p) => Math.floor(p.x * across))
  const ys = points.map((p) => Math.floor(p.y * down))
  for (let y = Math.min(...ys); y <= Math.max(...ys); y++) {
    for (let x = Math.min(...xs); x <= Math.max(...xs); x++) {
      if (contains(points, { x: (x + 0.5) / across, y: (y + 0.5) / down })) cell((y - box.top) * box.w + x - box.left)
    }
  }
  // A shape thinner than a cell still counts.
  xs.forEach((x, i) => cell((ys[i] - box.top) * box.w + x - box.left))
}

/** The squared distance from every cell to the nearest marked one, and that one's mark. Works on columns first and then on rows. */
function distances(marks: Int16Array, w: number, h: number) {
  const far = (w + h) ** 2
  const vertical = new Float64Array(w * h)
  const mark = new Int16Array(w * h)
  for (let x = 0; x < w; x++) {
    const walk = (from: number, to: number, step: number, first: boolean) => {
      let last = -1
      for (let y = from; y !== to; y += step) {
        const i = y * w + x
        if (marks[i] >= 0) last = y
        const d = last < 0 ? far : (y - last) ** 2
        if (first || d < vertical[i]) {
          vertical[i] = d
          mark[i] = last < 0 ? -1 : marks[last * w + x]
        }
      }
    }
    walk(0, h, 1, true)
    walk(h - 1, -1, -1, false)
  }
  const squared = new Float64Array(w * h)
  const owner = new Int16Array(w * h)
  // Each cell of a row gives a parabola; the lowest one at a place is the nearest mark.
  const best = new Int32Array(w)
  const starts = new Float64Array(w + 1)
  for (let y = 0; y < h; y++) {
    const row = y * w
    let k = 0
    best[0] = 0
    starts[0] = -Infinity
    starts[1] = Infinity
    for (let x = 1; x < w; x++) {
      const meet = (b: number) => (vertical[row + x] + x * x - vertical[row + b] - b * b) / (2 * x - 2 * b)
      while (meet(best[k]) <= starts[k]) k--
      starts[k + 1] = meet(best[k])
      best[++k] = x
      starts[k + 1] = Infinity
    }
    k = 0
    for (let x = 0; x < w; x++) {
      while (starts[k + 1] < x) k++
      squared[row + x] = (x - best[k]) ** 2 + vertical[row + best[k]]
      owner[row + x] = mark[row + best[k]]
    }
  }
  return { squared, owner }
}

function pieces(region: Uint8Array, w: number, h: number): Uint8Array[] {
  const seen = new Uint8Array(w * h)
  const result: Uint8Array[] = []
  for (let start = 0; start < region.length; start++) {
    if (!region[start] || seen[start]) continue
    const piece = new Uint8Array(w * h)
    const open = [start]
    seen[start] = 1
    while (open.length) {
      const i = open.pop()!
      piece[i] = 1
      const x = i % w
      for (const next of [x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, i - w, i + w]) {
        if (next < 0 || next >= region.length || !region[next] || seen[next]) continue
        seen[next] = 1
        open.push(next)
      }
    }
    result.push(piece)
  }
  return result
}

/** Turns the steps of the cells into a flowing line. */
function smooth(points: Point[], reach: number): Point[] {
  const n = points.length
  return points.map((_, i) => {
    const near = Array.from({ length: 2 * reach + 1 }, (_, k) => points[(((i + k - reach) % n) + n) % n])
    return { x: near.reduce((s, p) => s + p.x, 0) / near.length, y: near.reduce((s, p) => s + p.y, 0) / near.length }
  })
}

const clamp = (n: number) => Math.min(1, Math.max(0, n))
