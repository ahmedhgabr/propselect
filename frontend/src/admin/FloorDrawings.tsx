import { useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { FloorMap } from '../masterplan/FloorMap.tsx'
import { send, useLoad } from './api.ts'
import { CopyBuilding } from './CopyBuilding.tsx'
import { CopyFloor } from './CopyFloor.tsx'
import { DrawingUpload } from './DrawingUpload.tsx'
import { failureText, useAdmin } from './messages.ts'
import { PlanEditor } from './PlanEditor.tsx'
import { SaveStatus } from './SaveStatus.tsx'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import type { BuildingInventory, FloorDrawingItem } from './types.ts'
import { useAutosave, type Marks } from './useAutosave.ts'
import { useFormDialog } from './useFormDialog.tsx'

const marksOf = (d: FloorDrawingItem): Marks => ({ shapes: Object.fromEntries(d.shapes.map((s) => [s.unitId, s.points])), borders: {} })
const shapesBody = (m: Marks) => ({ shapes: Object.entries(m.shapes).map(([unitId, points]) => ({ unitId, points })) })

/** Whether any floor has a marked unit. The open floor counts as it is in the editor. */
const marksOnAny = (drawings: FloorDrawingItem[], open: FloorDrawingItem, shapes: Marks['shapes']) => Object.keys(shapes).length > 0 || drawings.some((d) => d.floor !== open.floor && d.shapes.length > 0)

/** The drawings of a building's floors, where buyers pick a unit. */
export function FloorDrawings() {
  const { id } = useParams()
  const { a, text, floorName } = useAdmin()
  const w = useWorkspace()
  const [params, setParams] = useSearchParams()
  const url = `${w.api}/buildings/${id}/floor-drawings`
  const building = useLoad<BuildingInventory>(`${w.api}/buildings/${id}`)
  const load = useLoad<FloorDrawingItem[]>(url)
  const [message, setMessage] = useState<{ text: string; bad: boolean } | null>(null)
  if (!building.data) return <Pending load={building} />
  if (!load.data) return <Pending load={load} />
  const b = building.data
  const drawings = load.data
  const manage = w.can('manageProjects')
  const say = (text: string, bad = false) => setMessage(text ? { text, bad } : null)
  const asked = params.get('floor')
  const floor = asked !== null && b.floors.includes(Number(asked)) ? Number(asked) : (drawings[0]?.floor ?? b.floors.find((f) => b.units.some((u) => u.floor === f)) ?? b.floors[0])
  const drawing = drawings.find((d) => d.floor === floor)
  const units = b.units.filter((u) => u.floor === floor)
  const reload = () => {
    building.reload()
    load.reload()
  }
  return (
    <>
      <PageHead title={a.floorDrawings} back={{ to: `${w.home}/buildings/${b.id}`, label: text(b.name) }} />
      <p className="muted">{a.floorDrawingsAbout}</p>
      {b.floors.length === 0 ? <p>{a.floorDrawingsNone}</p> : (
        <>
          <div className="floor-tabs" role="group" aria-label={a.floors}>
            {b.floors.map((f) => {
              const d = drawings.find((x) => x.floor === f)
              return (
                <button key={f} aria-pressed={f === floor} onClick={() => {
                  say('')
                  setParams({ floor: String(f) }, { replace: true })
                }}>
                  <strong>{floorName(f)}</strong>
                  <span className={d?.isVisible ? 'done' : 'muted'}>{d ? (d.isVisible ? a.floorShown : a.floorHidden) : a.floorNoDrawing}</span>
                </button>
              )
            })}
          </div>
          {message && <p className={message.bad ? 'error page-error' : 'note'} role={message.bad ? 'alert' : 'status'}>{message.text}</p>}
          {drawing && manage && units.length > 0 ? (
            // A new drawing or a reload after a conflict starts the editor again from what is saved.
            <Editor key={`${floor} ${drawing.fileId} ${drawing.rowVersion}`} drawing={drawing} drawings={drawings} url={url} building={b} reload={reload} say={say} />
          ) : drawing && units.length > 0 ? (
            <Preview drawing={drawing} marks={marksOf(drawing)} url={url} building={b} />
          ) : (
            <div className="import-start">
              <p>{units.length === 0 ? a.floorNoUnits : a.floorIntro}</p>
              {units.length === 0 ? <p><Link to={`${w.home}/buildings/${b.id}`}>{a.floorGoUnits}</Link></p> : manage && (
                <>
                  {drawings.length > 0 && <p className="muted">{a.floorOrCopy}</p>}
                  <div className="form-actions"><DrawingUpload units url={`${url}/${floor}/upload`} pageQuestion={a.floorPage} label={a.planUpload} plain={false} say={say} done={reload} /></div>
                  <p className="muted small">{a.planFiles}</p>
                </>
              )}
            </div>
          )}
        </>
      )}
    </>
  )
}

type EditorProps = { drawing: FloorDrawingItem; drawings: FloorDrawingItem[]; url: string; building: BuildingInventory; reload: () => void; say: (text: string, bad?: boolean) => void }

function Editor({ drawing, drawings, url, building, reload, say }: EditorProps) {
  const { a, text, floorName, number } = useAdmin()
  const at = `${url}/${drawing.floor}`
  const save = useAutosave(`${at}/shapes`, { marks: marksOf(drawing), rowVersion: drawing.rowVersion }, shapesBody)
  const [preview, setPreview] = useState(false)
  const [copying, setCopying] = useState<'floors' | 'buildings' | null>(null)
  const form = useFormDialog(reload)
  const saved = save.state === 'saved'
  const { shapes } = save.marks
  const units = building.units.filter((u) => u.floor === drawing.floor)
  const any = marksOnAny(drawings, drawing, shapes)
  const marked = units.filter((u) => shapes[u.id])
  const missing = units.filter((u) => !shapes[u.id] && u.status !== 'notForSale').map((u) => u.number)
  const types = new Map(building.unitTypes.map((t) => [t.id, t.name]))
  const show = (visible: boolean) => send('PUT', `${at}/visible`, { rowVersion: save.rowVersion, visible })
  const hide = async () => {
    const r = await show(false)
    say(r.ok ? '' : failureText(r, a), !r.ok)
    reload()
  }
  return (
    <>
      <div className="plan-actions">
        <p className="muted">{drawing.isVisible ? a.floorLive : a.floorNotLive}</p>
        <div className="head-actions">
          <DrawingUpload units url={`${at}/upload`} pageQuestion={a.floorPage} rowVersion={save.rowVersion} label={a.planNewDrawing} plain say={say} done={reload} disabled={!saved} />
          <button className="button plain" disabled={!saved} onClick={() => form.open({ title: a.floorRemoveAsk(floorName(drawing.floor)), fields: [], submitLabel: a.floorRemove, submit: () => send('POST', `${at}/remove`, { rowVersion: save.rowVersion }), done: () => say('') })}>{a.floorRemove}</button>
          <button className="button plain" disabled={marked.length === 0} onClick={() => setPreview(!preview)}>{preview ? a.planBack : a.preview}</button>
          {building.floors.length > 1 && <button className="button plain" disabled={!saved || marked.length === 0} onClick={() => setCopying('floors')}>{a.floorCopy}</button>}
          <button className="button plain" disabled={!saved || !any} onClick={() => setCopying('buildings')}>{a.buildingCopy}</button>
          {drawing.isVisible ? <button className="button plain" disabled={!saved} onClick={() => void hide()}>{a.floorHide}</button> : (
            <button className="button" disabled={!saved || marked.length === 0} onClick={() => form.open({
              title: a.floorShowAsk(floorName(drawing.floor)), text: missing.length ? a.floorMissing(missing.slice(0, 8).join(', ') + (missing.length > 8 ? '…' : '')) : undefined, fields: [], submitLabel: a.floorShow,
              submit: () => show(true), done: () => say(''),
            })}>{a.floorShow}</button>
          )}
        </div>
      </div>
      {preview ? <Preview drawing={drawing} marks={save.marks} url={url} building={building} /> : (
        <PlanEditor units plan={drawing} fileUrl={`${url}/files/${drawing.fileId}`} marks={save.marks} change={save.change} locked={save.state === 'conflict'} live={drawing.isVisible}
          buildings={units.map((u) => ({ id: u.id, code: u.number, name: types.get(u.unitTypeId)!, zone: null }))} zoneWord={null} status={<SaveStatus units save={save} reload={reload} />} />
      )}
      {form.dialog}
      {copying === 'floors' && <CopyFloor drawing={drawing} rowVersion={save.rowVersion} marked={marked} drawings={drawings} building={building} url={`${at}/copy`} close={() => setCopying(null)} done={(count) => {
        setCopying(null)
        say(a.floorCopied(number(count)))
        reload()
      }} changed={() => {
        setCopying(null)
        say(a.floorCopyChanged, true)
        reload()
      }} />}
      {copying === 'buildings' && <CopyBuilding title={a.buildingCopyTitle(text(building.name))} url={url} visible={drawings.every((d) => d.isVisible)} close={() => setCopying(null)} done={(count) => {
        setCopying(null)
        say(a.buildingCopied(number(count)))
      }} changed={() => {
        setCopying(null)
        say(a.buildingCopyChanged, true)
        reload()
      }} />}
    </>
  )
}

/** The same map buyers use, with live statuses. */
function Preview({ drawing, marks, url, building }: { drawing: FloorDrawingItem; marks: Marks; url: string; building: BuildingInventory }) {
  const w = useWorkspace()
  const units = building.units.flatMap((u) => (u.status === 'notForSale' ? [] : [{ id: u.id, number: u.number, status: u.status }]))
  return (
    <div className="plan-preview">
      <FloorMap units={units} linkTo={() => `${w.home}/buildings/${building.id}`}
        drawing={{ floor: drawing.floor, imageUrl: `${url}/files/${drawing.fileId}`, width: drawing.width, height: drawing.height, shapes: units.flatMap((u) => (marks.shapes[u.id] ? [{ unitNumber: u.number, points: marks.shapes[u.id] }] : [])) }} />
    </div>
  )
}
