import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { MasterplanMap } from '../masterplan/MasterplanMap.tsx'
import type { Pdf } from '../masterplan/pdf.ts'
import { send, useLoad, type Failure } from './api.ts'
import { failureText, useAdmin } from './messages.ts'
import { PdfPages } from './PdfPages.tsx'
import { PlanEditor } from './PlanEditor.tsx'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import type { MasterplanView, PlanDetails, ProjectDetails } from './types.ts'
import { toShapes, useAutosave, type Shapes } from './useAutosave.ts'
import { useFormDialog } from './useFormDialog.tsx'

const maxBytes = 20_000_000
const maxPdfBytes = 100_000_000 // Read in the browser and never sent, so only the computer's memory limits it.

export function MasterplanAdmin() {
  const { id } = useParams()
  const { a, text, number, dateTime } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/projects/${id}/masterplan`
  const project = useLoad<ProjectDetails>(`${w.api}/projects/${id}`)
  const load = useLoad<MasterplanView>(url)
  const [message, setMessage] = useState<{ text: string; bad: boolean } | null>(null)
  if (!project.data) return <Pending load={project} />
  if (!load.data) return <Pending load={load} />
  const p = project.data
  const { draft, published, earlier } = load.data
  const manage = w.can('manageProjects')
  const say = (text: string, bad = false) => setMessage(text ? { text, bad } : null)
  const start = async (version: number) => {
    const r = await send('POST', `${url}/draft`, { version })
    say(r.ok ? '' : failureText(r, a), !r.ok)
    load.reload()
  }
  const upload = <Upload url={url} rowVersion={draft?.rowVersion} label={draft || published ? a.planNewDrawing : a.planUpload} plain={!!(draft || published)} say={say} done={load.reload} />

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
        <Draft key={draft.fileId + draft.rowVersion} plan={draft} url={url} project={p} live={!!published} reload={load.reload} say={say} />
      ) : published ? (
        <>
          <p className="muted">{p.status === 'published' ? a.planLive : a.planLiveLater}</p>
          <Preview plan={published} shapes={toShapes(published)} url={url} project={p} />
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

function Upload({ url, rowVersion, label, plain, say, done, disabled }: {
  url: string; rowVersion?: string; label: string; plain: boolean; say: (text: string, bad?: boolean) => void; done: () => void; disabled?: boolean
}) {
  const { a } = useAdmin()
  const [busy, setBusy] = useState<'pdf' | 'upload' | null>(null)
  const [pdf, setPdf] = useState<Pdf | null>(null)
  const reason = (f: Failure) => {
    const code = f.errors?.file?.[0] ?? (f.status === 413 ? 'tooLarge' : undefined)
    return code ? (a.planErrors[code] ?? a.errors.failed) : failureText(f, a)
  }
  async function choose(input: HTMLInputElement) {
    const file = input.files?.[0]
    input.value = ''
    if (!file) return
    say('')
    // Decided by content, like on the server. Some programs save files under the wrong name.
    if ((await file.slice(0, 1024).text()).includes('%PDF-')) return openPdf(file)
    if (file.size > maxBytes) return say(a.planErrors.tooLarge, true)
    await upload(file)
  }
  const pdfFailed = (e: unknown) => {
    setBusy(null)
    const code = e instanceof Error && 'code' in e ? String(e.code) : ''
    say(a.planErrors[code] ?? a.errors.failed, true)
  }
  async function openPdf(file: File) {
    if (file.size > maxPdfBytes) return say(a.planErrors.pdfTooLarge, true)
    setBusy('pdf')
    try {
      // Loaded only now, because most people never need it.
      const opened = await (await import('../masterplan/pdf.ts')).openPdf(file)
      if (opened.pages > 1) setPdf(opened)
      else await convert(opened, 1)
    } catch (e) {
      pdfFailed(e)
    }
  }
  async function convert(opened: Pdf, page: number) {
    setPdf(null)
    try {
      const { file, outlines } = await opened.convert(page)
      await upload(file, outlines === 0)
    } catch (e) {
      pdfFailed(e)
    } finally {
      opened.close()
    }
  }
  async function upload(file: File, noOutlines = false) {
    const data = new FormData()
    data.set('file', file)
    if (rowVersion) data.set('rowVersion', rowVersion)
    setBusy('upload')
    const r = await send<{ partsLeftOut: boolean; shapesRemoved: boolean }>('POST', `${url}/upload`, data)
    setBusy(null)
    if (!r.ok) {
      say(r.code === 'changed' ? a.planChanged : reason(r), true)
      if (r.code === 'changed') done()
      return
    }
    say([noOutlines && a.pdfNoOutlines, r.data.partsLeftOut && a.planPartsLeftOut, r.data.shapesRemoved && a.planShapesRemoved].filter(Boolean).join(' '))
    done()
  }
  return <>
    <label className={`button file${plain ? ' plain' : ''}${busy || disabled ? ' busy' : ''}`}>
      {busy === 'pdf' ? a.pdfReading : busy ? a.planUploading : label}
      <input type="file" accept=".pdf,.svg,.png,.jpg,.jpeg,.webp" disabled={!!busy || disabled} onChange={(e) => void choose(e.currentTarget)} />
    </label>
    {pdf && <PdfPages pdf={pdf} choose={(page) => void convert(pdf, page)} close={() => {
      pdf.close()
      setPdf(null)
      setBusy(null)
    }} />}
  </>
}

type DraftProps = { plan: PlanDetails; url: string; project: ProjectDetails; live: boolean; reload: () => void; say: (text: string, bad?: boolean) => void }

function Draft({ plan, url, project, live, reload, say }: DraftProps) {
  const { a } = useAdmin()
  const w = useWorkspace()
  const save = useAutosave(url, plan)
  const [preview, setPreview] = useState(false)
  const form = useFormDialog(reload)
  const saved = save.state === 'saved'
  const any = Object.keys(save.shapes).length > 0
  const absent = project.buildings.filter((b) => !save.shapes[b.id]).map((b) => b.code)
  const missing = absent.slice(0, 8).join(', ') + (absent.length > 8 ? '…' : '')
  const act = async (action: 'publish' | 'discard') => {
    const r = await send('POST', `${url}/draft/${action}`, { rowVersion: save.rowVersion })
    if (!r.ok && r.code === 'changed') say(a.planChanged, true) // The reload that follows closes the dialog.
    return r
  }
  return (
    <>
      <div className="plan-actions">
        <p className="muted">{live ? a.planDraftLive : a.planDraftFirst}</p>
        <div className="head-actions">
          <Upload url={url} rowVersion={save.rowVersion} label={a.planNewDrawing} plain say={say} done={reload} disabled={!saved} />
          <button className="button plain" disabled={!saved} onClick={() => form.open({ title: live ? a.planDiscardLive : a.planDiscardAsk, fields: [], submitLabel: a.planDiscard, submit: () => act('discard'), done: () => say('') })}>{a.planDiscard}</button>
          <button className="button plain" disabled={!any} onClick={() => setPreview(!preview)}>{preview ? a.planBack : a.preview}</button>
          <button className="button" disabled={!saved || !any} onClick={() => form.open({
            title: [project.status === 'published' ? a.planPublishAsk : a.planPublishLater, missing && a.planMissing(missing)].filter(Boolean).join(' '), fields: [], submitLabel: a.publish,
            submit: () => act('publish'), done: () => say(''),
          })}>{a.publish}</button>
        </div>
      </div>
      {project.buildings.length === 0 && <p className="note">{a.planNoBuildings} <Link to={`${w.home}/projects/${project.id}`}>{a.backToProject}</Link></p>}
      {preview ? <Preview plan={plan} shapes={save.shapes} url={url} project={project} /> : (
        <PlanEditor plan={plan} fileUrl={`${url}/files/${plan.fileId}`} buildings={project.buildings} shapes={save.shapes} change={save.change} locked={save.state === 'conflict'}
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
function Preview({ plan, shapes, url, project }: { plan: PlanDetails; shapes: Shapes; url: string; project: ProjectDetails }) {
  const w = useWorkspace()
  const codes = new Map(project.buildings.map((b) => [b.id, b.code]))
  const ids = new Map(project.buildings.map((b) => [b.code, b.id]))
  return (
    <div className="plan-preview">
      <MasterplanMap highlighted={null} linkTo={(code) => `${w.home}/buildings/${ids.get(code)}`}
        plan={{ imageUrl: `${url}/files/${plan.fileId}`, width: plan.width, height: plan.height, shapes: Object.entries(shapes).flatMap(([id, points]) => (codes.has(id) ? [{ buildingCode: codes.get(id)!, points }] : [])) }}
        buildings={project.buildings.map((b) => ({ code: b.code, name: b.name, totalUnits: b.units, availableUnits: b.available, priceFrom: null }))} />
    </div>
  )
}
