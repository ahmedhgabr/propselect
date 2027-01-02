import { useState } from 'react'
import { send } from './api.ts'
import { anyProblem, useAdmin } from './messages.ts'
import type { MissingItems as Items } from './types.ts'

/** Buildings, floors and unit types that a list names but the project doesn't have. A person ticks what should be added. */
export function MissingItems({ items, url, done }: { items: Items; url: string; done: () => void }) {
  const { a, number, floorName } = useAdmin()
  const [off, setOff] = useState<Set<string>>(new Set())
  const [others, setOthers] = useState<Record<string, string>>({})
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState('')
  const chosen = {
    buildings: items.buildings.filter((b) => !off.has(`b.${b.name}`)),
    floors: items.floors.filter((f) => !off.has(`f.${f.buildingId}`)),
    types: items.types.filter((t) => !off.has(`t.${t}`)).map((name) => ({ name, other: others[name]?.trim() || null })),
  }
  const count = chosen.buildings.length + chosen.floors.length + chosen.types.length
  const box = (key: string, label: string) => (
    <label className="pick"><input type="checkbox" checked={!off.has(key)} onChange={(e) => setOff((old) => {
      const next = new Set(old)
      if (e.target.checked) next.delete(key)
      else next.add(key)
      return next
    })} /> <bdi>{label}</bdi></label>
  )
  const range = (low: number | null, high: number | null) => (low === null ? a.noFloors : low === high ? floorName(low) : a.floorRange(floorName(low), floorName(high!)))
  async function create() {
    setBusy(true)
    const r = await send('POST', `${url}/import/missing`, chosen)
    setBusy(false)
    if (r.ok) return done()
    setProblem(anyProblem(r, a))
  }
  return (
    <section className="missing" aria-label={a.missingTitle}>
      <h3>{a.missingTitle}</h3>
      <p>{a.missingText}</p>
      {items.buildings.length > 0 && <fieldset><legend>{a.buildings}</legend>{items.buildings.map((b) => <div key={b.name}>{box(`b.${b.name}`, b.name)} <span className="muted small">{range(b.lowestFloor, b.highestFloor)}</span></div>)}</fieldset>}
      {items.floors.length > 0 && <fieldset><legend>{a.newFloors}</legend>{items.floors.map((f) => <div key={f.buildingId}>{box(`f.${f.buildingId}`, f.code)} <span className="muted small">{f.floors.map(floorName).join(' · ')}</span></div>)}</fieldset>}
      {items.types.length > 0 && <fieldset><legend>{a.unitTypes}</legend>{items.types.map((t) => {
        const arabic = /[\u0600-\u06ff]/.test(t)
        return <div key={t} className="type-pair">{box(`t.${t}`, t)} <input aria-label={`${arabic ? a.nameEn : a.nameAr}: ${t}`} placeholder={arabic ? a.nameEn : a.nameAr} dir={arabic ? 'ltr' : 'rtl'} value={others[t] ?? ''} onChange={(e) => setOthers({ ...others, [t]: e.target.value })} /></div>
      })}</fieldset>}
      {problem && <p className="error" role="alert">{problem}</p>}
      <button className="button" disabled={busy || count === 0} onClick={() => void create()}>{busy ? a.saving : a.missingCreate(number(count))}</button>
    </section>
  )
}
