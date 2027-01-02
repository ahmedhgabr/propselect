import { useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { MasterplanMap } from '../masterplan/MasterplanMap.tsx'
import { viaAddress } from '../via.ts'
import { send, useLoad } from './api.ts'
import { CopyText } from './CopyText.tsx'
import { useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import type { BrokerBuyers, BrokerHome, BrokerInventory, BrokerProject, BrokerUnit } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

const seesUnits = (p: BrokerProject) => p.switches.seePlan || p.switches.seePrices || p.switches.askReservations

/** A broker's first page: their number, their projects with their links, and what they asked for. */
export function BrokerHomePage() {
  const { a, text, number, date } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<BrokerHome>(`${w.api}/broker`)
  const form = useFormDialog(load.reload)
  const d = load.data
  if (!d) return <Pending load={load} />
  const shares = d.projects.some((p) => p.switches.shareLink)
  const editNumber = () => form.open({ title: a.myNumber, fields: [{ name: 'whatsApp', label: a.myNumber, value: d.whatsApp, dir: 'ltr', hint: a.myNumberHint }], submit: (v) => send('PUT', `${w.api}/broker/whatsapp`, v) })
  return (
    <>
      <PageHead title={a.myProjects}>{d.projects.some((p) => p.switches.seeBuyers) && <Link className="button plain" to={`${w.home}/broker/buyers`}>{a.myBuyers}</Link>}</PageHead>
      {shares && (d.whatsApp
        ? <p>{a.myNumber}: <bdi dir="ltr">{d.whatsApp}</bdi> <button className="link" onClick={editNumber}>{a.edit}<span className="hidden"> {a.myNumber}</span></button></p>
        : <div className="note"><p>{a.myNumberMissing}</p><button className="button" onClick={editNumber}>{a.myNumber}</button></div>)}
      {d.projects.length === 0 ? <p>{a.noMyProjects}</p> : d.projects.map((p) => (
        <section key={p.id} className="broker">
          <div className="section-head">
            <div><h2>{text(p.name)}</h2><p className="muted">{text(p.location)}</p></div>
            {seesUnits(p) && <Link className="button plain" to={`${w.home}/broker/projects/${p.id}`}>{a.seeUnits}<span className="hidden">: {text(p.name)}</span></Link>}
          </div>
          {p.linkCode ? <>
            <CopyText value={viaAddress(p.slug, p.linkCode, p.domain)} label={`${a.myLink}: ${text(p.name)}`} />
            <p className="muted small">{a.linkCounts(number(p.requests), number(p.presses))}</p>
          </> : p.switches.shareLink && <p className="muted">{a.myLinkWaits}</p>}
        </section>
      ))}
      {d.asks.length > 0 && (
        <section>
          <h2>{a.myAsks}</h2>
          <ul className="rows">
            {d.asks.map((x) => (
              <li key={x.id}>
                <span><strong>{x.buildingCode} · {x.unitNumber}</strong> <span className="muted">{text(x.projectName)}</span></span>
                <span>{a.askStates[x.state]}{x.endsOn && ` ${a.untilDay(date(x.endsOn))}`}</span>
                {x.state === 'waiting' && <button className="link" onClick={() => void send('DELETE', `${w.api}/broker/asks/${x.id}`).then(load.reload)}>{a.withdraw}<span className="hidden"> {x.unitNumber}</span></button>}
              </li>
            ))}
          </ul>
        </section>
      )}
      {form.dialog}
    </>
  )
}

/** The units of a project, with the columns that this broker may see. The filters are in the address. */
export function BrokerProjectPage() {
  const { id } = useParams()
  const { a, t, text, money, number, floorName } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<BrokerInventory>(`${w.api}/broker/projects/${id}`)
  const form = useFormDialog(load.reload)
  const [params, setParams] = useSearchParams()
  const [highlighted] = useState<string | null>(null)
  const d = load.data
  if (!d) return <Pending load={load} />
  const may = d.project.switches
  const building = d.buildings.find((b) => b.code === params.get('building'))?.code ?? ''
  const beds = params.get('beds') ?? ''
  const all = params.has('all') || !may.seePlan
  const set = (key: string, value: string) => setParams((old) => {
    const next = new URLSearchParams(old)
    if (value) next.set(key, value)
    else next.delete(key)
    return next
  }, { replace: true })
  const shown = d.units.filter((u) => (!building || u.building === building) && (!beds || u.bedrooms === Number(beds)) && (all || u.status === 'available'))
  const plans = d.plans.filter((p) => p.ownPrices)
  const here = `${w.home}/broker/projects/${id}`
  const ask = (u: BrokerUnit) => form.open({ title: a.askForUnit(`${u.building} · ${u.number}`), text: a.askForText, submitLabel: a.askFor, fields: [{ name: 'note', label: a.reservationNote, type: 'textarea', hint: a.brokerNote }], submit: (v) => send('POST', `${w.api}/broker/units/${u.id}/ask`, v) })
  return (
    <>
      <PageHead title={text(d.project.name)} back={{ to: `${w.home}/broker`, label: a.myProjects }}>
        {d.project.linkCode && <a className="button plain" href={viaAddress(d.project.slug, d.project.linkCode, d.project.domain)} target="_blank" rel="noreferrer">{a.viewPage}</a>}
      </PageHead>
      {d.masterplan && (
        <div className="broker-plan">
          <MasterplanMap plan={{ ...d.masterplan, imageUrl: `${w.api}/broker/${d.masterplan.imageUrl}` }} buildings={d.buildings} highlighted={highlighted} zoneWord={null} zone={null} openZone={() => {}}
            linkTo={(code) => `${here}?building=${encodeURIComponent(code)}`} />
        </div>
      )}
      {d.plans.length > 0 && <p className="muted">{t.paymentPlans}: {d.plans.map((p) => t.planTitle(p.downPaymentPercent, p.years)).join(' · ')}</p>}
      <div className="unit-filters">
        <div className="field"><label htmlFor="of-building">{a.buildings}</label><select id="of-building" value={building} onChange={(e) => set('building', e.target.value)}><option value="">{a.allBuildings}</option>{d.buildings.map((b) => <option key={b.code} value={b.code}>{text(b.name)}</option>)}</select></div>
        <div className="field"><label htmlFor="of-beds">{a.bedrooms}</label><select id="of-beds" value={beds} onChange={(e) => set('beds', e.target.value)}><option value="">{a.bedroomsAny}</option>{[...new Set(d.units.map((u) => u.bedrooms))].sort((x, y) => x - y).map((n) => <option key={n} value={n}>{number(n)}</option>)}</select></div>
        {may.seePlan && <label className="only-mine"><input type="checkbox" checked={!params.has('all')} onChange={(e) => set('all', e.target.checked ? '' : '1')} /> {a.onlyAvailable}</label>}
        <p role="status" className="muted">{a.unitsShown(number(shown.length), number(d.units.length))}</p>
      </div>
      {shown.length === 0 ? <p>{t.noMatches}</p> : (
        <div className="table units">
          <table role="table">
            <thead role="rowgroup"><tr role="row">
              <th role="columnheader">{a.number}</th><th role="columnheader">{a.floor}</th><th role="columnheader">{a.type}</th><th role="columnheader">{a.area}</th><th role="columnheader">{a.bedrooms}</th>
              {may.seePrices && <><th role="columnheader">{a.price}</th>{plans.map((p, i) => <th key={i} role="columnheader">{t.planTitle(p.downPaymentPercent, p.years)}</th>)}</>}
              {may.seePlan && <th role="columnheader">{a.status}</th>}{may.askReservations && <th role="columnheader"><span className="hidden">{a.actions}</span></th>}
            </tr></thead>
            <tbody role="rowgroup">
              {shown.map((u) => (
                <tr key={u.id} role="row">
                  <td role="cell"><strong>{u.building} · {u.number}</strong></td>
                  <td role="cell">{u.floor !== null && floorName(u.floor)}</td>
                  <td role="cell" className="unit-type-name">{text(d.types[u.type])}{u.finishing && <span className="muted small"> {t.finishes[u.finishing]}</span>}</td>
                  <td role="cell" data-label={a.area}>{number(u.area)}</td>
                  <td role="cell" data-label={a.bedrooms}>{number(u.bedrooms)}</td>
                  {may.seePrices && <>
                    <td role="cell" className="unit-price">{u.price !== null ? money(u.price, d.currency) : u.status === 'sold' ? '–' : <span className="muted">{a.onRequest}</span>}</td>
                    {plans.map((p, i) => <td key={i} role="cell" data-label={t.planTitle(p.downPaymentPercent, p.years)}>{u.planPrices?.[i] != null ? money(u.planPrices[i], d.currency) : '–'}</td>)}
                  </>}
                  {may.seePlan && <td role="cell" className="unit-status">{u.status && <span className={`tag ${u.status}`}>{a.unitStatus[u.status]}</span>}</td>}
                  {may.askReservations && <td role="cell" className="row-actions">{u.asked ? <span className="muted">{a.asked}</span> : (u.status === null || u.status === 'available') && <button className="link" onClick={() => ask(u)}>{a.askFor}<span className="hidden"> {u.number}</span></button>}</td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {form.dialog}
    </>
  )
}

/** Buyers who were told that this broker sees their details. */
export function BrokerBuyersPage() {
  const { a, t, text, dateTime } = useAdmin()
  const w = useWorkspace()
  const [page, setPage] = useState(1)
  const load = useLoad<BrokerBuyers>(`${w.api}/broker/buyers?page=${page}`)
  const d = load.data
  return (
    <>
      <PageHead title={a.myBuyers} back={{ to: `${w.home}/broker`, label: a.myProjects }} />
      {!d ? <Pending load={load} /> : d.items.length === 0 ? <p>{a.noMyBuyers}</p> : (
        <ul className="inbox">
          {d.items.map((i) => (
            <li key={i.id}>
              <div><strong>{i.fullName}</strong><a href={`tel:${i.phone}`} dir="ltr">{i.phone}</a></div>
              <div>
                <span>{a.inquiryType[i.type]} · {[text(i.projectName), i.buildingCode, i.unitNumber && `${t.unit} ${i.unitNumber}`].filter(Boolean).join(' · ')}</span>
                <span className="muted small">{dateTime(i.createdAt)} · {a.prefers} {i.language === 'ar' ? a.arabic : a.english}</span>
              </div>
              {i.message && <p dir="auto">{i.message}</p>}
            </li>
          ))}
        </ul>
      )}
      {(page > 1 || d?.hasMore) && <div className="pager"><button className="button plain" disabled={page === 1} onClick={() => setPage(page - 1)}>{a.newer}</button><button className="button plain" disabled={!d?.hasMore} onClick={() => setPage(page + 1)}>{a.older}</button></div>}
    </>
  )
}
