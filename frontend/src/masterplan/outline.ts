export type Point = { x: number; y: number }

const samples = 800

/**
 * Finds the outlines under a point of an SVG drawing, the likeliest building first. The drawing sits in a sandboxed frame where scripts cannot
 * run, so its shapes are measured without ever becoming part of our page. All positions are from 0 to 1.
 */
export function outlinesAt(frame: HTMLIFrameElement, at: Point): Point[][] {
  const doc = frame.contentDocument
  const w = frame.clientWidth
  const h = frame.clientHeight
  if (!doc || !w || !h) return []
  const found: Point[][] = []
  let best = 0
  for (const element of doc.elementsFromPoint(at.x * w, at.y * h)) {
    // Elements belong to the frame, so instanceof with this page's classes would always be false.
    if (!('getTotalLength' in element)) continue
    let points = measured.get(element)
    if (points === undefined) measured.set(element, (points = outlineOf(element as SVGGeometryElement, w, h)))
    // Skip backgrounds and specks, and lines such as roads, whose click is on the stroke and not inside.
    if (!points || area(points) > 0.4 || area(points) < 0.00002 || !contains(points, at)) continue
    found.push(points)
    // A lift or water tank drawn on a roof is far smaller than the building under it, so the building is likelier.
    // A villa on a garden block looks the same, which is why large outlines are left for the person to choose.
    if (area(points) > area(found[best]) * 6 && area(points) < 0.05) best = found.length - 1
  }
  return [...found.slice(best), ...found.slice(0, best)]
}

/** Measuring a long path is slow, and the pointer asks for the same ones many times. */
const measured = new WeakMap<Element, Point[] | null>()

function outlineOf(element: SVGGeometryElement, w: number, h: number): Point[] | null {
  const matrix = element.getScreenCTM()
  if (!matrix) return null
  const place = (x: number, y: number) => {
    const p = new DOMPoint(x, y).matrixTransform(matrix)
    return { x: clamp(p.x / w), y: clamp(p.y / h) }
  }
  if (element.tagName === 'rect') {
    const r = element as SVGRectElement
    const [x, y, rw, rh] = [r.x, r.y, r.width, r.height].map((v) => v.baseVal.value)
    return [place(x, y), place(x + rw, y), place(x + rw, y + rh), place(x, y + rh)]
  }
  if (element.tagName === 'polygon' || element.tagName === 'polyline') {
    return simplify([...(element as SVGPolygonElement).points].map((p) => place(p.x, p.y)))
  }
  const length = element.getTotalLength()
  if (!length) return null
  // One path can hold several separate outlines. A jump longer than a step starts the next one; the largest wins.
  const step = length / samples
  const parts: Point[][] = [[]]
  let last: DOMPoint | null = null
  for (let i = 0; i <= samples; i++) {
    const p = element.getPointAtLength(i * step)
    if (last && Math.hypot(p.x - last.x, p.y - last.y) > step * 1.5) parts.push([])
    parts[parts.length - 1].push(place(p.x, p.y))
    last = p
  }
  return simplify(parts.reduce((a, b) => (area(b) > area(a) ? b : a)))
}

const clamp = (n: number) => Math.min(1, Math.max(0, n))

export function area(points: Point[]) {
  return Math.abs(points.reduce((sum, p, i) => {
    const q = points[(i + 1) % points.length]
    return sum + p.x * q.y - q.x * p.y
  }, 0)) / 2
}

export function contains(points: Point[], at: Point) {
  let inside = false
  points.forEach((p, i) => {
    const q = points[(i + 1) % points.length]
    if (p.y > at.y !== q.y > at.y && at.x < ((q.x - p.x) * (at.y - p.y)) / (q.y - p.y) + p.x) inside = !inside
  })
  return inside
}

/** Where to put a building's label: the middle of the shape, or for L and U shapes the roomiest place inside it. */
export function labelPoint(points: Point[], ratio: number): Point {
  const xs = points.map((p) => p.x)
  const ys = points.map((p) => p.y)
  const [x, y, w, h] = [Math.min(...xs), Math.min(...ys), Math.max(...xs) - Math.min(...xs), Math.max(...ys) - Math.min(...ys)]
  const middle = { x: x + w / 2, y: y + h / 2 }
  if (contains(points, middle)) return middle
  let best = middle
  let room = 0
  for (let i = 1; i < 24; i++) {
    for (let j = 1; j < 24; j++) {
      const at = { x: x + (w * i) / 24, y: y + (h * j) / 24 }
      if (!contains(points, at)) continue
      const edge = Math.min(...points.map((p, n) => toEdge(at, p, points[(n + 1) % points.length], ratio)))
      if (edge > room) [best, room] = [at, edge]
    }
  }
  return best
}

/** The largest text that stays inside a shape, as a part of the drawing's width. Plans with hundreds of buildings need small labels. */
export function labelSize(points: Point[], label: string) {
  return widthOf(points) / Math.max(2, label.length * 0.62)
}

export function widthOf(points: Point[]) {
  const xs = points.map((p) => p.x)
  return Math.max(...xs) - Math.min(...xs)
}

/** Distance from a point to an edge. Widths are scaled so that both directions use the same unit. */
function toEdge(at: Point, a: Point, b: Point, ratio: number) {
  const [dx, dy, px, py] = [(b.x - a.x) * ratio, b.y - a.y, (at.x - a.x) * ratio, at.y - a.y]
  const t = clamp((px * dx + py * dy) / (dx * dx + dy * dy || 1))
  return Math.hypot(px - t * dx, py - t * dy)
}

/** Drops points that hardly change the outline, so a curve has a handful of corners to adjust instead of hundreds. */
export function simplify(points: Point[], tolerance = 0.001): Point[] | null {
  const first = points[0]
  const open = points.filter((p, i) => i === 0 || Math.hypot(p.x - points[i - 1].x, p.y - points[i - 1].y) > 1e-6)
  while (open.length > 1 && Math.hypot(open[open.length - 1].x - first.x, open[open.length - 1].y - first.y) < 1e-3) open.pop()
  if (open.length < 3) return null
  // Split the loop at the point farthest from the start, because the method below needs two different ends.
  const far = open.reduce((best, p, i) => (distance(p, first) > distance(open[best], first) ? i : best), 0)
  for (;; tolerance *= 1.5) {
    const result = [...reduce(open.slice(0, far + 1), tolerance).slice(0, -1), ...reduce([...open.slice(far), first], tolerance).slice(0, -1)]
    if (result.length <= 60) return result.length >= 3 ? result : null
  }
}

const distance = (a: Point, b: Point) => Math.hypot(a.x - b.x, a.y - b.y)

function reduce(points: Point[], tolerance: number): Point[] {
  if (points.length < 3) return points
  const [a, b] = [points[0], points[points.length - 1]]
  const length = distance(a, b) || 1e-9
  let worst = 0
  let index = 0
  for (let i = 1; i < points.length - 1; i++) {
    const p = points[i]
    const off = Math.abs((b.x - a.x) * (a.y - p.y) - (a.x - p.x) * (b.y - a.y)) / length
    if (off > worst) [worst, index] = [off, i]
  }
  if (worst <= tolerance) return [a, b]
  return [...reduce(points.slice(0, index + 1), tolerance).slice(0, -1), ...reduce(points.slice(index), tolerance)]
}
