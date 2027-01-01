import { useState, type FormEvent } from 'react'
import { send, type Failure } from './api.ts'
import { matchUnits } from './floorMatch.ts'
import { Dialog } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import type { BuildingInventory, FloorDrawingItem, UnitItem } from './types.ts'

type Props = { drawing: FloorDrawingItem; rowVersion: string; marked: UnitItem[]; drawings: FloorDrawingItem[]; building: BuildingInventory; url: string; close: () => void; done: (count: number) => void; changed: () => void }

/** Gives other floors the same drawing. The matches are suggestions that the person checks here. */
export function CopyFloor({ drawing, rowVersion, marked, drawings, building, url, close, done, changed }: Props) {
  const { a, floorName, number } = useAdmin()
  const on = (floor: number) => building.units.filter((u) => u.floor === floor)
  const has = (floor: number) => drawings.find((d) => d.floor === floor)
  const floors = building.floors.filter((f) => f !== drawing.floor && on(f).length > 0)
  const [matches, setMatches] = useState<Record<number, Record<string, string>>>(() => Object.fromEntries(floors.map((f) => [f, matchUnits(marked, drawing.floor, on(drawing.floor), on(f), f)])))
  // Floors that need nothing decided are chosen already. One that has a drawing would lose it, so that is never done unasked.
  const [chosen, setChosen] = useState<number[]>(() => floors.filter((f) => !has(f) && Object.keys(matches[f]).length === marked.length))
  const [visible, setVisible] = useState(drawing.isVisible)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<Failure | null>(null)
  const empty = chosen.filter((f) => Object.keys(matches[f]).length === 0)

  const set = (floor: number, source: string, target: string) => setMatches((all) => {
    // A unit can be in one place only, so choosing it here takes it from where it was.
    const rest = Object.fromEntries(Object.entries(all[floor]).filter(([from, to]) => from !== source && to !== target))
    return { ...all, [floor]: target ? { ...rest, [source]: target } : rest }
  })
  async function submit(e: FormEvent) {
    e.preventDefault()
    if (busy || chosen.length === 0 || empty.length > 0) return
    setBusy(true)
    setFailure(null)
    const r = await send('POST', url, {
      rowVersion, visible, floors: chosen.map((f) => ({ floor: f, rowVersion: has(f)?.rowVersion, units: Object.entries(matches[f]).map(([from, to]) => ({ from, to })) })),
    })
    setBusy(false)
    if (r.ok) return done(chosen.length)
    if (r.code === 'changed') return changed()
    setFailure(r)
  }
  return (
    <Dialog title={a.floorCopyTitle(floorName(drawing.floor))} onClose={close} wide>
      {floors.length === 0 ? <p>{a.floorCopyNone}</p> : (
        <form className="form" onSubmit={submit}>
          <p className="muted small">{a.floorCopyHint}</p>
          <div className="room-names">
            <button type="button" onClick={() => setChosen(floors.filter((f) => Object.keys(matches[f]).length > 0))}>{a.floorAll}</button>
            <button type="button" onClick={() => setChosen([])}>{a.floorNone}</button>
          </div>
          <ul className="copy-floors">
            {floors.map((f) => {
              const pairs = matches[f]
              const left = marked.length - Object.keys(pairs).length
              const name = (id: string) => on(f).find((u) => u.id === id)?.number
              return (
                <li key={f}>
                  <label className="check">
                    <input type="checkbox" checked={chosen.includes(f)} onChange={(e) => setChosen(e.target.checked ? [...chosen, f] : chosen.filter((x) => x !== f))} />
                    <strong>{floorName(f)}</strong>
                  </label>
                  <div>
                    <p className="pairs">{marked.filter((u) => pairs[u.id]).map((u) => <bdi key={u.id} dir="ltr">{u.number} → {name(pairs[u.id])}</bdi>)}</p>
                    {left > 0 && <p className="warn">{a.floorUnmatched(left)}</p>}
                    {has(f) && <p className="warn">{a.floorReplaces}</p>}
                    <details>
                      <summary>{a.floorChangeMatch}</summary>
                      <div className="match">
                        {marked.map((u) => (
                          <label key={u.id}>
                            <bdi>{u.number}</bdi>
                            <select value={pairs[u.id] ?? ''} onChange={(e) => set(f, u.id, e.target.value)}>
                              <option value="">{a.floorNoMatch}</option>
                              {on(f).map((x) => <option key={x.id} value={x.id}>{x.number}</option>)}
                            </select>
                          </label>
                        ))}
                      </div>
                    </details>
                  </div>
                </li>
              )
            })}
          </ul>
          <label className="check"><input type="checkbox" checked={visible} onChange={(e) => setVisible(e.target.checked)} />{a.floorShowCopies}</label>
          {empty.length > 0 && <p className="error" role="alert">{a.floorCopyEmpty(empty.map(floorName).join(', '))}</p>}
          {failure && <p className="error" role="alert">{failureText(failure, a)}</p>}
          <div className="form-actions">
            <button className="button" disabled={busy || chosen.length === 0 || empty.length > 0}>{busy ? a.saving : a.floorCopyTo(number(chosen.length))}</button>
            <button type="button" className="button plain" onClick={close}>{a.cancel}</button>
          </div>
        </form>
      )}
    </Dialog>
  )
}
