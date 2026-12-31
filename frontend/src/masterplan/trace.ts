import { area, simplify, type Point } from './outline.ts'

/** RGBA pixels, as a canvas gives them. */
export type Pixels = { data: Uint8ClampedArray; width: number; height: number }

/** How far a pixel's colour may be from the building's, the best value first. The others are for "Try another outline". */
const tolerances = [30, 42, 56, 20]
const minArea = 150

/**
 * Finds the outline of the area with one colour around a point of a picture, the likeliest first. Positions are in pixels.
 * Buildings on sales drawings are usually flat shapes, with numbers printed on them and trees or shadows at their edges.
 */
export function traceAt(image: Pixels, at: Point): Point[][] {
  const { width, height } = image
  const [x, y] = [Math.floor(at.x), Math.floor(at.y)]
  if (x < 0 || y < 0 || x >= width || y >= height) return []
  const colour = colourNear(image, x, y)
  const found: Point[][] = []
  for (const tolerance of tolerances) {
    let mask: Uint8Array = similar(image, colour, tolerance)
    // Cuts thin links to the surroundings, then closes thin lines that cross the building.
    mask = grow(shrink(mask, width, height, 1), width, height, 1)
    mask = shrink(grow(mask, width, height, 2), width, height, 2)
    const region = fill(mask, width, height, x, y)
    if (!region) continue
    const edge = outerEdge(region, width, height)
    if (!looksBuilt(edge)) continue
    const outline = simplify(edge, 1.3)
    if (outline && !found.some((other) => Math.abs(area(other) / area(outline) - 1) < 0.04)) found.push(outline)
  }
  return found
}

/** The commonest colour near a point. Light colours are preferred, because the point may be on a dark number or line. */
function colourNear({ data, width, height }: Pixels, x: number, y: number) {
  const groups = new Map<number, number[]>()
  let total = 0
  let lights = 0
  for (let j = Math.max(0, y - 6); j <= Math.min(height - 1, y + 6); j++) {
    for (let i = Math.max(0, x - 6); i <= Math.min(width - 1, x + 6); i++) {
      const p = (j * width + i) * 4
      const [r, g, b] = [data[p], data[p + 1], data[p + 2]]
      const light = r * 0.3 + g * 0.59 + b * 0.11 >= 115
      const key = ((light ? 1 : 0) << 12) | ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4)
      const group = groups.get(key) ?? [0, 0, 0, 0]
      group[0]++
      group[1] += r
      group[2] += g
      group[3] += b
      groups.set(key, group)
      total++
      if (light) lights++
    }
  }
  const useLight = lights >= total / 5
  let best = [0, 0, 0, 0]
  for (const [key, group] of groups) if (group[0] > best[0] && (!useLight || key >> 12)) best = group
  return best.slice(1).map((sum) => sum / best[0])
}

function similar({ data, width, height }: Pixels, [r, g, b]: number[], tolerance: number) {
  const mask = new Uint8Array(width * height)
  for (let i = 0; i < mask.length; i++) {
    const p = i * 4
    if ((data[p] - r) ** 2 + (data[p + 1] - g) ** 2 + (data[p + 2] - b) ** 2 <= tolerance ** 2) mask[i] = 1
  }
  return mask
}

const grow = (mask: Uint8Array, w: number, h: number, steps: number) => spread(mask, w, h, steps, 1)
const shrink = (mask: Uint8Array, w: number, h: number, steps: number) => spread(mask, w, h, steps, 0)

/** Every second step also goes diagonally, which keeps corners from turning into points. */
function spread(mask: Uint8Array, w: number, h: number, steps: number, value: 0 | 1) {
  for (let step = 0; step < steps; step++) {
    const next = mask.slice()
    for (let y = 0; y < h; y++) {
      for (let x = 0; x < w; x++) {
        const i = y * w + x
        if (mask[i] === value) continue
        const [left, right, up, down] = [x > 0, x < w - 1, y > 0, y < h - 1]
        if ((left && mask[i - 1] === value) || (right && mask[i + 1] === value) || (up && mask[i - w] === value) || (down && mask[i + w] === value)
          || (step % 2 && ((up && left && mask[i - w - 1] === value) || (up && right && mask[i - w + 1] === value) || (down && left && mask[i + w - 1] === value) || (down && right && mask[i + w + 1] === value)))) next[i] = value
      }
    }
    mask = next
  }
  return mask
}

/** The connected area at a point, or nothing if it goes on past the picture. */
function fill(mask: Uint8Array, w: number, h: number, x: number, y: number) {
  let start = -1
  let nearest = Infinity
  for (let j = Math.max(0, y - 8); j <= Math.min(h - 1, y + 8); j++) {
    for (let i = Math.max(0, x - 8); i <= Math.min(w - 1, x + 8); i++) {
      const away = (i - x) ** 2 + (j - y) ** 2
      if (mask[j * w + i] && away < nearest) [start, nearest] = [j * w + i, away]
    }
  }
  if (start < 0) return null
  const region = new Uint8Array(w * h)
  const open = [start]
  region[start] = 1
  while (open.length) {
    const i = open.pop()!
    const column = i % w
    if (column === 0 || column === w - 1 || i < w || i >= w * (h - 1)) return null
    for (const next of [i - 1, i + 1, i - w, i + w]) {
      if (!mask[next] || region[next]) continue
      region[next] = 1
      open.push(next)
    }
  }
  return region
}

/** Walks once around the outside of an area, so holes left by printed numbers disappear. */
export function outerEdge(region: Uint8Array, w: number, h: number): Point[] {
  const first = region.indexOf(1)
  const start = { x: first % w, y: Math.floor(first / w) }
  const inside = (x: number, y: number) => x >= 0 && y >= 0 && x < w && y < h && region[y * w + x] === 1
  // Right, down, left, up. The area stays on the right-hand side.
  const moves = [[1, 0], [0, 1], [-1, 0], [0, -1]]
  const ahead = [[0, -1], [0, 0], [-1, 0], [-1, -1]] // The pixel ahead on the left; the one on the right is the next in the list.
  const points: Point[] = []
  let { x, y } = start
  let way = 0
  do {
    const [dx, dy] = moves[way]
    points.push({ x, y })
    x += dx
    y += dy
    const [left, right] = [ahead[way], ahead[(way + 1) % 4]]
    if (!inside(x + right[0], y + right[1])) way = (way + 1) % 4
    else if (inside(x + left[0], y + left[1])) way = (way + 3) % 4
  } while (x !== start.x || y !== start.y || way !== 0)
  return points
}

/** Roads and patches of grass are long or ragged. Even a building with many corners is much more compact. */
function looksBuilt(edge: Point[]) {
  const size = area(edge)
  return size >= minArea && edge.length ** 2 / size < 170 && size / area(hull(edge)) > 0.45
}

function hull(points: Point[]): Point[] {
  const sorted = [...points].sort((a, b) => a.x - b.x || a.y - b.y)
  const half = (list: Point[]) => {
    const result: Point[] = []
    for (const p of list) {
      while (result.length > 1) {
        const [a, b] = result.slice(-2)
        if ((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) > 0) break
        result.pop()
      }
      result.push(p)
    }
    return result.slice(0, -1)
  }
  return [...half(sorted), ...half(sorted.reverse())]
}
