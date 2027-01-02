import type { Unit } from './api/types.ts'

/** What a buyer is looking for. It lives in the page address, so it can be shared and survives going back. */
export type Search = { beds: number | null; max: number | null; area: number | null; type: string | null }

const keys = ['beds', 'max', 'area', 'type'] as const

const numberOf = (value: string | null, least: number) => {
  const n = value ? Number(value) : NaN
  return Number.isFinite(n) && n >= least ? n : null
}

export const readSearch = (params: URLSearchParams): Search => ({
  beds: numberOf(params.get('beds'), 0),
  max: numberOf(params.get('max'), 1),
  area: numberOf(params.get('area'), 1),
  type: params.get('type') || null,
})

export const isSearching = (s: Search) => keys.some((k) => s[k] !== null)

/** A type is known by its English name, because positions and order can change after a link was shared. */
export const fits = (u: Unit, s: Search) =>
  (s.beds === null || u.bedrooms === s.beds) &&
  (s.max === null || (u.price !== null && u.price <= s.max)) &&
  (s.area === null || u.area >= s.area) &&
  (s.type === null || u.type.en === s.type)

const statusOrder = { available: 0, reserved: 1, sold: 2 }

/** Cheapest first. Units without a price come last, those still available before the rest. Equal units keep their order. */
export const cheapestFirst = <T extends Unit>(units: T[]) =>
  [...units].sort((a, b) => {
    if (a.price !== null && b.price !== null) return a.price - b.price
    if (a.price !== null || b.price !== null) return a.price !== null ? -1 : 1
    return statusOrder[a.status] - statusOrder[b.status]
  })

const address = (params: URLSearchParams, extra: Record<string, string | null>) => {
  const next = new URLSearchParams()
  const search = readSearch(params)
  for (const k of keys) if (search[k] !== null) next.set(k, String(search[k]))
  for (const [k, v] of Object.entries(extra)) if (v !== null) next.set(k, v)
  return next.size ? `?${next}` : ''
}

// A project lists only available units unless asked (available=0); a building lists all unless asked (available=1).

/** The query of a building or unit page opened from the project page. */
export const searchForBuilding = (project: URLSearchParams) =>
  address(project, { available: isSearching(readSearch(project)) && project.get('available') !== '0' ? '1' : null })

/** The query of the project page opened from a building or unit page. */
export const searchForProject = (building: URLSearchParams, zone: string | null = null) =>
  address(building, { available: isSearching(readSearch(building)) && building.get('available') !== '1' ? '0' : null, zone })

/** The smallest of 1, 2.5 or 5 times a power of ten that divides the range into at most this many steps. */
function stepFor(range: number, steps: number): number {
  const power = 10 ** Math.floor(Math.log10(range / steps))
  return [1, 2.5, 5, 10].map((n) => n * power).find((n) => range / n <= steps)!
}

/** Ends of a price slider, in round numbers. Null when there is nothing to choose between. */
export function priceRange(prices: number[]): { low: number; high: number; step: number } | null {
  const [min, max] = [Math.min(...prices), Math.max(...prices)]
  if (!(max > min)) return null
  const step = Math.max(1, stepFor(max - min, 100))
  const [low, high] = [Math.ceil(min / step) * step, Math.ceil(max / step) * step]
  return high > low ? { low, high, step } : null
}

/** Round smallest areas to choose from. Each leaves out some units and keeps others. */
export function areaChoices(areas: number[]): number[] {
  const [min, max] = [Math.min(...areas), Math.max(...areas)]
  if (!(max > min)) return []
  const step = Math.max(5, stepFor(max - min, 8))
  const choices: number[] = []
  for (let a = Math.ceil(min / step) * step; a <= max; a += step) if (a > min) choices.push(a)
  return choices
}
