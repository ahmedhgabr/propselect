import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { Unit } from '../src/api/types.ts'
import { areaChoices, cheapestFirst, fits, isSearching, priceRange, readSearch, searchForBuilding, searchForProject } from '../src/search.ts'

const unit = (change: Partial<Unit> = {}): Unit => ({ number: '1', floor: 0, type: { en: 'Flat', ar: 'شقة' }, area: 120, bedrooms: 2, bathrooms: 1, status: 'available', price: 5_000_000, ...change })
const q = (s: string) => new URLSearchParams(s)
const matches = (u: Unit, s: string) => fits(u, readSearch(q(s)))

test('a unit must meet every choice', () => {
  assert.ok(matches(unit(), ''))
  assert.ok(matches(unit(), 'beds=2&max=5000000&area=120&type=Flat'))
  for (const s of ['beds=3', 'max=4999999', 'area=121', 'type=Villa', 'beds=2&max=1']) assert.ok(!matches(unit(), s), s)
  assert.ok(matches(unit({ bedrooms: 0 }), 'beds=0'))
  assert.ok(!matches(unit({ price: null }), 'max=9000000'), 'an unknown price may be over budget')
})

test('nonsense in an address is ignored', () => {
  assert.ok(!isSearching(readSearch(q('beds=abc&max=&area=-5&type=&floor=2'))))
})

test('cheapest first, unknown prices last', () => {
  const list = [unit({ number: 'sold', price: null, status: 'sold' }), unit({ number: 'ask', price: null }), unit({ number: 'b', price: 2 }), unit({ number: 'a', price: 1 }), unit({ number: 'b2', price: 2 })]
  assert.deepEqual(cheapestFirst(list).map((u) => u.number), ['a', 'b', 'b2', 'ask', 'sold'])
})

test('a search follows the buyer into a building and back', () => {
  for (const s of ['', '?beds=3&max=8000000', '?area=150&type=Flat+A&available=0']) {
    assert.equal(searchForProject(q(searchForBuilding(q(s)))), s)
  }
  assert.equal(searchForBuilding(q('beds=3&zone=91')), '?beds=3&available=1')
  assert.equal(searchForBuilding(q('zone=91&available=0')), '', 'without a search there is nothing to carry')
  assert.equal(searchForProject(q('floor=2&available=1')), '')
  assert.equal(searchForProject(q('beds=3&available=1&floor=2'), '91'), '?beds=3&zone=91')
})

test('sliders use round numbers and reach every unit', () => {
  assert.deepEqual(priceRange([5_244_000, 21_100_000]), { low: 5_250_000, high: 21_250_000, step: 250_000 })
  for (const prices of [[], [5], [7, 7]]) assert.equal(priceRange(prices), null)
  for (const prices of [[1, 2], [90_000, 410_500], [3e6, 9e7], [999_999, 1_000_001]]) {
    const r = priceRange(prices)
    if (r) assert.ok(r.low >= prices[0] && r.high >= prices[1] && (r.high - r.low) / r.step <= 101, String(prices))
  }
})

test('every smallest area leaves out some units and keeps others', () => {
  assert.deepEqual(areaChoices([]), [])
  assert.deepEqual(areaChoices([100, 100]), [])
  for (const areas of [[114, 335], [100, 200], [60, 64], [80.5, 950]]) {
    const choices = areaChoices(areas)
    assert.ok(choices.length <= 9 && choices.every((a) => a > areas[0] && a <= areas[1]), String(choices))
  }
})
