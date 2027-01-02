import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { send, useLoad, type Failure } from './api.ts'
import { CopyText } from './CopyText.tsx'
import { Dialog } from './Form.tsx'
import { HeadingsDialog } from './Headings.tsx'
import { NotListed, PreviewRows } from './ImportPreview.tsx'
import { anyProblem, useAdmin } from './messages.ts'
import { MissingItems } from './MissingItems.tsx'
import { OdooMatching } from './OdooMatching.tsx'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { systemGuide } from './systemGuide.ts'
import type { FeedView, Heading, ImportPreview, ProjectDetails, SourceKind, UnitType } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

const rhythms = [1, 6, 24]
const kinds: SourceKind[] = ['sheet', 'odoo', 'system']

/** Lets a project follow an online sheet, Odoo or another system: connect once, check, and then put it in charge if wanted. */
export function SourceAdmin() {
  const { id } = useParams()
  const { a, text, number, dateTime } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/projects/${id}`
  const project = useLoad<ProjectDetails>(url)
  const types = useLoad<UnitType[]>(`${url}/unit-types`)
  const load = useLoad<FeedView>(`${url}/unit-source`)
  const form = useFormDialog(load.reload)
  const [matching, setMatching] = useState(false)
  const [headings, setHeadings] = useState<Heading[] | null>(null)
  const [key, setKey] = useState('')
  const [preview, setPreview] = useState<ImportPreview | null>(null)
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState('')
  const [done, setDone] = useState('')
  if (!project.data) return <Pending load={project} />
  if (!types.data) return <Pending load={types} />
  if (!load.data) return <Pending load={load} />
  const p = project.data
  const { connected, feed: f } = load.data
  const back = { to: `${w.home}/projects/${p.id}`, label: text(p.name) }
  const name = f && f.kind !== 'odoo' ? f.model : 'Odoo'
  const planIds = new Set(p.paymentPlans.map((x) => x.id))
  const leads = f?.matches.filter((m) => ['price', 'status'].includes(m.field) || (m.planId && planIds.has(m.planId))) ?? []
  const pace = f?.kind === 'system' ? a.systemQuiet : a.sourceEvery

  const reason = (r: Failure) => {
    const code = r.errors?.file?.[0]
    return code ? ((f?.kind !== 'sheet' && a.sourceFileErrors[code]) || (a.fileErrors[code] ?? a.errors.failed)) : anyProblem(r, a)
  }
  async function match() {
    setBusy(true)
    const r = await send<Heading[]>('POST', `${url}/unit-source/sheet/headings`)
    setBusy(false)
    if (r.ok) setHeadings(r.data)
    else setProblem(reason(r))
  }
  async function check(notice = '') {
    setBusy(true)
    setPreview(null)
    setDone('')
    setProblem(notice)
    const r = await send<ImportPreview>('POST', `${url}/unit-source/preview`)
    setBusy(false)
    if (r.ok) return setPreview(r.data)
    setProblem(reason(r))
    // Only a sheet has headings, and the developer's own are asked about once.
    if (['noColumns', 'duplicateColumn'].includes(r.errors?.file?.[0] ?? '')) await match()
  }
  async function run() {
    setBusy(true)
    setProblem('')
    const r = await send<{ added: number; changed: number }>('POST', `${url}/unit-source/import`, { token: preview?.token })
    setBusy(false)
    if (r.ok) {
      setPreview(null)
      setDone(a.importDoneText(number(r.data.added), number(r.data.changed)))
      load.reload()
    } else if (r.code === 'previewOutdated') await check(a.sourceOutdated)
    else setProblem(anyProblem(r, a))
  }
  const choosePace = () => form.open({
    title: a.sourceLead, text: a.sourceLeadText(name),
    fields: [
      { name: 'inCharge', label: a.sourceLeadOn(name), type: 'checkbox', value: f!.inCharge },
      { name: 'everyHours', label: f!.kind === 'system' ? a.systemPace : a.sourcePace, type: 'select', value: f!.inCharge ? f!.everyHours : f!.kind === 'system' ? 24 : 6, options: [...rhythms.map((h) => ({ value: String(h), label: pace[h] })), { value: '', label: f!.kind === 'system' ? a.systemNever : a.sourceOnRequest }] },
    ],
    submit: (v) => send('PUT', `${url}/unit-source/run`, { inCharge: v.inCharge, everyHours: v.everyHours === null ? null : Number(v.everyHours) }),
  })
  const chooseSheet = () => form.open({
    title: f ? a.sheetChange : a.sheetUse, text: f?.inCharge ? a.odooMatchAgain.replace('Odoo', name) : undefined,
    fields: [{ name: 'url', label: a.sheetLink, value: f?.url, dir: 'ltr', hint: a.sheetHint }],
    submit: (v) => send('PUT', `${url}/unit-source/sheet`, v),
    done: () => void check(),
  })
  const chooseSystem = () => form.open({
    title: f ? a.systemNewKey : a.systemUse, text: f ? a.systemNewKeyText : undefined, submitLabel: a.systemCreate,
    fields: [{ name: 'name', label: a.systemName, value: f?.model, hint: a.systemNameHint }],
    submit: (v) => send('PUT', `${url}/unit-source/system`, v),
    done: (data) => setKey((data as { key: string }).key),
  })
  const choose = { sheet: chooseSheet, system: chooseSystem, odoo: () => setMatching(true) }
  const keyDialog = key && <Dialog title={a.systemKey} onClose={() => setKey('')}><p>{a.systemKeyText}</p><CopyText value={key} label={a.systemKey} button={a.copyKey} /><div className="form-actions"><button className="button plain" onClick={() => setKey('')}>{a.close}</button></div></Dialog>

  if (matching) return (
    <>
      <PageHead title={a.source} back={back} />
      {!connected ? <><p>{a.odooConnectFirst}</p><p className="head-actions"><Link className="button" to={`${w.home}/odoo`}>{a.odooConnect}</Link><button className="button plain" onClick={() => setMatching(false)}>{a.cancel}</button></p></>
        : <OdooMatching url={url} odoo={`${w.api}/integrations/odoo`} project={p} feed={f} cancel={() => setMatching(false)} saved={() => {
          setMatching(false)
          load.reload()
          void check()
        }} />}
    </>
  )
  if (!f) return (
    <>
      <PageHead title={a.source} back={back} />
      <p>{a.sourceAbout}</p>
      <ul className="sources">
        {kinds.map((k) => <li key={k}><h2>{a.sourceKinds[k][0]}</h2><p>{a.sourceKinds[k][1]}</p><button className="button plain" aria-label={`${a.choose}: ${a.sourceKinds[k][0]}`} onClick={choose[k]}>{a.choose}</button></li>)}
      </ul>
      {form.dialog}
      {keyDialog}
    </>
  )

  const total = preview ? preview.added + preview.changed : 0
  const system = f.kind === 'system'
  // Importing also says that the list looks right, even when nothing in it is new.
  const unconfirmed = !f.isConfirmed || f.problem === 'sourceChanged'
  return (
    <>
      <PageHead title={a.source} back={back} tag={f.inCharge && <span className="tag published">{a.sourceLeads(name)}</span>}>
        <button className="button" disabled={busy} onClick={() => void check()}>{system ? a.systemCheck : a.sourceRead(name)}</button>
        {f.kind === 'odoo' && <button className="button plain" onClick={() => setMatching(true)}>{a.odooMatching}</button>}
        {f.kind === 'sheet' && <><button className="button plain" disabled={busy} onClick={() => void match()}>{a.matchColumns}</button><button className="button plain" onClick={chooseSheet}>{a.sheetChange}</button></>}
        {system && <button className="button plain" onClick={chooseSystem}>{a.systemNewKey}</button>}
      </PageHead>
      {f.problem && <div className="note" role="status"><strong>{a.errors[f.problem] ?? a.errors.failed}</strong><p>{a.sourceSilent}{!system && f.nextReadAt && <> {a.odooNext} {dateTime(f.nextReadAt)}.</>}</p></div>}
      <dl className="facts crm-facts">
        {f.kind === 'odoo' ? <div><dt>{a.odooModel}</dt><dd><bdi>{f.model}</bdi>{f.filterLabel && <> · <bdi>{f.filterLabel}</bdi></>}</dd></div>
          : <div><dt>{a.sourceKinds[f.kind][0]}</dt><dd><bdi>{f.model}</bdi>{f.url && <> · <a href={f.url} target="_blank" rel="noreferrer">{a.sheetShown}</a></>}</dd></div>}
        <div><dt>{system ? a.systemLast : a.sourceLastRead}</dt><dd>{f.lastReadAt ? dateTime(f.lastReadAt) : a.odooNever}</dd></div>
        {!system && f.nextReadAt && !f.problem && <div><dt>{a.sourceNextRead}</dt><dd>{dateTime(f.nextReadAt)}</dd></div>}
      </dl>
      {f.report && <p>{a.sourceReport(number(f.report.changed))}{f.report.newUnits > 0 && f.inCharge && ` ${a.sourceReportNew(number(f.report.newUnits))}`}{f.report.problems > 0 && ` ${a.sourceReportProblems(number(f.report.problems))}`}</p>}
      {!!f.report?.missingCount && <NotListed units={f.report.missing} count={f.report.missingCount} source={name} />}
      <section>
        <h2>{a.sourceLead}</h2>
        <p>{f.inCharge ? <>{a.sourceLeadsNow(name)} {f.everyHours ? <>{system ? a.systemExpects : `${a.sourcePace}:`} {pace[f.everyHours]}.</> : !system && `${a.sourcePace}: ${a.sourceOnRequest}.`}</> : f.isConfirmed ? a.sourceLeadOff(name) : a.sourceLeadFirst(name)}</p>
        {leads.length > 0 && f.isConfirmed && <button className="button plain" onClick={choosePace}>{a.edit}</button>}
      </section>
      {done && <p role="status" className="note"><strong>{a.importDone}</strong> {done}</p>}
      {problem && <p className="error" role="alert">{problem}</p>}
      {busy && <p role="status" className="muted">{preview ? a.importing : system ? a.systemChecking : a.sourceReading(name)}</p>}
      {preview && (
        <section aria-label={a.previewTitle}>
          <h2>{a.previewTitle}</h2>
          {preview.missing.buildings.length + preview.missing.floors.length + preview.missing.types.length > 0 && <MissingItems key={`missing ${preview.token}`} items={preview.missing} url={url} done={() => {
            types.reload()
            void check()
          }} />}
          <div className="import-run">
            {total > 0 || unconfirmed ? <button className="button" disabled={busy || (total === 0 && preview.unchanged === 0)} onClick={() => void run()}>{total > 0 ? a.importNow(number(total)) : a.sourceConfirm}</button> : <p className="note">{a.sourceSame(name)}</p>}
            {preview.problems > 0 && <p className="muted">{a.sourceSkips(number(preview.problems))}</p>}
          </div>
          <PreviewRows key={preview.token} preview={preview} project={p} types={types.data} source={{ kind: f.kind, name }} />
        </section>
      )}
      {system && (
        <section>
          <h2>{a.systemGuide}</h2>
          <p className="muted">{a.systemGuideText}</p>
          <CopyText value={systemGuide(window.location.origin)} label={a.systemGuide} button={a.systemGuideCopy} rows={14} />
        </section>
      )}
      <p><button className="link danger" onClick={() => form.open({ title: a.sourceForgetAsk(name), text: a.sourceForgetText, fields: [], submitLabel: a.sourceForget(name), submit: () => send('DELETE', `${url}/unit-source`), done: () => {
        setPreview(null)
        setProblem('')
        setDone('')
      } })}>{a.sourceForget(name)}</button></p>
      {form.dialog}
      {keyDialog}
      {headings && <HeadingsDialog headings={headings} project={p} url={url} close={() => setHeadings(null)} done={() => {
        setHeadings(null)
        void check()
      }} />}
    </>
  )
}
