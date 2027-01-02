import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { finishes } from '../search.ts'
import { send, useLoad } from './api.ts'
import type { Field, Values } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { useReservation } from './reservation.ts'
import { PageHead, Pending } from './Shell.tsx'
import { statuses, type BuildingInventory, type Status, type UnitItem } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

export function BuildingAdmin() {
  const { id } = useParams()
  const { a, t, lang, text, money, number, date, floorName } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<BuildingInventory>(`${w.api}/buildings/${id}`)
  const form = useFormDialog(load.reload)
  const reserve = useReservation()
  /** Statuses on their way to the server, each for the version of the unit it was chosen on. */
  const [pending, setPending] = useState<Record<string, { version: string; status: Status }>>({})
  const [last, setLast] = useState<{ id: string; number: string; from: Status; to: Status } | null>(null)
  const [problem, setProblem] = useState('')
  const [find, setFind] = useState('')
  const [only, setOnly] = useState<Status | ''>('')
  const b = load.data
  if (!b) return <Pending load={load} />
  const manage = w.can('manageProjects')
  const offer = w.can('changeOffers')
  const typeName = (typeId: string) => {
    const type = b.unitTypes.find((x) => x.id === typeId)
    return type ? text(type.name) : ''
  }

  // Odoo's own fields can't be edited here. A new unit starts with values from here all the same.
  const managed = (name: string) => (name === 'price' ? b.managed.price : name === 'status' ? b.managed.status : b.managed.plans.includes(name.slice('plan.'.length)))
  const managedNames = [...(b.managed.price ? [a.price] : []), ...(b.managed.status ? [a.status] : []), ...b.pricedPlans.filter((p) => b.managed.plans.includes(p.id)).map((p) => a.planPrice(t.planTitle(p.downPaymentPercent, p.years)))]
  const allManaged = b.managed.price && b.managed.status && b.pricedPlans.every((p) => b.managed.plans.includes(p.id))
  const offerFields = (u?: UnitItem) => everyOffer(u).filter((f) => !u || !managed(f.name))
  const everyOffer = (u?: UnitItem): Field[] => [
    { name: 'price', label: `${a.price} (${b.currency})`, type: 'number', value: u?.price, min: 0, hint: a.priceHint },
    ...b.pricedPlans.map((p, i): Field => ({ name: `plan.${p.id}`, label: a.planPrice(t.planTitle(p.downPaymentPercent, p.years)), type: 'number', value: u?.planPrices[p.id], min: 0, hint: i === b.pricedPlans.length - 1 ? a.planPriceHint : undefined })),
    { name: 'status', label: a.status, type: 'select', value: u?.status ?? 'available', options: statuses.map((s) => ({ value: s, label: a.unitStatus[s] })) },
  ]
  const unitFields = (u?: UnitItem): Field[] => [
    { name: 'number', label: a.number, value: u?.number, dir: 'ltr' },
    ...(b.floors.length > 0 ? [{
      name: 'floor', label: a.floor, type: 'select' as const, value: u?.floor ?? b.floors[0], options: b.floors.map((f) => ({ value: String(f), label: floorName(f) })),
    }] : []),
    { name: 'unitTypeId', label: a.type, type: 'select', value: u?.unitTypeId, options: [...(u ? [] : [{ value: '', label: a.choose }]), ...b.unitTypes.map((x) => ({ value: x.id, label: text(x.name) }))] },
    { name: 'area', label: a.area, type: 'number', value: u?.area, min: 0 },
    { name: 'bedrooms', label: a.bedrooms, type: 'number', value: u?.bedrooms, min: 0 },
    { name: 'bathrooms', label: a.bathrooms, type: 'number', value: u?.bathrooms, min: 0 },
    { name: 'finishing', label: a.finishing, type: 'select', value: u?.finishing, options: [{ value: '', label: a.notSaid }, ...finishes.map((f) => ({ value: f, label: t.finishes[f] }))] },
    ...offerFields(u),
  ]
  // A select gives text, while the server expects the floor as a number.
  const withFloor = (v: Record<string, unknown>) => ({ ...v, floor: v.floor == null ? null : Number(v.floor) })
  const withPlans = (v: Values, u?: UnitItem) => ({
    ...v, ...(u && b.managed.price && { price: u.price }), ...(u && b.managed.status && { status: u.status }),
    planPrices: b.pricedPlans.map((p) => ({ planId: p.id, price: u && managed(`plan.${p.id}`) ? (u.planPrices[p.id] ?? null) : v[`plan.${p.id}`] })),
  })

  const edit = (u: UnitItem) =>
    form.open(manage
      ? { title: a.editUnit(u.number), fields: unitFields(u), submit: (v) => send('PUT', `${w.api}/units/${u.id}`, { ...withFloor(withPlans(v, u)), version: u.version }) }
      : { title: a.editUnit(u.number), fields: offerFields(u), submit: (v) => send('PUT', `${w.api}/units/${u.id}/offer`, { ...withPlans(v, u), version: u.version }) })

  const waiting = (u: UnitItem) => (pending[u.id]?.version === u.version ? pending[u.id].status : null)
  async function changeStatus(u: UnitItem, status: Status) {
    setLast(null)
    if (status === 'reserved') return form.open({ ...reserve({ ...u, unitId: u.id }), done: () => setLast({ id: u.id, number: u.number, from: u.status, to: status }) })
    setPending((x) => ({ ...x, [u.id]: { version: u.version, status } }))
    setProblem('')
    const r = await send('PUT', `${w.api}/units/${u.id}/offer`, { price: u.price, status, version: u.version })
    if (r.ok) setLast({ id: u.id, number: u.number, from: u.status, to: status })
    else {
      setProblem(failureText(r, a))
      setPending((x) => ({ ...x, [u.id]: { version: '', status } })) // Matches no unit, so the old status shows again.
    }
    load.reload()
  }
  const released = last?.to === 'available' ? b.units.find((u) => u.id === last.id && u.waiting) : null
  // Only while the unit is still as this change left it.
  const undo = last && b.units.find((u) => u.id === last.id && u.status === last.to && !waiting(u))

  // Arabic keyboards type ١٠١ for 101.
  const wanted = find.trim().toLowerCase().replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x660))
  const shown = b.units.filter((u) => u.number.toLowerCase().includes(wanted) && (!only || u.status === only))

  return (
    <>
      <PageHead title={text(b.name)} back={{ to: `${w.home}/projects/${b.projectId}`, label: text(b.projectName) }}>
        {b.floors.length > 0 && b.units.length > 0 && <Link className="button plain" to={`${w.home}/buildings/${b.id}/floors`}>{a.floorDrawings}</Link>}
        {manage && b.unitTypes.length > 0 && <button className="button" onClick={() => form.open({ title: a.newUnit, fields: unitFields(), submit: (v) => send('POST', `${w.api}/buildings/${b.id}/units`, withFloor(withPlans(v))) })}>{a.newUnit}</button>}
      </PageHead>
      {manage && b.unitTypes.length === 0 && <p className="note">{a.needType} <Link to={`${w.home}/projects/${b.projectId}#unit-types`}>{a.goTypes}</Link></p>}
      {managedNames.length > 0 && <p className="note">{a.managedNote(b.managed.name ?? '')} {managedNames.join(lang === 'ar' ? '، ' : ', ')}.</p>}
      {b.units.length > 0 && (
        <div className="unit-filters">
          <div className="field"><label htmlFor="find-unit">{a.findUnit}</label><input id="find-unit" type="search" dir="ltr" autoComplete="off" value={find} onChange={(e) => setFind(e.target.value)} /></div>
          <div className="field"><label htmlFor="only-status">{a.status}</label><select id="only-status" value={only} onChange={(e) => setOnly(e.target.value as Status | '')}>
            <option value="">{a.allStatuses}</option>
            {statuses.map((s) => <option key={s} value={s}>{a.unitStatus[s]}</option>)}
          </select></div>
          <p role="status" className="muted">{a.unitsShown(number(shown.length), number(b.units.length))}</p>
        </div>
      )}
      <p role="status" className="changed">{last && <>{a.statusChanged(last.number, a.unitStatus[last.to])} {undo && <button className="link" onClick={() => void changeStatus(undo, last.from)}>{a.undo}</button>}{released && <> {a.askedToBeTold(number(released.waiting!))} <Link to={`${w.home}/inquiries?unit=${released.id}`}>{a.showThem}</Link></>}</>}</p>
      {problem && <p className="error" role="alert">{problem}</p>}
      {b.units.length === 0 ? <p>{a.noUnits}</p> : shown.length === 0 ? (
        <p>{t.noMatches} <button className="link" onClick={() => { setFind(''); setOnly('') }}>{t.clearFilters}</button></p>
      ) : (
        <div className="table units">
          {/* On phones each row becomes a block, and browsers would then forget that this is a table. */}
          <table role="table">
            <thead role="rowgroup">
              <tr role="row"><th role="columnheader">{a.number}</th>{b.floors.length > 0 && <th role="columnheader">{a.floor}</th>}<th role="columnheader">{a.type}</th><th role="columnheader">{a.area}</th><th role="columnheader">{a.bedrooms}</th><th role="columnheader">{a.price}</th><th role="columnheader">{a.status}</th>{offer && <th role="columnheader"><span className="hidden">{a.actions}</span></th>}</tr>
            </thead>
            <tbody role="rowgroup">
              {shown.map((u) => (
                <tr key={u.id} role="row">
                  <td role="cell"><strong>{u.number}</strong>{!!u.waiting && <Link className="waiting" to={`${w.home}/inquiries?unit=${u.id}`}>{a.waitingCount(number(u.waiting))}</Link>}</td>
                  {b.floors.length > 0 && <td role="cell">{u.floor !== null && floorName(u.floor)}</td>}
                  <td role="cell" className="unit-type-name">{typeName(u.unitTypeId)}</td>
                  <td role="cell" data-label={a.area}>{number(u.area)}</td>
                  <td role="cell" data-label={a.bedrooms}>{number(u.bedrooms)}</td>
                  <td role="cell" className="unit-price">{u.price === null ? <span className="muted">{a.onRequest}</span> : money(u.price, b.currency)}</td>
                  <td role="cell" className="unit-status">{offer && !b.managed.status ? (
                    <select className={`status ${waiting(u) ?? u.status}`} aria-label={a.statusOf(u.number)} value={waiting(u) ?? u.status} disabled={!!waiting(u)} onChange={(e) => void changeStatus(u, e.target.value as Status)}>
                      {statuses.map((s) => <option key={s} value={s}>{a.unitStatus[s]}</option>)}
                    </select>
                  ) : <span className={`tag ${u.status}`}>{a.unitStatus[u.status]}</span>}
                    {offer && u.status === 'reserved' && !waiting(u) && <button className="link held" onClick={() => form.open(reserve({ ...u, unitId: u.id }))}>{u.reservation ? a.heldBy(u.reservation.holderName, date(u.reservation.endsOn)) : a.setHolder}<span className="hidden"> {u.number}</span></button>}</td>
                  {offer && <td role="cell" className="row-actions">
                    {(manage || !allManaged) && <button className="link" onClick={() => edit(u)}>{a.edit}<span className="hidden"> {u.number}</span></button>}
                    {manage && <button className="link danger" onClick={() => form.open({ title: a.deleteUnit(u.number), fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${w.api}/units/${u.id}`) })}>{a.delete}<span className="hidden"> {u.number}</span></button>}
                  </td>}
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
