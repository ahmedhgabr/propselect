import { useMemo, useSyncExternalStore } from 'react'

/** A unit of the project that is open, as in its address. */
export type UnitRef = { building: string; number: string }

/** The server takes as many with a request. */
export const mostSaved = 20

const changed = 'propselect.shortlist'
const keyOf = (slug: string) => `propselect.shortlist.${slug}`
const idOf = (u: UnitRef) => `${u.building}/${u.number}`

/** Building codes have no slash. */
export function parseRefs(ids: string[]): UnitRef[] {
  const refs = ids.flatMap((id) => {
    const at = id.indexOf('/')
    return at > 0 && at < id.length - 1 ? [{ building: id.slice(0, at), number: id.slice(at + 1) }] : []
  })
  return refs.filter((u, i) => refs.findIndex((x) => idOf(x) === idOf(u)) === i).slice(0, mostSaved)
}

/** The address of a list that anyone can open. It names the units only, so it always shows today's prices. */
export const shareAddress = (slug: string, units: UnitRef[]) => `/p/${slug}?${new URLSearchParams(units.map((u) => ['u', idOf(u)]))}`

// Kept here as well, for browsers that block storage.
const memory = new Map<string, string>()

function read(slug: string): string {
  try {
    return localStorage.getItem(keyOf(slug)) ?? memory.get(slug) ?? '[]'
  } catch {
    return memory.get(slug) ?? '[]'
  }
}

function write(slug: string, units: UnitRef[]) {
  const value = JSON.stringify(units.map(idOf))
  memory.set(slug, value)
  try {
    localStorage.setItem(keyOf(slug), value)
  } catch {
    // The list still lasts as long as this page.
  }
  window.dispatchEvent(new Event(changed))
}

const subscribe = (notify: () => void) => {
  // "storage" tells of changes in other tabs.
  window.addEventListener(changed, notify)
  window.addEventListener('storage', notify)
  return () => {
    window.removeEventListener(changed, notify)
    window.removeEventListener('storage', notify)
  }
}

/** The units a buyer saved in this browser. They are never sent anywhere unless the buyer shares them or sends a request. */
export function useShortlist(slug: string) {
  const raw = useSyncExternalStore(subscribe, () => read(slug))
  return useMemo(() => {
    let units: UnitRef[] = []
    try {
      const ids: unknown = JSON.parse(raw)
      if (Array.isArray(ids)) units = parseRefs(ids.filter((id) => typeof id === 'string'))
    } catch {
      // Something else wrote here. Start again.
    }
    const has = (u: UnitRef) => units.some((x) => idOf(x) === idOf(u))
    return {
      units,
      has,
      full: units.length >= mostSaved,
      toggle: (u: UnitRef) => write(slug, has(u) ? units.filter((x) => idOf(x) !== idOf(u)) : [...units, u].slice(0, mostSaved)),
      add: (more: UnitRef[]) => write(slug, [...units, ...more.filter((u) => !has(u))].slice(0, mostSaved)),
    }
  }, [raw, slug])
}
