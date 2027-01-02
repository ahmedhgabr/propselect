import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { send, useLoad, type Failure } from './api.ts'
import { HeadingsDialog } from './Headings.tsx'
import { PreviewRows } from './ImportPreview.tsx'
import { failureText, useAdmin } from './messages.ts'
import { MissingItems } from './MissingItems.tsx'
import { useWorkspace } from './session.ts'
import { Notice, PageHead, Pending } from './Shell.tsx'
import type { Heading, ImportPreview, ProjectDetails, UnitType } from './types.ts'

const maxBytes = 5_000_000

export function ImportAdmin() {
  const { id } = useParams()
  const { a, lang, text, number } = useAdmin()
  const w = useWorkspace()
  const project = useLoad<ProjectDetails>(`${w.api}/projects/${id}`)
  const types = useLoad<UnitType[]>(`${w.api}/projects/${id}/unit-types`)
  const [file, setFile] = useState<File | null>(null)
  const [preview, setPreview] = useState<ImportPreview | null>(null)
  const [headings, setHeadings] = useState<Heading[] | null>(null)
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

  async function match(chosen: File) {
    setBusy(true)
    const r = await send<Heading[]>('POST', `${url}/import/headings`, form(chosen))
    setBusy(false)
    if (r.ok) setHeadings(r.data)
    else setProblem(reason(r))
  }

  async function check(chosen: File, notice = '') {
    setPreview(null)
    setDone(null)
    setProblem(notice)
    if (chosen.size > maxBytes) return setProblem(a.fileErrors.tooLarge)
    setBusy(true)
    const r = await send<ImportPreview>('POST', `${url}/import/preview`, form(chosen))
    setBusy(false)
    if (r.ok) return setPreview(r.data)
    setProblem(reason(r))
    // A list in the developer's own layout: ask what its columns are instead of giving up.
    if (['noColumns', 'duplicateColumn'].includes(r.errors?.file?.[0] ?? '')) await match(chosen)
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

  const total = preview ? preview.added + preview.changed : 0
  const missing = preview?.missing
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
          <ul className="bullets">{(w.importAccess === 'offers' ? a.importRulesOffers : [a.importTemplate, ...a.importRules]).map((r) => <li key={r}>{r}</li>)}
            {p.zoneWord && w.importAccess === 'everything' && <li>{a.importZones(text(p.zoneWord))}</li>}
            {p.paymentPlans.some((x) => x.pricedUnits !== null) && <li>{a.importPlans}</li>}</ul>
          <div className="form-actions">
            <label className={busy ? 'button file busy' : 'button file'}>
              {file ? a.chooseAnother : a.chooseFile}
              <input type="file" accept=".xlsx" disabled={busy} onChange={(e) => void choose(e.currentTarget)} />
            </label>
            {w.importAccess === 'everything' && <a className="button plain" href={`${url}/units-template.xlsx?lang=${lang}`} download>{a.downloadTemplate}</a>}
            {p.buildings.some((b) => b.units > 0) && <a className="button plain" href={`${url}/units.xlsx?lang=${lang}`} download>{a.downloadUnits}</a>}
          </div>
          {file && <p className="muted"><bdi>{file.name}</bdi> <button className="link" disabled={busy} onClick={() => void match(file)}>{a.matchColumns}</button></p>}
        </div>
      )}
      {problem && <p className="error" role="alert">{problem}</p>}
      {busy && <p role="status" className="muted">{preview ? a.importing : a.checking}</p>}

      {preview && file && (
        <section aria-label={a.previewTitle}>
          <h2>{a.previewTitle}</h2>
          {missing && missing.buildings.length + missing.floors.length + missing.types.length > 0 && <MissingItems key={`missing ${preview.token}`} items={missing} url={url} done={() => {
            types.reload()
            void check(file)
          }} />}
          <div className="import-run">
            {preview.problems > 0 ? <p className="note">{a.fixProblems}</p>
              : total === 0 ? <p className="note">{a.nothingToImport}</p>
              : <button className="button" disabled={busy} onClick={() => void run()}>{a.importNow(number(total))}</button>}
          </div>
          <PreviewRows key={preview.token} preview={preview} project={p} types={types.data} />
        </section>
      )}
      {headings && file && <HeadingsDialog headings={headings} project={p} url={url} close={() => setHeadings(null)} done={() => {
        setHeadings(null)
        void check(file)
      }} />}
    </>
  )
}
