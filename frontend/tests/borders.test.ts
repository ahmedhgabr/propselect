import assert from 'node:assert/strict'
import { test } from 'node:test'
import { allBorders, bordersOf, sortZones, type Placed } from '../src/masterplan/borders.ts'
import { area, contains, type Point } from '../src/masterplan/outline.ts'

const house = (zone: string | null, x: number, y: number, size = 0.03): Placed => ({ zone, points: [{ x, y }, { x: x + size, y }, { x: x + size, y: y + size }, { x, y: y + size }] })
/** Houses side by side. */
const row = (zone: string | null, x: number, y: number, count: number, step = 0.045) => Array.from({ length: count }, (_, i) => house(zone, x + i * step, y))
const inside = (parts: Point[][], p: Point) => parts.some((part) => contains(part, p))

function check(placed: Placed[], ratio = 1.5) {
  const borders = bordersOf(placed, ratio)
  for (const p of placed)
    if (p.zone !== null) for (const corner of p.points) assert.ok(inside(borders.get(p.zone)!, corner), `a building of ${p.zone} sticks out`)
  for (let i = 0; i < 10_000; i++) {
    const at = { x: ((i % 100) + 0.5) / 100, y: (Math.floor(i / 100) + 0.5) / 100 }
    const over = [...borders].filter(([, parts]) => inside(parts, at)).map(([zone]) => zone)
    assert.ok(over.length < 2, `${over} overlap`)
  }
  return borders
}

test('neighbouring zones each get one border around all their buildings, without overlap', () => {
  const borders = check([...row('91', 0.1, 0.2, 6), ...row('91', 0.1, 0.27, 6), ...row('92', 0.42, 0.2, 6), ...row('92', 0.42, 0.27, 6), ...row(null, 0.1, 0.34, 6)])
  assert.deepEqual([...borders.values()].map((parts) => parts.length), [1, 1])
})

test('a border follows a zone that bends around another', () => {
  const borders = check([...row('A', 0.1, 0.1, 10), ...[1, 2, 3, 4, 5, 6].map((i) => house('A', 0.1, 0.1 + i * 0.07)), ...row('B', 0.3, 0.35, 5)])
  assert.equal(borders.get('A')!.length, 1)
  assert.ok(!inside(borders.get('A')!, { x: 0.4, y: 0.38 }))
})

test('a zone on both sides of another gets two parts', () => {
  const borders = check([...row('A', 0.05, 0.4, 3), ...[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11].map((i) => house('B', 0.45, 0.02 + i * 0.08)), ...row('A', 0.8, 0.4, 3)])
  assert.equal(borders.get('A')!.length, 2)
})

test('an adjusted border stays as it is, and zones without buildings on the plan have none', () => {
  const mine = [{ x: 0.7, y: 0.7 }, { x: 0.9, y: 0.7 }, { x: 0.9, y: 0.9 }]
  const borders = allBorders(['91', '92', '93'], [house('91', 0.2, 0.2), house('92', 0.4, 0.2)], { 92: mine }, 1)
  assert.deepEqual(borders.map((b) => [b.zone, b.adjusted]), [['91', false], ['92', true]])
  assert.equal(borders[1].parts[0], mine)
  assert.ok(area(borders[0].parts[0]) > 0.0009)
  assert.equal(bordersOf([house(null, 0.1, 0.1)], 1).size, 0)
})

test('zones are in the order people count in', () => assert.deepEqual(sortZones(['10', '9', null, '9', 'A2', 'A10']), ['9', '10', 'A2', 'A10']))
