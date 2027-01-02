import { useRef, useState, type FormEvent } from 'react'
import { send, type Failure } from './api.ts'
import { Dialog } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import type { ProjectDetails } from './types.ts'

type Row = { key: number; nameEn: string; nameAr: string; minutes: string }

/** The map link and the places buyers know near the project. */
export function LocationAdmin({ project, url, manage, reload }: { project: ProjectDetails; url: string; manage: boolean; reload: () => void }) {
  const { a, t, text, number } = useAdmin()
  const [editing, setEditing] = useState(false)
  return (
    <section>
      <div className="section-head">
        <div><h2>{a.location}</h2><p className="muted">{a.locationAbout}</p></div>
        {manage && <button className="button plain" onClick={() => setEditing(true)}>{a.locationEdit}</button>}
      </div>
      {project.mapUrl && <p><a href={project.mapUrl} target="_blank" rel="noopener noreferrer">{t.openMap}</a></p>}
      {project.nearby.length > 0 && <p>{project.nearby.map((p) => `${text({ en: p.nameEn, ar: p.nameAr })} ${t.minutes(number(p.minutes))}`).join(' · ')}</p>}
      {editing && <LocationDialog project={project} url={url} close={() => setEditing(false)} done={() => {
        setEditing(false)
        reload()
      }} />}
    </section>
  )
}

function LocationDialog({ project, url, close, done }: { project: ProjectDetails; url: string; close: () => void; done: () => void }) {
  const { a, number } = useAdmin()
  const nextKey = useRef(project.nearby.length)
  const [mapUrl, setMapUrl] = useState(project.mapUrl ?? '')
  const [rows, setRows] = useState<Row[]>(() => project.nearby.map((p, key) => ({ key, nameEn: p.nameEn, nameAr: p.nameAr, minutes: String(p.minutes) })))
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<Failure | null>(null)
  const change = (next: Row[]) => {
    setFailure(null) // Problems are reported by position, which has just changed.
    setRows(next)
  }
  async function save(e: FormEvent) {
    e.preventDefault()
    if (busy) return
    setBusy(true)
    const r = await send('PUT', `${url}/location`, { mapUrl, nearby: rows.map((x) => ({ nameEn: x.nameEn, nameAr: x.nameAr, minutes: x.minutes.trim() === '' ? null : Math.round(Number(x.minutes)) })) })
    setBusy(false)
    if (r.ok) done()
    else setFailure(r)
  }
  const inFields = Object.keys(failure?.errors ?? {}).some((k) => k === 'mapUrl' || k.startsWith('nearby.'))
  const input = (id: string, name: string, label: string, value: string, set: (value: string) => void, extra: { type?: string; dir?: string } = {}) => {
    const code = failure?.errors?.[name]?.[0]
    return (
      <div className={id.startsWith('name') ? 'field name' : 'field'}>
        <label htmlFor={id}>{label}</label>
        <input id={id} autoComplete="off" value={value} aria-invalid={!!code} aria-describedby={code && `${id}-error`} onChange={(e) => set(e.target.value)} {...extra} />
        {code && <span className="error" id={`${id}-error`}>{a.errors[code] ?? a.errors.invalid}</span>}
      </div>
    )
  }
  return (
    <Dialog title={a.location} onClose={close} wide>
      <form className="form" onSubmit={save} noValidate>
        {input('map-url', 'mapUrl', a.mapUrl, mapUrl, setMapUrl, { dir: 'ltr', type: 'url' })}
        <p className="muted small">{a.mapUrlHint}</p>
        <ul className="rooms places">
          {rows.map((r, i) => {
            const set = (key: keyof Row) => (value: string) => setRows(rows.map((x) => (x === r ? { ...x, [key]: value } : x)))
            return (
              <li key={r.key} role="group" aria-label={a.placeNumber(number(i + 1))}>
                {input(`name-en-${r.key}`, `nearby.${i}.nameEn`, a.nameEn, r.nameEn, set('nameEn'), { dir: 'ltr' })}
                {input(`name-ar-${r.key}`, `nearby.${i}.nameAr`, a.nameAr, r.nameAr, set('nameAr'), { dir: 'rtl' })}
                {input(`minutes-${r.key}`, `nearby.${i}.minutes`, a.placeMinutes, r.minutes, set('minutes'), { type: 'number', dir: 'ltr' })}
                <div className="row-actions">
                  <button type="button" className="link" disabled={i === 0} onClick={() => change([...rows.slice(0, i - 1), r, rows[i - 1], ...rows.slice(i + 1)])}>{a.moveUp}<span className="hidden"> {number(i + 1)}</span></button>
                  <button type="button" className="link danger" onClick={() => change(rows.filter((x) => x !== r))}>{a.roomRemove}<span className="hidden"> {number(i + 1)}</span></button>
                </div>
              </li>
            )
          })}
        </ul>
        <p><button type="button" className="button plain" onClick={() => change([...rows, { key: nextKey.current++, nameEn: '', nameAr: '', minutes: '' }])}>{a.placeAdd}</button></p>
        {failure && !inFields && <p className="error" role="alert">{failureText(failure, a)}</p>}
        <div className="form-actions">
          <button className="button" disabled={busy}>{busy ? a.saving : a.save}</button>
          <button type="button" className="button plain" onClick={close}>{a.cancel}</button>
        </div>
      </form>
    </Dialog>
  )
}
