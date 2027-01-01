import { useEffect, useRef, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { send, useLoad } from './api.ts'
import { DrawingUpload } from './DrawingUpload.tsx'
import { Dialog, type Field } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import { RoomsDialog } from './RoomsDialog.tsx'
import { useWorkspace } from './session.ts'
import { Pending } from './Shell.tsx'
import type { UnitType } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

/** The part of a project's page that lists its unit types, with their floor plans and rooms. */
export function UnitTypes({ projectUrl, manage }: { projectUrl: string; manage: boolean }) {
  const { a, text } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/unit-types`
  const load = useLoad<UnitType[]>(`${projectUrl}/unit-types`)
  const form = useFormDialog(load.reload)
  const [shown, setShown] = useState<string | null>(null)
  const [rooms, setRooms] = useState<UnitType | null>(null)
  const { hash } = useLocation()
  const section = useRef<HTMLElement>(null)
  const loaded = !!load.data
  useEffect(() => {
    if (loaded && hash === '#unit-types') section.current?.scrollIntoView()
  }, [loaded, hash])
  const open = load.data?.find((x) => x.id === shown)
  const fields = (x?: UnitType): Field[] => [
    { name: 'nameEn', label: a.nameEn, value: x?.name.en, dir: 'ltr' },
    { name: 'nameAr', label: a.nameAr, value: x?.name.ar, dir: 'rtl' },
  ]
  return (
    <section ref={section}>
      <div className="section-head">
        <div><h2>{a.unitTypes}</h2><p className="muted">{a.typesAbout}</p></div>
        {manage && <button className="button plain" onClick={() => form.open({ title: a.newType, fields: fields(), submit: (v) => send('POST', `${projectUrl}/unit-types`, v) })}>{a.newType}</button>}
      </div>
      {!load.data ? <Pending load={load} /> : load.data.length === 0 ? <p>{a.noTypes}</p> : (
        <ul className="rows">
          {load.data.map((x) => (
            <li key={x.id}>
              <span className="unit-type">
                {planUrl(url, x)
                  ? <button className="thumb" onClick={() => setShown(x.id)} aria-label={a.planOf(text(x.name))}><img src={planUrl(url, x)!} alt="" loading="lazy" /></button>
                  : <span className="thumb" />}
                <span>{text(x.name)}<span className="muted small">{[!planUrl(url, x) && a.noPlan, x.rooms.length ? a.roomCount(x.rooms.length) : a.noRooms].filter(Boolean).join(' · ')}</span></span>
              </span>
              {manage && <span className="row-actions">
                <button className="link" onClick={() => setShown(x.id)}>{planUrl(url, x) ? a.floorPlan : a.planAdd}<span className="hidden"> {text(x.name)}</span></button>
                <button className="link" onClick={() => setRooms(x)}>{a.rooms}<span className="hidden"> {text(x.name)}</span></button>
                <button className="link" onClick={() => form.open({ title: a.editType, fields: fields(x), submit: (v) => send('PUT', `${url}/${x.id}`, v) })}>{a.edit}<span className="hidden"> {text(x.name)}</span></button>
                <button className="link danger" onClick={() => form.open({ title: a.deleteType(text(x.name)), fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${url}/${x.id}`) })}>{a.delete}<span className="hidden"> {text(x.name)}</span></button>
              </span>}
            </li>
          ))}
        </ul>
      )}
      {form.dialog}
      {open && <FloorPlan key={open.id} type={open} url={url} manage={manage} reload={load.reload} close={() => setShown(null)} />}
      {rooms && <RoomsDialog type={rooms} url={`${url}/${rooms.id}`} close={() => setRooms(null)} done={() => {
        setRooms(null)
        load.reload()
      }} />}
    </section>
  )
}

const planUrl = (url: string, x: UnitType) => (x.floorPlanFileId ? `${url}/${x.id}/floor-plan/${x.floorPlanFileId}` : x.floorPlanUrl)

function FloorPlan({ type, url, manage, reload, close }: { type: UnitType; url: string; manage: boolean; reload: () => void; close: () => void }) {
  const { a, text } = useAdmin()
  const [message, setMessage] = useState<{ text: string; bad: boolean } | null>(null)
  const [asking, setAsking] = useState(false)
  const target = `${url}/${type.id}/floor-plan`
  const image = planUrl(url, type)
  const say = (text: string, bad = false) => setMessage(text ? { text, bad } : null)
  const remove = async () => {
    const r = await send('DELETE', target)
    setAsking(false)
    say(r.ok ? '' : failureText(r, a), !r.ok)
    reload()
  }
  return (
    <Dialog title={a.planOf(text(type.name))} onClose={close}>
      <div className="floor-plan-box">
      {image ? <img className="floor-plan" src={image} alt={a.planOf(text(type.name))} /> : <p>{a.noPlan}.</p>}
      {message && <p className={message.bad ? 'error' : 'note'} role={message.bad ? 'alert' : 'status'}>{message.text}</p>}
      {asking ? (
        <>
          <p>{a.planDeleteAsk}</p>
          <div className="form-actions">
            <button className="button" onClick={() => void remove()}>{a.planDelete}</button>
            <button className="button plain" onClick={() => setAsking(false)}>{a.cancel}</button>
          </div>
        </>
      ) : (
        <>
          {manage && <p className="muted small">{a.planNote} {a.planFiles}</p>}
          <div className="form-actions">
            {manage && <DrawingUpload url={target} label={image ? a.planReplace : a.planUpload} plain={!!image} pageQuestion={a.planPage} pictureOnly
              say={say} done={() => {
                setMessage((m) => m ?? { text: a.planUploaded, bad: false })
                reload()
              }} />}
            {manage && image && <button className="button plain" onClick={() => { say(''); setAsking(true) }}>{a.planDelete}</button>}
            <button className="button plain" onClick={close}>{a.close}</button>
          </div>
        </>
      )}
      </div>
    </Dialog>
  )
}
