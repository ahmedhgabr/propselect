import { useEffect, useState } from 'react'
import { send, useLoad } from './api.ts'
import { choiceOf, fromChoice, useFieldChoices } from './importFields.ts'
import { anyProblem, useAdmin } from './messages.ts'
import { statuses, type FeedDetails, type ProjectDetails, type SourceField, type SourceModel, type SourceValue, type Status } from './types.ts'

/** Shows once where a project's units are in Odoo and what each field means. */
export function OdooMatching({ url, odoo, project, feed: f, cancel, saved }: { url: string; odoo: string; project: ProjectDetails; feed: FeedDetails | null; cancel?: () => void; saved: () => void }) {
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
    const r = await send('PUT', `${url}/unit-source/odoo`, {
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
      {model && !fields && !problem && <p role="status" className="muted">{a.sourceReading('Odoo')}</p>}
      {fields && <>
        <h2>{a.odooWhichUnits}</h2>
        <div className="pair">
          <div className="field"><label htmlFor="odoo-filter">{a.odooFilterField}</label><select id="odoo-filter" value={filter.field} onChange={(e) => setFilter({ field: e.target.value, value: '' })}><option value="">{a.odooAllRecords}</option>{options}</select></div>
          {filter.field && <div className="field"><label htmlFor="odoo-value">{a.odooFilterValue}</label><select id="odoo-value" value={filter.value} onChange={(e) => setFilter({ ...filter, value: e.target.value })}><option value="">{places ? a.choose : a.sourceReading('Odoo')}</option>{places?.map((v) => <option key={v.value} value={v.value}>{v.label}</option>)}</select></div>}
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
          {!states ? <p role="status" className="muted">{a.sourceReading('Odoo')}</p> : (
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
