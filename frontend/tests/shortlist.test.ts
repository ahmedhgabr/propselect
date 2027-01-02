import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { PlanTerms, Unit } from '../src/api/types.ts'
import { lowestInstalment } from '../src/search.ts'
import { mostSaved, parseRefs, shareAddress } from '../src/shortlist.ts'

test('a shared list survives its address, and nonsense in it is ignored', () => {
  const units = [{ building: 'A1', number: '101' }, { building: 'B 2', number: '3/4 & 5' }]
  const address = new URL(shareAddress('sample', units), 'https://x.test')
  assert.equal(address.pathname, '/p/sample')
  assert.deepEqual(parseRefs(address.searchParams.getAll('u')), units)
  assert.deepEqual(parseRefs(['', '/', 'A1', 'A1/', '/101', 'A1/101', 'A1/101']), [units[0]])
  assert.equal(parseRefs(Array.from({ length: 50 }, (_, i) => `A/${i}`)).length, mostSaved)
})

test('the lowest instalment is looked for in every plan the unit is offered on', () => {
  const plan = (downPaymentPercent: number, years: number, ownPrices = false): PlanTerms => ({ downPaymentPercent, years, installmentCount: years * 4, ownPrices })
  const unit = (price: number | null, planPrices?: (number | null)[]): Unit => ({ number: '1', floor: 0, type: { en: '', ar: '' }, area: 1, bedrooms: 1, bathrooms: 1, status: 'available', price, planPrices })
  const plans = [plan(10, 5), plan(0, 10, true), plan(50, 1)]
  assert.equal(lowestInstalment(unit(1_000_000, [1_600_000]), plans)?.quarterly, 40_000)
  assert.equal(lowestInstalment(unit(1_000_000, [null]), plans)?.quarterly, 45_000)
  assert.equal(lowestInstalment(unit(null), plans), null)
})
