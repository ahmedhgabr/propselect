import { useState } from 'react'
import { useParams } from 'react-router-dom'
import { MasterplanMap } from '../masterplan/MasterplanMap.tsx'
import { send, useLoad, type Result } from './api.ts'
import { DrawingUpload } from './DrawingUpload.tsx'
import type { Values } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import { PlanEditor } from './PlanEditor.tsx'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import type { BuildingItem, MasterplanView, PlanDetails, ProjectDetails } from './types.ts'
import { toMarks, useAutosave, type Marks } from './useAutosave.ts'
import { useFormDialog } from './useFormDialog.tsx'

export function MasterplanAdmin() {
  const { id } = useParams()
  const { a, text, number, dateTime } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/projects/${id}/masterplan`
  const project = useLoad<ProjectDetails>(`${w.api}/projects/${id}`)
  const load = useLoad<MasterplanView>(url)
  const [message, setMessage] = useState<{ text: string; bad: boolean } | null>(null)
  /** Buildings as changed here. Reloading the project could fail, and that would close the editor. */
  const [changed, setChanged] = useState<BuildingItem[] | null>(null)
  if (!project.data) return <Pending load={project} />
  if (!load.data) return <Pending load={load} />
  const known = project.data.buildings
  const p = { ...project.data, buildings: changed ?? known }
  const setBuildings = (edit: (list: BuildingItem[]) => BuildingItem[]) => setChanged((list) => edit(list ?? known))
  const { draft, published, earlier } = load.data
  const manage = w.can('manageProjects')
  const say = (text: string, bad = false) => setMessage(text ? { text, bad } : null)
  const start = async (version: number) => {
    const r = await send('POST', `${url}/draft`, { version })
    say(r.ok ? '' : failureText(r, a), !r.ok)
    load.reload()
  }
  const upload = <DrawingUpload url={`${url}/upload`} pageQuestion={a.pdfWhich} rowVersion={draft?.rowVersion} label={draft || published ? a.planNewDrawing : a.planUpload} plain={!!(draft || published)} say={say} done={load.reload} />

  return (
    <>
      <PageHead title={a.masterplan} back={{ to: `${w.home}/projects/${p.id}`, label: text(p.name) }}
        tag={draft ? <span className="tag draft">{a.draft}</span> : published && <span className="tag published">{a.published}</span>}>
        {manage && !draft && published && <>
          {upload}
          <button className="button" onClick={() => void start(published.version)}>{a.planEdit}</button>
        </>}
      </PageHead>
      {message && <p className={message.bad ? 'error page-error' : 'note'} role={message.bad ? 'alert' : 'status'}>{message.text}</p>}

      {draft && manage ? (
        // A new drawing or a reload after a conflict starts the editor again from what is saved.
        <Draft key={draft.fileId + draft.rowVersion} plan={draft} url={url} project={p} live={!!published} reload={load.reload} say={say} setBuildings={setBuildings} />
      ) : published ? (
        <>
          <p className="muted">{p.status === 'published' ? a.planLive : a.planLiveLater}</p>
          <Preview plan={published} marks={toMarks(published)} url={url} project={p} />
        </>
      ) : (
        <div className="import-start">
          <p>{a.planIntro}</p>
          {manage && <>
            <ul className="bullets">{a.planRules.map((r) => <li key={r}>{r}</li>)}</ul>
            <div className="form-actions">{upload}</div>
          </>}
        </div>
      )}

      {earlier.length > 0 && (
        <section>
          <h2>{a.planEarlier}</h2>
          <ul className="rows">
            {earlier.map((v) => (
              <li key={v.version}>
                <span>{a.planVersion(number(v.version))}</span>
                <span className="muted">{a.published} {dateTime(v.publishedAt)}</span>
                {manage && !draft && <button className="link" onClick={() => void start(v.version)}>{a.planBringBack}<span className="hidden"> {number(v.version)}</span></button>}
              </li>
            ))}
          </ul>
        </section>
      )}
    </>
  )
}

type DraftProps = { plan: PlanDetails; url: string; project: ProjectDetails; live: boolean; reload: () => void; say: (text: string, bad?: boolean) => void; setBuildings: (edit: (list: BuildingItem[]) => BuildingItem[]) => void }

function Draft({ plan, url, project, live, reload, say, setBuildings }: DraftProps) {
  const { a } = useAdmin()
  const w = useWorkspace()
  const save = useAutosave(url, plan)
  const [preview, setPreview] = useState(false)
  const form = useFormDialog(reload)
  const saved = save.state === 'saved'
  const { shapes } = save.marks
  const any = Object.keys(shapes).length > 0
  const absent = project.buildings.filter((b) => !shapes[b.id]).map((b) => b.code)
  const missing = absent.slice(0, 8).join(', ') + (absent.length > 8 ? '…' : '')
  const act = async (action: 'publish' | 'discard') => {
    const r = await send('POST', `${url}/draft/${action}`, { rowVersion: save.rowVersion })
    if (!r.ok && r.code === 'changed') say(a.planChanged, true) // The reload that follows closes the dialog.
    return r
  }
  /** The server keeps one spelling per zone, so "north" becomes the "North" that is already there. */
  const spell = (zone: Values[string]) => {
    const name = String(zone ?? '').trim()
    return project.buildings.find((b) => b.zone?.toLowerCase() === name.toLowerCase())?.zone ?? (name || null)
  }
  const assign = async (buildingIds: string[], zone: string | null) => {
    const r = await send<{ zone: string | null }>('PUT', `${w.api}/projects/${project.id}/zones`, { buildingIds, zone })
    if (r.ok) setBuildings((list) => list.map((b) => (buildingIds.includes(b.id) ? { ...b, zone: r.data.zone } : b)))
    return r
  }
  const rename = async (from: string, to: Values[string]) => {
    const r = await send<{ zone: string }>('POST', `${w.api}/projects/${project.id}/zones/rename`, { from, to })
    if (r.ok) setBuildings((list) => list.map((b) => (b.zone === from ? { ...b, zone: r.data.zone } : b)))
    return r
  }
  const create = async (v: Values): Promise<Result<BuildingItem>> => {
    const code = String(v.code ?? '').trim()
    const villa = v.lowestFloor === null && v.highestFloor === null
    const name = { en: String(v.nameEn ?? (villa ? `Villa ${code}` : `Building ${code}`)), ar: String(v.nameAr ?? (villa ? `فيلا ${code}` : `مبنى ${code}`)) }
    const r = await send<{ id: string }>('POST', `${w.api}/projects/${project.id}/buildings`, { ...v, code, nameEn: name.en, nameAr: name.ar })
    if (!r.ok) return r
    const building = { id: r.data.id, code, name, sortOrder: 0, lowestFloor: v.lowestFloor as number | null, highestFloor: v.highestFloor as number | null, units: 0, available: 0, zone: spell(v.zone) }
    setBuildings((list) => [...list, building])
    return { ok: true, data: building }
  }
  return (
    <>
      <div className="plan-actions">
        <p className="muted">{live ? a.planDraftLive : a.planDraftFirst}</p>
        <div className="head-actions">
          <DrawingUpload url={`${url}/upload`} pageQuestion={a.pdfWhich} rowVersion={save.rowVersion} label={a.planNewDrawing} plain say={say} done={reload} disabled={!saved} />
          <button className="button plain" disabled={!saved} onClick={() => form.open({ title: live ? a.planDiscardLive : a.planDiscardAsk, fields: [], submitLabel: a.planDiscard, submit: () => act('discard'), done: () => say('') })}>{a.planDiscard}</button>
          <button className="button plain" disabled={!any} onClick={() => setPreview(!preview)}>{preview ? a.planBack : a.preview}</button>
          <button className="button" disabled={!saved || !any} onClick={() => form.open({
            title: [project.status === 'published' ? a.planPublishAsk : a.planPublishLater, missing && a.planMissing(missing)].filter(Boolean).join(' '), fields: [], submitLabel: a.publish,
            submit: () => act('publish'), done: () => say(''),
          })}>{a.publish}</button>
        </div>
      </div>
      {preview ? <Preview plan={plan} marks={save.marks} url={url} project={project} /> : (
        <PlanEditor plan={plan} fileUrl={`${url}/files/${plan.fileId}`} buildings={project.buildings} marks={save.marks} change={save.change} locked={save.state === 'conflict'} live={project.status === 'published'} create={create} zoneWord={project.zoneWord} assign={assign} rename={rename}
          status={
            <p className={save.state === 'saved' || save.state === 'saving' ? 'muted' : 'error'} role="status">
              {save.state === 'saved' ? a.planSaved : save.state === 'saving' ? a.saving : save.state === 'conflict' ? a.planConflict : save.problem}
              {save.state === 'failed' && <> <button className="link" onClick={save.retry}>{a.retry}</button></>}
              {save.state === 'conflict' && <> <button className="link" onClick={reload}>{a.planReload}</button></>}
            </p>
          } />
      )}
      {form.dialog}
    </>
  )
}

/** The same map buyers use, with live availability. */
function Preview({ plan, marks, url, project }: { plan: PlanDetails; marks: Marks; url: string; project: ProjectDetails }) {
  const w = useWorkspace()
  const [zone, setZone] = useState<string | null>(null)
  const codes = new Map(project.buildings.map((b) => [b.id, b.code]))
  const ids = new Map(project.buildings.map((b) => [b.code, b.id]))
  return (
    <div className="plan-preview">
      <MasterplanMap highlighted={null} zone={zone} openZone={setZone} zoneWord={project.zoneWord} linkTo={(code) => `${w.home}/buildings/${ids.get(code)}`}
        plan={{ imageUrl: `${url}/files/${plan.fileId}`, width: plan.width, height: plan.height, borders: Object.entries(marks.borders).map(([zone, points]) => ({ zone, points })), shapes: Object.entries(marks.shapes).flatMap(([id, points]) => (codes.has(id) ? [{ buildingCode: codes.get(id)!, points }] : [])) }}
        buildings={project.buildings.map((b) => ({ code: b.code, name: b.name, totalUnits: b.units, availableUnits: b.available, priceFrom: null, zone: b.zone }))} />
    </div>
  )
}
