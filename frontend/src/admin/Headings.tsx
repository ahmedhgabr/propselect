import { useState } from 'react'
import { send } from './api.ts'
import { Dialog } from './Form.tsx'
import { choiceOf, fromChoice, useFieldChoices } from './importFields.ts'
import { anyProblem, useAdmin } from './messages.ts'
import type { Heading, ProjectDetails } from './types.ts'

/** Says once what each column of the developer's own file means. */
export function HeadingsDialog({ headings, project, url, close, done }: { headings: Heading[]; project: ProjectDetails; url: string; close: () => void; done: () => void }) {
  const { a } = useAdmin()
  const choices = useFieldChoices(project)
  const [chosen, setChosen] = useState<Record<string, string>>(() => Object.fromEntries(headings.map((h) => [h.key, choiceOf(h.field, h.planId)])))
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState('')
  async function save() {
    setBusy(true)
    const r = await send('PUT', `${url}/import/headings`, { headings: headings.map((h) => ({ key: h.key, ...fromChoice(chosen[h.key]) })) })
    setBusy(false)
    if (r.ok) return done()
    setProblem(anyProblem(r, a))
  }
  return (
    <Dialog title={a.matchColumns} onClose={close} wide>
      <p>{a.matchColumnsText}</p>
      <div className="table">
        <table className="matches">
          <thead><tr><th>{a.fileColumn}</th><th>{a.means}</th></tr></thead>
          <tbody>
            {headings.map((h) => (
              <tr key={h.key}>
                <td><strong><bdi>{h.text}</bdi></strong>{h.sample && <span className="change">{a.firstValue} <bdi>{h.sample}</bdi></span>}</td>
                <td><select aria-label={`${a.means}: ${h.text}`} value={chosen[h.key]} onChange={(e) => setChosen({ ...chosen, [h.key]: e.target.value })}>
                  <option value="">{a.notUsed}</option>
                  {choices.map((c) => <option key={c.value} value={c.value}>{c.label}</option>)}
                </select></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {problem && <p className="error" role="alert">{problem}</p>}
      <div className="form-actions"><button className="button" disabled={busy} onClick={() => void save()}>{busy ? a.saving : a.matchSave}</button><button className="button plain" onClick={close}>{a.cancel}</button></div>
    </Dialog>
  )
}
