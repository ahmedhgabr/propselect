type Numbered = { id: string; number: string }

const inOrder = <T extends Numbered>(units: T[]) => [...units].sort((a, b) => a.number.localeCompare(b.number, 'en', { numeric: true }))

/**
 * Suggests which unit of another floor is in the same place, as source ID → target ID. Units without a good guess are left out.
 * Only a suggestion: someone checks it before anything is saved.
 */
export function matchUnits(marked: Numbered[], from: number, allOnFrom: Numbered[], onTo: Numbered[], to: number): Record<string, string> {
  const found: Record<string, string> = {}
  const taken = new Set<string>()
  const take = (source: Numbered, target?: Numbered) => {
    if (!target || taken.has(target.id)) return
    found[source.id] = target.id
    taken.add(target.id)
  }
  // 101 → 201, and A-101 → A-201.
  const start = new RegExp(`^(\\D*)${Math.abs(from)}(.+)$`)
  for (const s of marked) {
    const wanted = s.number.replace(start, (_, letters: string, rest: string) => `${letters}${Math.abs(to)}${rest}`)
    if (wanted !== s.number) take(s, onTo.find((t) => t.number.toLowerCase() === wanted.toLowerCase()))
  }
  // G01 → 101: the same ending, if only one unit on each floor has it.
  const end = (u: Numbered) => (u.number.length > 1 ? u.number.slice(-2).toLowerCase() : null)
  for (const s of marked) {
    if (found[s.id] || end(s) === null || allOnFrom.filter((u) => end(u) === end(s)).length > 1) continue
    const same = onTo.filter((t) => end(t) === end(s))
    if (same.length === 1) take(s, same[0])
  }
  // Numbers that run on through the building, 1–4 and then 5–8, show in the order only.
  if (Object.keys(found).length <= marked.length / 2 && allOnFrom.length === onTo.length) {
    const [a, b] = [inOrder(allOnFrom), inOrder(onTo)]
    return Object.fromEntries(marked.map((s) => [s.id, b[a.findIndex((u) => u.id === s.id)].id]))
  }
  return found
}
