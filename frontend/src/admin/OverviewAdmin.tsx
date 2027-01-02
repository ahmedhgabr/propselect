import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useLoad } from './api.ts'
import { useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import type { Overview, Status, StockGroup } from './types.ts'

/** In the order of a sale. Units that aren't for sale are left out of the sums. */
const shown: Status[] = ['available', 'reserved', 'sold']
type Sum = { units: number; value: number; unpriced: number }

const sum = (groups: StockGroup[], status: Status): Sum =>
  groups.filter((g) => g.status === status).reduce((s, g) => ({ units: s.units + g.units, value: s.value + g.value, unpriced: s.unpriced + g.unpriced }), { units: 0, value: 0, unpriced: 0 })

/** Where sales stand: units and their list value, where requests come from, and which units are asked for most. */
export function OverviewAdmin() {
  const { a, text, number, money, date } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<Overview>(`${w.api}/overview`)
  const [chosen, setChosen] = useState('')
  const [by, setBy] = useState<'building' | 'type'>('building')
  const d = load.data
  if (!d) return <Pending load={load} />
  const project = d.projects.length === 1 ? d.projects[0] : d.projects.find((p) => p.id === chosen)
  const stock = d.stock.filter((g) => !project || g.projectId === project.id)
  // Money in different currencies can't be added up.
  const currencies = new Set(d.projects.filter((p) => stock.some((g) => g.projectId === p.id)).map((p) => p.currency))
  const currency = project?.currency ?? (currencies.size === 1 ? [...currencies][0] : null)
  const rows = !project
    ? d.projects.map((p) => ({ id: p.id, name: text(p.name), currency: p.currency, groups: stock.filter((g) => g.projectId === p.id) }))
    : by === 'building'
      ? d.buildings.filter((b) => b.projectId === project.id).map((b) => ({ id: b.id, name: text(b.name), currency: project.currency, groups: stock.filter((g) => g.buildingId === b.id) }))
      : d.types.map((t) => ({ id: t.id, name: text(t.name), currency: project.currency, groups: stock.filter((g) => g.unitTypeId === t.id) }))
  const withUnits = rows.filter((r) => r.groups.length > 0)
  const unpriced = shown.reduce((n, s) => n + sum(stock, s).unpriced, 0)
  const asked = d.requests?.mostAsked.filter((u) => !project || u.projectId === project.id).slice(0, 10) ?? []
  return (
    <>
      <PageHead title={a.overview} />
      {d.projects.length > 1 && (
        <div className="unit-filters"><div className="field"><label htmlFor="of-project">{a.project}</label><select id="of-project" value={chosen} onChange={(e) => setChosen(e.target.value)}>
          <option value="">{a.allProjects}</option>
          {d.projects.map((p) => <option key={p.id} value={p.id}>{text(p.name)}</option>)}
        </select></div></div>
      )}
      {stock.length === 0 ? <p>{a.noUnits}</p> : <>
        <dl className="tiles">
          {shown.map((s) => {
            const x = sum(stock, s)
            return <div key={s}><dt><i className={`swatch ${s}`} />{a.unitStatus[s]}</dt><dd><strong>{number(x.units)}</strong>{currency && <span>{money(x.value, currency)}</span>}</dd></div>
          })}
        </dl>
        <p className="muted small">{a.listValueNote}{unpriced > 0 && ` ${a.unpricedNote(number(unpriced))}`}</p>
        <section>
          <div className="section-head"><h2>{a.stock}</h2>
            {project && <div className="segments" role="group" aria-label={a.stock}>
              <button aria-pressed={by === 'building'} onClick={() => setBy('building')}>{a.byBuilding}</button><button aria-pressed={by === 'type'} onClick={() => setBy('type')}>{a.byType}</button>
            </div>}</div>
          <div className="table"><table className="stock" role="table">
            <thead role="rowgroup"><tr role="row"><th role="columnheader">{!project ? a.project : by === 'building' ? a.importFields.building : a.type}</th><th aria-hidden="true" />{shown.map((s) => <th key={s} role="columnheader" className="amount"><i className={`swatch ${s}`} />{a.unitStatus[s]}</th>)}</tr></thead>
            <tbody role="rowgroup">{withUnits.map((r) => {
              const sums = shown.map((s) => ({ status: s, ...sum(r.groups, s) }))
              const all = sums.reduce((n, x) => n + x.units, 0)
              return (
                <tr key={r.id} role="row">
                  <td role="cell">{!project ? <button className="link" onClick={() => setChosen(r.id)}>{r.name}</button> : by === 'building' ? <Link to={`${w.home}/buildings/${r.id}`}>{r.name}</Link> : r.name}</td>
                  <td className="bar-cell" aria-hidden="true"><div className="stock-bar">{sums.filter((x) => x.units > 0).map((x) => <i key={x.status} className={x.status} style={{ flexGrow: x.units }} title={`${a.unitStatus[x.status]}: ${number(x.units)} / ${number(all)}`} />)}</div></td>
                  {sums.map((x) => <td key={x.status} role="cell" className="amount" data-label={a.unitStatus[x.status]}><strong>{number(x.units)}</strong>{x.value > 0 && <span className="change">{money(x.value, r.currency)}</span>}</td>)}
                </tr>
              )
            })}</tbody>
          </table></div>
        </section>
      </>}
      {d.requests && <Requests requests={d.requests} projectId={project?.id} />}
      {d.requests && (
        <section>
          <h2>{a.mostAsked}</h2>
          <p className="muted small">{a.sinceWeek(date(d.requests.weeks[0]))}</p>
          {asked.length === 0 ? <p>{a.noRequestsYet}</p> : (
            <ul className="rows">{asked.map((u) => (
              <li key={u.unitId}><span><Link to={`${w.home}/buildings/${u.buildingId}`}><strong>{u.buildingCode} · {u.number}</strong></Link>{!project && <span className="muted"> {text(d.projects.find((p) => p.id === u.projectId)!.name)}</span>}</span><span className={`tag ${u.status}`}>{a.unitStatus[u.status]}</span><span>{a.requestsCount(number(u.requests))}</span></li>
            ))}</ul>
          )}
        </section>
      )}
    </>
  )
}

/** One row of small columns for each source, all on the same scale. */
function Requests({ requests, projectId }: { requests: NonNullable<Overview['requests']>; projectId?: string }) {
  const { a, number, date } = useAdmin()
  const sources = requests.sources.filter((s) => !projectId || s.projectId === projectId)
  const total = (weeks: number[]) => weeks.reduce((x, y) => x + y, 0)
  const add = (lists: number[][]) => requests.weeks.map((_, i) => lists.reduce((n, l) => n + l[i], 0))
  // Requests without a link are one source, whichever project they were for.
  const direct = sources.filter((s) => s.source === null)
  const rows = [
    ...(direct.length > 0 ? [{ key: 'direct', name: a.noLink, broker: false, weeks: add(direct.map((s) => s.weeks)) }] : []),
    ...sources.filter((s) => s.source !== null).map((s, i) => ({ key: `${s.projectId}${i}`, name: s.source!, broker: s.byBroker, weeks: s.weeks })),
  ].sort((x, y) => total(y.weeks) - total(x.weeks))
  const all = add(rows.map((r) => r.weeks))
  const most = Math.max(1, ...all)
  const last = requests.weeks.length - 1
  const bars = (weeks: number[]) => (
    <div className="weeks">{weeks.map((n, i) => <span key={i} title={`${a.weekOf(date(requests.weeks[i]))}: ${number(n)}`}><i style={{ height: `${(n / most) * 100}%` }} /></span>)}</div>
  )
  return (
    <section>
      <h2>{a.requestsPerWeek}</h2>
      <p className="muted small">{a.sinceWeek(date(requests.weeks[0]))} {a.sourcesNote}</p>
      {rows.length === 0 ? <p>{a.noRequestsYet}</p> : <>
        <div className="table"><table className="sources">
          <thead><tr><th>{a.sourceOf}</th><th>{a.lastWeeks(number(requests.weeks.length))}</th><th className="amount now">{a.thisWeek}</th><th className="amount">{a.total}</th></tr></thead>
          <tbody>
            <tr><td><strong>{a.allSources}</strong></td><td>{bars(all)}</td><td className="amount now">{number(all[last])}</td><td className="amount"><strong>{number(total(all))}</strong></td></tr>
            {rows.length > 1 && rows.map((r) => <tr key={r.key}><td><bdi>{r.name}</bdi>{r.broker && <span className="change">{a.broker}</span>}</td><td>{bars(r.weeks)}</td><td className="amount now">{number(r.weeks[last])}</td><td className="amount"><strong>{number(total(r.weeks))}</strong></td></tr>)}
          </tbody>
        </table></div>
        <details>
          <summary>{a.numbersByWeek}</summary>
          <div className="table"><table>
            <thead><tr><th>{a.week}</th><th>{a.allSources}</th>{rows.length > 1 && rows.map((r) => <th key={r.key}><bdi>{r.name}</bdi></th>)}</tr></thead>
            <tbody>{requests.weeks.map((day, i) => <tr key={day}><td>{date(day)}</td><td>{number(all[i])}</td>{rows.length > 1 && rows.map((r) => <td key={r.key}>{number(r.weeks[i])}</td>)}</tr>)}</tbody>
          </table></div>
        </details>
      </>}
    </section>
  )
}
