import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { send, useLoad } from './api.ts'
import { choiceOf, fromChoice, useFieldChoices } from './importFields.ts'
import { NotListed, PreviewRows } from './ImportPreview.tsx'
import { anyProblem, useAdmin } from './messages.ts'
import { MissingItems } from './MissingItems.tsx'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { statuses, type FeedDetails, type FeedView, type ImportPreview, type ProjectDetails, type SourceField, type SourceModel, type SourceValue, type Status, type UnitType } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

const rhythms = [1, 6, 24]

/** Reads a project's units from the workspace's Odoo: match once, check, and then let Odoo lead if wanted. */
export function OdooUnitsAdmin() {
  const { id } = useParams()
  const { a, text, number, dateTime } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/projects/${id}`
  const project = useLoad<ProjectDetails>(url)
  const types = useLoad<UnitType[]>(`${url}/unit-types`)
  const load = useLoad<FeedView>(`${url}/odoo-units`)
  const form = useFormDialog(load.reload)
  const [editing, setEditing] = useState(false)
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
  const planIds = new Set(p.paymentPlans.map((x) => x.id))
  const leads = f?.matches.filter((m) => ['price', 'status'].includes(m.field) || (m.planId && planIds.has(m.planId))) ?? []

  async function check(notice = '') {
    setBusy(true)
    setPreview(null)
    setDone('')
    setProblem(notice)
    const r = await send<ImportPreview>('POST', `${url}/odoo-units/preview`)
    setBusy(false)
    if (r.ok) setPreview(r.data)
    else setProblem(r.errors?.file ? (a.odooFileErrors[r.errors.file[0]] ?? a.fileErrors[r.errors.file[0]] ?? a.errors.failed) : anyProblem(r, a))
  }
  async function run() {
    setBusy(true)
    setProblem('')
    const r = await send<{ added: number; changed: number }>('POST', `${url}/odoo-units/import`, { token: preview?.token })
    setBusy(false)
    if (r.ok) {
      setPreview(null)
      setDone(a.importDoneText(number(r.data.added), number(r.data.changed)))
      load.reload()
    } else if (r.code === 'previewOutdated') await check(a.odooOutdated)
    else setProblem(anyProblem(r, a))
  }
  const choosePace = () => form.open({
    title: a.odooLead, text: a.odooLeadText,
    fields: [
      { name: 'inCharge', label: a.odooLeadOn, type: 'checkbox', value: f!.inCharge },
      { name: 'everyHours', label: a.odooPace, type: 'select', value: f!.inCharge ? f!.everyHours : 6, options: [...rhythms.map((h) => ({ value: String(h), label: a.odooEvery[h] })), { value: '', label: a.odooOnRequest }] },
    ],
    submit: (v) => send('PUT', `${url}/odoo-units/run`, { inCharge: v.inCharge, everyHours: v.everyHours === null ? null : Number(v.everyHours) }),
  })

  if (!connected) return <><PageHead title={a.odooUnits} back={back} /><p>{a.odooConnectFirst}</p><Link className="button" to={`${w.home}/odoo`}>{a.odooConnect}</Link></>
  const total = preview ? preview.added + preview.changed : 0
  return (
    <>
      <PageHead title={a.odooUnits} back={back} tag={f?.inCharge && <span className="tag published">{a.odooLeads}</span>}>
        {f && !editing && <><button className="button" disabled={busy} onClick={() => void check()}>{a.odooReadNow}</button><button className="button plain" onClick={() => setEditing(true)}>{a.odooMatching}</button></>}
      </PageHead>
      {(!f || editing) ? <Matching url={url} odoo={`${w.api}/integrations/odoo`} project={p} feed={f} cancel={f ? () => setEditing(false) : undefined} saved={() => {
        setEditing(false)
        load.reload()
        void check()
      }} /> : <>
        {f.problem && <div className="note" role="status"><strong>{a.errors[f.problem] ?? a.errors.failed}</strong><p>{a.odooUnitsSilent}{f.nextReadAt && <> {a.odooNext} {dateTime(f.nextReadAt)}.</>}</p></div>}
        <dl className="facts crm-facts">
          <div><dt>{a.odooModel}</dt><dd><bdi>{f.model}</bdi>{f.filterLabel && <> · <bdi>{f.filterLabel}</bdi></>}</dd></div>
          <div><dt>{a.odooLastRead}</dt><dd>{f.lastReadAt ? dateTime(f.lastReadAt) : a.odooNever}</dd></div>
          {f.nextReadAt && !f.problem && <div><dt>{a.odooNextRead}</dt><dd>{dateTime(f.nextReadAt)}</dd></div>}
        </dl>
        {f.report && <p>{a.odooReport(number(f.report.changed))}{f.report.newUnits > 0 && f.inCharge && ` ${a.odooReportNew(number(f.report.newUnits))}`}{f.report.problems > 0 && ` ${a.odooReportProblems(number(f.report.problems))}`}</p>}
        {!!f.report?.missingCount && <NotListed units={f.report.missing} count={f.report.missingCount} />}
        <section>
          <h2>{a.odooLead}</h2>
          <p>{f.inCharge ? <>{a.odooLeadsNow} {f.everyHours ? a.odooEvery[f.everyHours] : a.odooOnRequest}.</> : f.isConfirmed ? a.odooLeadOff : a.odooLeadFirst}</p>
          {leads.length > 0 && f.isConfirmed && <button className="button plain" onClick={choosePace}>{a.edit}</button>}
        </section>
        {done && <p role="status" className="note"><strong>{a.importDone}</strong> {done}</p>}
      </>}
      {problem && <p className="error" role="alert">{problem}</p>}
      {busy && <p role="status" className="muted">{preview ? a.importing : a.odooReading}</p>}
      {preview && !editing && (
        <section aria-label={a.previewTitle}>
          <h2>{a.previewTitle}</h2>
          {preview.missing.buildings.length + preview.missing.floors.length + preview.missing.types.length > 0 && <MissingItems key={`missing ${preview.token}`} items={preview.missing} url={url} done={() => {
            types.reload()
            void check()
          }} />}
          <div className="import-run">
            {total > 0 || !f?.isConfirmed ? <button className="button" disabled={busy || (total === 0 && preview.unchanged === 0)} onClick={() => void run()}>{total > 0 ? a.importNow(number(total)) : a.odooConfirm}</button> : <p className="note">{a.odooSame}</p>}
            {preview.problems > 0 && <p className="muted">{a.odooSkips(number(preview.problems))}</p>}
          </div>
          <PreviewRows key={preview.token} preview={preview} project={p} types={types.data} fromOdoo />
        </section>
      )}
      {f && !editing && <p><button className="link danger" onClick={() => form.open({ title: a.odooForgetAsk, text: a.odooForgetText, fields: [], submitLabel: a.odooForget, submit: () => send('DELETE', `${url}/odoo-units`), done: () => setPreview(null) })}>{a.odooForget}</button></p>}
      {form.dialog}
    </>
  )
}

function Matching({ url, odoo, project, feed: f, cancel, saved }: { url: string; odoo: string; project: ProjectDetails; feed: FeedDetails | null; cancel?: () => void; saved: () => void }) {
  const { a } = useAdmin()
  const choices = useFieldChoices(project)
  const models = useLoad<SourceModel[]>(`${odoo}/models`)
  const [model, setModel] = useState(f?.model ?? '')
  const [typed, setTyped] = useState(model)
  const [fields, setFields] = useState<SourceField[] | null>(null)
  const [matches, setMatches] = useState<Record<string, string>>(() => Object.fromEntries(f?.matches.map((m) => [choiceOf(m.field, m.planId), m.source]) ?? []))
  const [filter, setFilter] = useState({ field: f?.filterField ?? '', value: f?.filterValue ?? '' })
  const [words, setWords] = useState<Record<string, Status>>(() => Object.fromEntries(f?.statuses.map((s) => [s.value, s.status]) ?? []))
  const [problem, setProblem] = useState('')
  const [busy, setBusy] = useState(false)
  const places = useValues(model && filter.field ? `${odoo}/models/${model}/fields/${filter.field}/values` : null)
  const states = useValues(model && matches.status ? `${odoo}/models/${model}/fields/${matches.status}/values` : null)

  useEffect(() => {
    if (!model) return
    let current = true
    void send<SourceField[]>('GET', `${odoo}/models/${model}/fields`).then((r) => {
      if (!current) return
      setFields(r.ok ? r.data : null)
      setProblem(r.ok ? '' : anyProblem(r, a))
    })
    return () => { current = false }
  }, [model, odoo, a])

  async function save() {
    setBusy(true)
    const r = await send('PUT', `${url}/odoo-units`, {
      model, filterField: filter.field || null, filterValue: filter.field ? filter.value : null, filterLabel: places?.find((v) => v.value === filter.value)?.label ?? null,
      matches: choices.filter((c) => matches[c.value]).map((c) => ({ ...fromChoice(c.value), source: matches[c.value] })),
      statuses: (states ?? []).filter((s) => words[s.value]).map((s) => ({ value: s.value, status: words[s.value] })),
    })
    setBusy(false)
    if (r.ok) saved()
    else setProblem(r.errors?.filterValue ? a.odooChoosePlace : anyProblem(r, a))
  }
  const options = fields?.map((x) => <option key={x.name} value={x.name}>{x.label} ({x.name})</option>)
  return (
    <div className="matching">
      <p>{a.odooMatchText}</p>
      <form className="model" onSubmit={(e) => {
        e.preventDefault()
        setFields(null)
        setModel(typed.trim())
      }}>
        <div className="field">
          <label htmlFor="odoo-model">{a.odooModel}</label>
          <input id="odoo-model" list="odoo-models" dir="ltr" autoComplete="off" value={typed} onChange={(e) => setTyped(e.target.value)} aria-describedby="odoo-model-hint" />
          <datalist id="odoo-models">{models.data?.map((m) => <option key={m.name} value={m.name}>{m.label}</option>)}</datalist>
          <span className="muted small" id="odoo-model-hint">{a.odooModelHint}</span>
        </div>
        <button className="button plain" disabled={!typed.trim()}>{a.odooShowFields}</button>
      </form>
      {problem && <p className="error" role="alert">{problem}</p>}
      {model && !fields && !problem && <p role="status" className="muted">{a.odooReading}</p>}
      {fields && <>
        <h2>{a.odooWhichUnits}</h2>
        <div className="pair">
          <div className="field"><label htmlFor="odoo-filter">{a.odooFilterField}</label><select id="odoo-filter" value={filter.field} onChange={(e) => setFilter({ field: e.target.value, value: '' })}><option value="">{a.odooAllRecords}</option>{options}</select></div>
          {filter.field && <div className="field"><label htmlFor="odoo-value">{a.odooFilterValue}</label><select id="odoo-value" value={filter.value} onChange={(e) => setFilter({ ...filter, value: e.target.value })}><option value="">{places ? a.choose : a.odooReading}</option>{places?.map((v) => <option key={v.value} value={v.value}>{v.label}</option>)}</select></div>}
        </div>
        <h2>{a.odooFields}</h2>
        <p className="muted">{a.odooFieldsHint}</p>
        <div className="pairs">
          {choices.map((c) => (
            <div className="field" key={c.value}>
              <label htmlFor={`m-${c.value}`}>{c.label}{['building', 'number'].includes(c.value) && ` (${a.needed})`}</label>
              <select id={`m-${c.value}`} value={matches[c.value] ?? ''} onChange={(e) => setMatches({ ...matches, [c.value]: e.target.value })}><option value="">{a.notUsed}</option>{options}</select>
            </div>
          ))}
        </div>
        {matches.status && <>
          <h2>{a.odooStatuses}</h2>
          <p className="muted">{a.odooStatusesHint}</p>
          {!states ? <p role="status" className="muted">{a.odooReading}</p> : (
            <div className="pairs">
              {states.map((s) => (
                <div className="field" key={s.value}>
                  <label htmlFor={`s-${s.value}`}><bdi>{s.label}</bdi></label>
                  <select id={`s-${s.value}`} value={words[s.value] ?? ''} onChange={(e) => setWords({ ...words, [s.value]: e.target.value as Status })}><option value="">{a.choose}</option>{statuses.map((x) => <option key={x} value={x}>{a.unitStatus[x]}</option>)}</select>
                </div>
              ))}
            </div>
          )}
        </>}
        {f?.inCharge && <p className="note">{a.odooMatchAgain}</p>}
        <div className="form-actions"><button className="button" disabled={busy || !matches.building || !matches.number} onClick={() => void save()}>{busy ? a.saving : a.odooSaveCheck}</button></div>
      </>}
      {cancel && <button className="button plain" onClick={cancel}>{a.cancel}</button>}
    </div>
  )
}

/** The values found in one field of Odoo, or nothing while they are on their way. */
function useValues(url: string | null) {
  const [found, setFound] = useState<{ url: string; values: SourceValue[] } | null>(null)
  useEffect(() => {
    if (!url) return
    let current = true
    void send<SourceValue[]>('GET', url).then((r) => current && setFound({ url, values: r.ok ? r.data : [] }))
    return () => { current = false }
  }, [url])
  return found && found.url === url ? found.values : null
}
