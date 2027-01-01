import assert from 'node:assert/strict'
import { test } from 'node:test'
import { roomArea } from '../src/rooms.ts'

test('a room’s area comes from both sides', () => {
  assert.equal(roomArea(4.2, 3.8), 15.96)
  assert.equal(roomArea(1.1, 1.1), 1.21)
  for (const [l, w] of [[4, null], [null, 4], [0, 4], [4, -1], [NaN, 4]]) assert.equal(roomArea(l, w), null)
})
