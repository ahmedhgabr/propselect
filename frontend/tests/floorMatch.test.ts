import assert from 'node:assert/strict'
import { test } from 'node:test'
import { matchUnits } from '../src/admin/floorMatch.ts'

const units = (...numbers: string[]) => numbers.map((number) => ({ id: number, number }))
const match = (from: number, source: string[], to: number, target: string[], marked = source) => matchUnits(units(...marked), from, units(...source), units(...target), to)

test('the floor at the start of the number changes', () => {
  assert.deepEqual(match(1, ['101', '102'], 2, ['202', '201']), { 101: '201', 102: '202' })
  assert.deepEqual(match(9, ['901', '902'], 10, ['1001', '1002']), { 901: '1001', 902: '1002' })
  assert.deepEqual(match(1, ['A-101'], 3, ['A-301', 'B-301']), { 'A-101': 'A-301' })
})

test('a ground floor has its own way of numbering', () => {
  assert.deepEqual(match(0, ['G01', 'G02'], 1, ['101', '102', '103']), { G01: '101', G02: '102' })
  assert.deepEqual(match(0, ['001'], 1, ['101']), { '001': '101' })
})

test('numbers that run on through the building match by order', () => {
  assert.deepEqual(match(1, ['1', '2', '3', '4'], 2, ['5', '6', '7', '8'], ['2', '4']), { 2: '6', 4: '8' })
  const first = Array.from({ length: 12 }, (_, i) => String(i + 1))
  const second = first.map((n) => String(Number(n) + 12))
  assert.deepEqual(match(1, first, 2, second), Object.fromEntries(first.map((n, i) => [n, second[i]])))
})

test('a unit without a twin is left for the person to match', () => {
  assert.deepEqual(match(1, ['101', '102', '103'], 2, ['201', '202']), { 101: '201', 102: '202' })
  assert.deepEqual(match(1, ['1', '2', '3'], 2, ['4', '5']), {})
})
