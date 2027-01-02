import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import type { Finishing } from '../api/types.ts'
import { send, useLoad, type Failure } from './api.ts'
import { failureText, useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { Notice, PageHead, Pending } from './Shell.tsx'
import type { ImportField, ImportPreview, ImportRow, ProjectDetails, Status, UnitType } from './types.ts'

type Kind = ImportRow['kind']
const maxBytes = 5_000_000
const shownRows = 200

export function ImportAdmin() {
  const { id } = useParams()
  const { a, t, lang, text, number, money, floorName } = useAdmin()
  const w = useWorkspace()
  const project = useLoad<ProjectDetails>(`${w.api}/projects/${id}`)
  const types = useLoad<UnitType[]>(`${w.api}/projects/${id}/unit-types`)
  const [file, setFile] = useState<File | null>(null)
  const [preview, setPreview] = useState<ImportPreview | null>(null)
  const [kind, setKind] = useState<Kind>('changed')
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState('')
  const [done, setDone] = useState<{ added: number; changed: number } | null>(null)

  if (w.importAccess === 'none') return <Notice title={a.forbidden} text={a.forbiddenText} />
  if (!project.data) return <Pending load={project} />
  if (!types.data) return <Pending load={types} />
  const p = project.data
  const url = `${w.api}/projects/${p.id}`

  const reason = (f: Failure) => {
    const code = f.errors?.file?.[0] ?? (f.status === 413 ? 'tooLarge' : undefined)
    return code ? (a.fileErrors[code] ?? a.errors.failed) : failureText(f, a)
  }
  const form = (chosen: File, token?: string) => {
    const data = new FormData()
    data.set('file', chosen)
    if (token) data.set('token', token)
    return data
  }

  async function check(chosen: File, notice = '') {
    setPreview(null)
    setDone(null)
    setProblem(notice)
    if (chosen.size > maxBytes) return setProblem(a.fileErrors.tooLarge)
    setBusy(true)
    const r = await send<ImportPreview>('POST', `${url}/import/preview`, form(chosen))
    setBusy(false)
    if (!r.ok) return setProblem(reason(r))
    setPreview(r.data)
    setKind(r.data.problems > 0 ? 'problem' : r.data.changed > 0 ? 'changed' : 'added')
  }

  async function choose(input: HTMLInputElement) {
    const picked = input.files?.[0]
    input.value = '' // So the same file can be chosen again after it is corrected.
    if (!picked) return
    try {
      // Keep a copy: browsers refuse to send a file that was saved again after it was chosen.
      const copy = new File([await picked.arrayBuffer()], picked.name)
      setFile(copy)
      await check(copy)
    } catch {
      setProblem(a.errors.failed)
    }
  }

  async function run() {
    if (!file || !preview || busy) return
    setBusy(true)
    setProblem('')
    const r = await send<{ added: number; changed: number }>('POST', `${url}/import`, form(file, preview.token))
    setBusy(false)
    if (r.ok) {
      setDone(r.data)
      setPreview(null)
      setFile(null)
      return
    }
    if (r.code === 'previewOutdated') return check(file, a.previewOutdated)
    setProblem(reason(r))
  }

  const planName = (id?: string) => {
    const plan = p.paymentPlans.find((x) => x.id === id)
    return plan ? a.planPrice(t.planTitle(plan.downPaymentPercent, plan.years)) : a.importFields.planPrice
  }
  const name = (field: ImportField, planId?: string) => (field === 'planPrice' ? planName(planId) : field === 'zone' && p.zoneWord ? text(p.zoneWord) : a.importFields[field])
  const show = (field: ImportField, value: string | null) => {
    if (value === null) return field === 'price' ? a.onRequest : field === 'planPrice' ? a.notOnPlan : a.emptyValue
    if (field === 'price' || field === 'planPrice') return money(Number(value), p.currency)
    if (field === 'finishing') return t.finishes[value as Finishing]
    if (field === 'status') return a.unitStatus[value as Status]
    if (field === 'floor') return floorName(Number(value))
    if (field === 'type') {
      const type = types.data!.find((x) => x.id === value)
      return type ? text(type.name) : value
    }
    if (field === 'zone') return value
    return number(Number(value))
  }

  const tabs: [Kind, number][] = preview ? [['problem', preview.problems], ['changed', preview.changed], ['added', preview.added]] : []
  const rows = preview?.rows.filter((r) => r.kind === kind) ?? []
  const total = preview ? preview.added + preview.changed : 0
  return (
    <>
      <PageHead title={a.importTitle} back={{ to: `${w.home}/projects/${p.id}`, label: text(p.name) }} />
      {done ? (
        <div role="status" className="notice-inline">
          <h2>{a.importDone}</h2>
          <p>{a.importDoneText(number(done.added), number(done.changed))}</p>
          <Link className="button" to={`${w.home}/projects/${p.id}`}>{a.backToProject}</Link>
        </div>
      ) : (
        <div className="import-start">
          <p>{a.importIntro}</p>
          <ul className="bullets">{(w.importAccess === 'offers' ? a.importRulesOffers : a.importRules).map((r) => <li key={r}>{r}</li>)}
            {p.zoneWord && w.importAccess === 'everything' && <li>{a.importZones(text(p.zoneWord))}</li>}
            {p.paymentPlans.some((x) => x.pricedUnits !== null) && <li>{a.importPlans}</li>}</ul>
          <div className="form-actions">
            <label className={busy ? 'button file busy' : 'button file'}>
              {file ? a.chooseAnother : a.chooseFile}
              <input type="file" accept=".xlsx" disabled={busy} onChange={(e) => void choose(e.currentTarget)} />
            </label>
            <a className="button plain" href={`${url}/units.xlsx?lang=${lang}`} download>{a.downloadUnits}</a>
          </div>
          {file && <p className="muted"><bdi>{file.name}</bdi></p>}
        </div>
      )}
      {problem && <p className="error" role="alert">{problem}</p>}
      {busy && <p role="status" className="muted">{preview ? a.importing : a.checking}</p>}

      {preview && (
        <section aria-label={a.previewTitle}>
          <h2>{a.previewTitle}</h2>
          <p>{a.unchangedText(number(preview.unchanged))}{preview.notInFile > 0 && ` ${a.notInFileText(number(preview.notInFile))}`}</p>
          {preview.released > 0 && <p className="warn"><strong>{a.releasedText(number(preview.released))}</strong></p>}
          {preview.ignoredColumns.length > 0 && <p className="muted">{a.ignoredColumns} <bdi>{preview.ignoredColumns.join(lang === 'ar' ? '، ' : ', ')}</bdi></p>}
          {preview.restrictedColumns.length > 0 && <p className="muted">{a.restrictedColumns} {preview.restrictedColumns.map((f) => name(f)).join(lang === 'ar' ? '، ' : ', ')}</p>}
          <div className="import-run">
            {preview.problems > 0 ? <p className="note">{a.fixProblems}</p>
              : total === 0 ? <p className="note">{a.nothingToImport}</p>
              : <button className="button" disabled={busy} onClick={() => void run()}>{a.importNow(number(total))}</button>}
          </div>
          <div className="segments" role="group" aria-label={a.previewTitle}>
            {tabs.map(([k, n]) => <button key={k} aria-pressed={k === kind} onClick={() => setKind(k)}>{a.rowKinds[k]} ({number(n)})</button>)}
          </div>
          {rows.length > 0 && (
            <div className="table">
              <table>
                <thead><tr><th>{a.unit}</th><th>{a.excelRow}</th><th>{kind === 'problem' ? a.whatToFix : a.details}</th></tr></thead>
                <tbody>
                  {rows.slice(0, shownRows).map((r) => (
                    <tr key={r.row}>
                      <td><bdi><strong>{[r.building, r.number].filter(Boolean).join(' / ') || '–'}</strong></bdi></td>
                      <td>{number(r.row)}</td>
                      <td className="wrap">
                        {r.errors.map((e) => (
                          <div key={e.field + e.planId + e.code}><strong>{name(e.field, e.planId)}:</strong> {a.rowErrors[e.code] ?? a.errors.invalid}{e.value && <> (<bdi>{e.value}</bdi>)</>}</div>
                        ))}
                        {r.kind === 'changed' && r.changes.map((c) => (
                          <div key={c.field + c.planId}>{name(c.field, c.planId)}: <bdi>{show(c.field, c.from)}</bdi> <span className="arrow" aria-hidden="true">{'→'}</span> <strong><bdi>{show(c.field, c.to)}</bdi></strong></div>
                        ))}
                        {r.kind === 'added' && r.changes.map((c) => <span className="fact" key={c.field + c.planId}><span className="muted">{name(c.field, c.planId)}</span> <bdi>{show(c.field, c.to)}</bdi></span>)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {rows.length > shownRows && <p className="muted">{a.showingRows(number(shownRows), number(rows.length))}</p>}
        </section>
      )}
    </>
  )
}
