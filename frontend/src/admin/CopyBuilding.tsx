import { useState, type FormEvent } from 'react'
import { send, useLoad, type Failure } from './api.ts'
import { Dialog } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import { Pending } from './Shell.tsx'
import type { BuildingMatch } from './types.ts'

type Props = { title: string; url: string; visible: boolean; close: () => void; done: (count: number) => void; changed: () => void }

const isSame = (b: BuildingMatch) => b.matched === b.marked && b.byOrder.length === 0 && b.otherType === 0

/** Gives other buildings all floor drawings of this one. The server suggests the matches, and the person checks them here. */
export function CopyBuilding({ title, url, visible: shown, close, done, changed }: Props) {
  const { a } = useAdmin()
  const load = useLoad<BuildingMatch[]>(`${url}/buildings`)
  return (
    <Dialog title={title} onClose={close} wide>
      {load.data ? <Choose buildings={load.data} url={url} shown={shown} close={close} done={done} changed={changed} /> : (
        <>
          <Pending load={load} />
          <div className="form-actions"><button className="button plain" onClick={close}>{a.cancel}</button></div>
        </>
      )}
    </Dialog>
  )
}

function Choose({ buildings, url, shown, close, done, changed }: { buildings: BuildingMatch[]; url: string; shown: boolean } & Pick<Props, 'close' | 'done' | 'changed'>) {
  const { a, text, number } = useAdmin()
  const usable = buildings.filter((b) => b.matched > 0)
  // Only buildings that need nothing decided are chosen already, like when a floor is copied.
  const same = usable.filter((b) => isSame(b) && b.replaces === 0)
  const [chosen, setChosen] = useState<Set<string>>(() => new Set(same.map((b) => b.id)))
  const [visible, setVisible] = useState(shown)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<Failure | null>(null)
  const pick = (list: BuildingMatch[]) => setChosen(new Set(list.map((b) => b.id)))

  async function submit(e: FormEvent) {
    e.preventDefault()
    if (busy || chosen.size === 0) return
    setBusy(true)
    setFailure(null)
    const r = await send('POST', `${url}/buildings`, { visible, buildings: usable.filter((b) => chosen.has(b.id)).map((b) => ({ id: b.id, token: b.token })) })
    setBusy(false)
    if (r.ok) return done(chosen.size)
    if (r.code === 'changed') return changed()
    setFailure(r)
  }
  if (usable.length === 0) return (
    <>
      <p>{a.buildingCopyNone}</p>
      <div className="form-actions"><button className="button plain" onClick={close}>{a.close}</button></div>
    </>
  )
  return (
    <form className="form" onSubmit={submit}>
      <p className="muted small">{a.buildingCopyHint}</p>
      <div className="room-names">
        <button type="button" onClick={() => pick(usable)}>{a.floorAll}</button>
        {same.length > 0 && same.length < usable.length && <button type="button" onClick={() => pick(same)}>{a.buildingCopySame(number(same.length))}</button>}
        <button type="button" onClick={() => pick([])}>{a.floorNone}</button>
      </div>
      <ul className="copy-floors many">
        {buildings.map((b) => (
          <li key={b.id}>
            <label className="check">
              <input type="checkbox" disabled={b.matched === 0} checked={chosen.has(b.id)} onChange={(e) => {
                const next = new Set(chosen)
                if (e.target.checked) next.add(b.id)
                else next.delete(b.id)
                setChosen(next)
              }} />
              <strong><bdi>{b.code}</bdi></strong>{text(b.name) !== b.code && <span className="muted">{text(b.name)}</span>}
            </label>
            <div>
              <p>{b.matched === 0 ? <span className="muted">{a.buildingCopyNoMatch}</span> : a.buildingCopyMatched(number(b.matched), number(b.marked))}</p>
              {b.byOrder.length > 0 && <p className="warn">{a.buildingCopyByOrder} {b.byOrder.map((p) => <bdi key={p.from} dir="ltr" className="pair">{p.from} → {p.to}</bdi>)}</p>}
              {b.otherType > 0 && <p className="warn">{a.buildingCopyOtherType(number(b.otherType))}</p>}
              {b.replaces > 0 && <p className="warn">{a.buildingCopyReplaces(number(b.replaces))}</p>}
            </div>
          </li>
        ))}
      </ul>
      <label className="check"><input type="checkbox" checked={visible} onChange={(e) => setVisible(e.target.checked)} />{a.buildingCopyShow}</label>
      {failure && <p className="error" role="alert">{failureText(failure, a)}</p>}
      <div className="form-actions">
        <button className="button" disabled={busy || chosen.size === 0}>{busy ? a.saving : a.buildingCopyTo(number(chosen.size))}</button>
        <button type="button" className="button plain" onClick={close}>{a.cancel}</button>
      </div>
    </form>
  )
}
