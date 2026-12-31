import assert from 'node:assert/strict'
import { test } from 'node:test'
import { area, contains, type Point } from '../src/masterplan/outline.ts'
import { traceAt, type Pixels } from '../src/masterplan/trace.ts'

const grass = [96, 140, 60]
const pink = [246, 200, 205]
const ink = [40, 30, 30]

/** A picture with slightly uneven colours, as JPEG and WebP leave them. */
function picture(colourAt: (x: number, y: number) => number[], size = 200): Pixels {
  const data = new Uint8ClampedArray(size * size * 4)
  let seed = 1
  for (let i = 0; i < size * size; i++) {
    const colour = colourAt(i % size, Math.floor(i / size))
    for (let c = 0; c < 3; c++) {
      seed = (seed * 16807) % 2147483647
      data[i * 4 + c] = colour[c] + (seed % 9) - 4
    }
    data[i * 4 + 3] = 255
  }
  return { data, width: size, height: size }
}
const box = (x: number, y: number, x0: number, y0: number, x1: number, y1: number) => x >= x0 && x < x1 && y >= y0 && y < y1

/** How much two shapes have in common, from 0 to 1. */
function overlap(outline: Point[], wanted: (x: number, y: number) => boolean, size = 200) {
  let both = 0
  let either = 0
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const [a, b] = [contains(outline, { x: x + 0.5, y: y + 0.5 }), wanted(x, y)]
      if (a && b) both++
      if (a || b) either++
    }
  }
  return both / either
}

const turned = (x: number, y: number) => {
  const [dx, dy] = [x - 100, y - 100]
  const [u, v] = [dx * Math.cos(0.5) + dy * Math.sin(0.5), dy * Math.cos(0.5) - dx * Math.sin(0.5)]
  return Math.abs(u) < 40 && Math.abs(v) < 22 && !(Math.abs(u) < 5 && v < -12)
}
/** A "1" and a wide bar, like the numbers on real plans. */
const digits = (x: number, y: number) => box(x, y, 97, 92, 101, 108) || box(x, y, 84, 98, 92, 101)

test('finds a turned building with a notch', () => {
  const [outline] = traceAt(picture((x, y) => (turned(x, y) ? pink : grass)), { x: 110, y: 104 })
  assert.ok(overlap(outline, turned) > 0.93)
  assert.ok(outline.length < 60)
})

test('ignores numbers printed on the building, even when one is clicked', () => {
  const image = picture((x, y) => (digits(x, y) ? ink : turned(x, y) ? pink : grass))
  for (const at of [{ x: 110, y: 104 }, { x: 99, y: 100 }, { x: 88, y: 99 }]) assert.ok(overlap(traceAt(image, at)[0], turned) > 0.93)
})

test('does not join a close neighbour of the same colour', () => {
  const left = (x: number, y: number) => box(x, y, 40, 70, 95, 130)
  const right = (x: number, y: number) => box(x, y, 101, 70, 160, 130)
  const [outline] = traceAt(picture((x, y) => (left(x, y) || right(x, y) ? pink : grass)), { x: 60, y: 100 })
  assert.ok(overlap(outline, left) > 0.93)
})

test('finds a dark building', () => {
  const dark = (x: number, y: number) => box(x, y, 60, 60, 140, 120)
  const [outline] = traceAt(picture((x, y) => (dark(x, y) ? [80, 55, 40] : [225, 225, 215])), { x: 100, y: 90 })
  assert.ok(overlap(outline, dark) > 0.95)
})

test('finds nothing on the background, a road or outside the picture', () => {
  const road = (x: number, y: number) => box(x, y, 10, 150, 190, 158) || box(x, y, 20, 20, 28, 158)
  const image = picture((x, y) => (road(x, y) ? [200, 200, 200] : turned(x, y) ? pink : grass))
  assert.deepEqual(traceAt(image, { x: 180, y: 20 }), [])
  assert.deepEqual(traceAt(image, { x: 100, y: 154 }), [])
  assert.deepEqual(traceAt(image, { x: 500, y: 20 }), [])
})

test('every outline offered is really different', () => {
  // A pale terrace belongs to the building only when the colour may differ more.
  const terrace = (x: number, y: number) => box(x, y, 140, 60, 170, 120)
  const image = picture((x, y) => (box(x, y, 60, 60, 140, 120) ? pink : terrace(x, y) ? [220, 222, 190] : grass))
  const sizes = traceAt(image, { x: 100, y: 90 }).map(area)
  assert.equal(sizes.length, 2)
  assert.ok(sizes[1] > sizes[0] * 1.2)
})
