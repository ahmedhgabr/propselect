import { useLayoutEffect, useRef, useState, type FormEvent } from 'react'
import { roomArea } from '../rooms.ts'
import { send, type Failure } from './api.ts'
import { Dialog } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import { commonRooms } from './rooms.ts'
import type { UnitType } from './types.ts'

type Row = { key: number; nameEn: string; nameAr: string; length: string; width: string; area: string }
const empty = { length: '', width: '', area: '' }
const toNumber = (s: string) => (s.trim() === '' ? null : Number(s))

/** The rooms of a unit type, in the order buyers see them. */
export function RoomsDialog({ type, url, done, close }: { type: UnitType; url: string; done: () => void; close: () => void }) {
  const { a, text, number, lang } = useAdmin()
  const nextKey = useRef(type.rooms.length)
  const list = useRef<HTMLUListElement>(null)
  const [rows, setRows] = useState<Row[]>(() => type.rooms.map((r, key) => ({ key, nameEn: r.nameEn, nameAr: r.nameAr, length: String(r.length ?? ''), width: String(r.width ?? ''), area: String(r.area) })))
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<Failure | null>(null)

  /** The field of a new room where typing goes on. */
  const startAt = useRef<number | null>(null)
  useLayoutEffect(() => {
    if (startAt.current === null) return
    list.current?.lastElementChild?.querySelectorAll('input')[startAt.current]?.focus()
    startAt.current = null
  }, [rows])

  const set = (key: number, next: Partial<Row>) => setRows((all) => all.map((r) => {
    if (r.key !== key) return r
    const row = { ...r, ...next }
    const sides = 'length' in next || 'width' in next ? roomArea(toNumber(row.length), toNumber(row.width)) : null
    return sides === null ? row : { ...row, area: String(sides) }
  }))
  const add = (nameEn: string, nameAr: string) => {
    setFailure(null)
    setRows((all) => [...all, { key: nextKey.current++, nameEn, nameAr, ...empty }])
    startAt.current = nameEn ? 2 : 0 // The first field that is still empty.
  }
  const change = (next: Row[]) => {
    setFailure(null) // Problems are reported by position, which has just changed.
    setRows(next)
  }
  async function save(e: FormEvent) {
    e.preventDefault()
    if (busy) return
    setBusy(true)
    setFailure(null)
    const r = await send('PUT', `${url}/rooms`, { rooms: rows.map((x) => ({ nameEn: x.nameEn, nameAr: x.nameAr, length: toNumber(x.length), width: toNumber(x.width), area: toNumber(x.area) })) })
    setBusy(false)
    if (r.ok) return done()
    setFailure(r)
    requestAnimationFrame(() => list.current?.querySelector<HTMLElement>('[aria-invalid=true]')?.focus())
  }
  const total = rows.reduce((sum, r) => sum + (Number(r.area) || 0), 0)
  const inRows = failure && Object.keys(failure.errors ?? {}).some((k) => k.startsWith('rooms.'))

  return (
    <Dialog title={a.roomsOf(text(type.name))} onClose={close} wide>
      <form className="form" onSubmit={save} noValidate>
        <p className="muted small">{a.roomsHint}</p>
        {rows.length > 0 && (
          <ul className="rooms" ref={list}>
            {rows.map((r, i) => {
              const name = (lang === 'ar' ? r.nameAr : r.nameEn) || a.roomNumber(number(i + 1))
              const field = (key: 'nameEn' | 'nameAr' | 'length' | 'width' | 'area', label: string) => {
                const code = failure?.errors?.[`rooms.${i}.${key}`]?.[0]
                const id = `room-${r.key}-${key}`
                const isName = key === 'nameEn' || key === 'nameAr'
                return (
                  <div className={isName ? 'field name' : 'field'}>
                    <label htmlFor={id}>{label}</label>
                    <input id={id} type={isName ? 'text' : 'number'} step="any" min={0} autoComplete="off" dir={key === 'nameAr' ? 'rtl' : 'ltr'} value={r[key]}
                      aria-invalid={!!code} aria-describedby={code && `${id}-error`} onChange={(e) => set(r.key, { [key]: e.target.value })} />
                    {code && <span className="error" id={`${id}-error`}>{a.errors[code] ?? a.errors.invalid}</span>}
                  </div>
                )
              }
              return (
                <li key={r.key} role="group" aria-label={name}>
                  {field('nameEn', a.nameEn)}{field('nameAr', a.nameAr)}{field('length', a.roomLength)}{field('width', a.roomWidth)}{field('area', a.area)}
                  <div className="row-actions">
                    <button type="button" className="link" disabled={i === 0} onClick={() => change([...rows.slice(0, i - 1), r, rows[i - 1], ...rows.slice(i + 1)])}>{a.moveUp}<span className="hidden"> {name}</span></button>
                    <button type="button" className="link danger" onClick={() => change(rows.filter((x) => x !== r))}>{a.roomRemove}<span className="hidden"> {name}</span></button>
                  </div>
                </li>
              )
            })}
          </ul>
        )}
        <div>
          <p id="add-room"><strong>{a.roomAdd}</strong></p>
          <div className="room-names" role="group" aria-labelledby="add-room">
            {commonRooms.map((c) => <button key={c.en} type="button" onClick={() => add(c.en, c.ar)}>{text(c)}</button>)}
            <button type="button" onClick={() => add('', '')}>{a.roomOther}</button>
          </div>
        </div>
        {total > 0 && <p role="status">{a.roomsTotal(number(Math.round(total * 100) / 100))}</p>}
        {failure && !inRows && <p className="error" role="alert">{failureText(failure, a)}</p>}
        <div className="form-actions">
          <button className="button" disabled={busy}>{busy ? a.saving : a.save}</button>
          <button type="button" className="button plain" onClick={close}>{a.cancel}</button>
        </div>
      </form>
    </Dialog>
  )
}
