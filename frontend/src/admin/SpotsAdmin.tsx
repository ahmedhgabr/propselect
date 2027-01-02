import { useState } from 'react'
import { SpotMark } from '../masterplan/MasterplanMap.tsx'
import { send, type Failure } from './api.ts'
import { Dialog } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import type { ProjectDetails, SpotItem } from './types.ts'
import type { useFormDialog } from './useFormDialog.tsx'
import { useWorkspace } from './session.ts'

type Props = { project: ProjectDetails; url: string; picture: string | null; reload: () => void; form: ReturnType<typeof useFormDialog> }

/** Places that pictures are taken from again and again. */
export function SpotsAdmin({ project, url, picture, reload, form }: Props) {
  const { a, text, number } = useAdmin()
  const w = useWorkspace()
  const manage = w.can('manageProjects')
  const [editing, setEditing] = useState<SpotItem | 'new' | null>(null)
  if (!manage && project.spots.length === 0) return null
  return (
    <section>
      <div className="section-head">
        <div><h2>{a.spots}</h2><p className="muted">{a.spotsAbout}</p></div>
        {manage && <button className="button plain" onClick={() => setEditing('new')}>{a.newSpot}</button>}
      </div>
      {project.spots.length > 0 && (
        <ul className="rows">
          {project.spots.map((s) => {
            const photos = project.photos.filter((p) => p.spotId === s.id)
            return (
              <li key={s.id}>
                <span>{text(s.name)}<span className="change">{[a.spotPhotos(number(photos.filter((p) => p.kind === 'real').length), number(photos.filter((p) => p.kind === 'render').length)), s.x === null && a.spotNotPlaced].filter(Boolean).join(' · ')}</span></span>
                {manage && <span className="row-actions">
                  <button className="link" onClick={() => setEditing(s)}>{a.edit}<span className="hidden"> {text(s.name)}</span></button>
                  <button className="link danger" onClick={() => form.open({ title: a.deleteSpot(text(s.name)), text: a.deleteSpotText, fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${w.api}/spots/${s.id}`) })}>{a.delete}<span className="hidden"> {text(s.name)}</span></button>
                </span>}
              </li>
            )
          })}
        </ul>
      )}
      {editing && <SpotDialog spot={editing === 'new' ? null : editing} project={project} picture={picture} target={editing === 'new' ? `${url}/spots` : `${w.api}/spots/${editing.id}`} close={() => setEditing(null)} done={() => {
        setEditing(null)
        reload()
      }} />}
    </section>
  )
}

function SpotDialog({ spot, project, picture, target, close, done }: { spot: SpotItem | null; project: ProjectDetails; picture: string | null; target: string; close: () => void; done: () => void }) {
  const { a, number } = useAdmin()
  const [name, setName] = useState({ nameEn: spot?.name.en ?? '', nameAr: spot?.name.ar ?? '' })
  const [point, setPoint] = useState(spot && spot.x !== null && spot.y !== null ? { x: spot.x, y: spot.y } : null)
  const [direction, setDirection] = useState(spot?.direction ?? null)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<Failure | null>(null)
  const plan = project.plan

  async function save() {
    setBusy(true)
    const r = await send(spot ? 'PUT' : 'POST', target, { ...name, x: point?.x ?? null, y: point?.y ?? null, direction: point ? direction : null })
    setBusy(false)
    if (r.ok) done()
    else setFailure(r)
  }
  const field = (key: 'nameEn' | 'nameAr', label: string, dir: 'ltr' | 'rtl') => {
    const code = failure?.errors?.[key]?.[0]
    return (
      <div className="field">
        <label htmlFor={`spot-${key}`}>{label}</label>
        <input id={`spot-${key}`} dir={dir} value={name[key]} onChange={(e) => setName({ ...name, [key]: e.target.value })} autoComplete="off" aria-invalid={!!code} />
        {code && <span className="error">{a.errors[code] ?? a.errors.invalid}</span>}
      </div>
    )
  }
  return (
    <Dialog title={spot ? a.editSpot : a.newSpot} onClose={close} wide>
      <form className="form" noValidate onSubmit={(e) => {
        e.preventDefault()
        if (!busy) void save()
      }}>
        {field('nameEn', a.nameEn, 'ltr')}
        {field('nameAr', a.nameAr, 'rtl')}
        {plan && picture ? (
          <>
            <p className="muted small">{a.spotHint}</p>
            {/* Without a mouse, the arrow keys move the mark. */}
            <div className="spot-plan map" dir="ltr" tabIndex={0} role="application" aria-label={a.spotHint} style={{ aspectRatio: `${plan.width} / ${plan.height}` }}
              onClick={(e) => {
                const box = e.currentTarget.getBoundingClientRect()
                setPoint({ x: (e.clientX - box.left) / box.width, y: (e.clientY - box.top) / box.height })
              }}
              onKeyDown={(e) => {
                const step = { ArrowLeft: [-0.01, 0], ArrowRight: [0.01, 0], ArrowUp: [0, -0.01], ArrowDown: [0, 0.01] }[e.key]
                if (!step) return
                e.preventDefault()
                const from = point ?? { x: 0.5, y: 0.5 }
                const clamp = (n: number) => Math.min(1, Math.max(0, n))
                setPoint({ x: clamp(from.x + step[0]), y: clamp(from.y + step[1]) })
              }}>
              <img src={picture} alt="" draggable={false} />
              <svg viewBox={`0 0 ${plan.width} ${plan.height}`} aria-hidden="true">
                {point && <g className="spot" transform={`translate(${point.x * plan.width} ${point.y * plan.height})`}><SpotMark r={plan.width / 45} direction={direction} /></g>}
              </svg>
            </div>
            {point && (
              <>
                <div className="field">
                  <label htmlFor="spot-direction">{a.spotDirection}</label>
                  <input id="spot-direction" type="range" dir="ltr" min={0} max={355} step={5} value={direction ?? 0} onChange={(e) => setDirection(Number(e.target.value))} aria-valuetext={direction === null ? a.emptyValue : `${number(direction)}°`} />
                </div>
                <p><button type="button" className="link" onClick={() => { setPoint(null); setDirection(null) }}>{a.spotRemovePoint}</button></p>
              </>
            )}
          </>
        ) : <p className="muted small">{a.spotNoPlan}</p>}
        {failure && !failure.errors?.nameEn && !failure.errors?.nameAr && <p className="error" role="alert">{failureText(failure, a)}</p>}
        <div className="form-actions">
          <button className="button" disabled={busy}>{busy ? a.saving : a.save}</button>
          <button type="button" className="button plain" onClick={close}>{a.cancel}</button>
        </div>
      </form>
    </Dialog>
  )
}
