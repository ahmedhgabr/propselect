import { useState } from 'react'
import { Link } from 'react-router-dom'
import { send, useLoad, waitingChangedEvent } from './api.ts'
import { useAdmin } from './messages.ts'
import { useReservation } from './reservation.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import type { ReservationList, ReservedUnit } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

const dayBefore = (day: string) => new Date(Date.parse(day) - 86_400_000).toISOString().slice(0, 10)

export function ReservationsAdmin() {
  const { a, text, number, date, dateTime } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<ReservationList>(`${w.api}/reservations`)
  const form = useFormDialog(() => { load.reload(); window.dispatchEvent(new Event(waitingChangedEvent)) })
  const reserve = useReservation()
  const [mine, setMine] = useState(false)
  const d = load.data
  if (!d) return <Pending load={load} />
  const shown = mine ? d.units.filter((u) => u.reservation?.isYou) : d.units
  // Days are text such as 2027-01-31, so they compare in order.
  const urgency = (u: ReservedUnit) => {
    const end = u.reservation?.endsOn
    return !end ? null : end < d.today ? a.ended : end === d.today ? a.endsToday : dayBefore(end) === d.today ? a.endsTomorrow : null
  }
  return (
    <>
      <PageHead title={a.reservations} />
      <p className="muted">{a.reservationsAbout}</p>
      {d.asks.length > 0 && (
        <section>
          <h2>{a.asks}</h2>
          <ul className="rows">
            {d.asks.map((x) => (
              <li key={x.id}>
                <span><strong>{x.buildingCode} · {x.number}</strong> <span className="muted">{text(x.projectName)}</span>{x.note && <span className="change" dir="auto">{x.note}</span>}{x.status !== 'available' && <span className="change warn">{a.unitIs(a.unitStatus[x.status])}</span>}</span>
                <span className="muted">{a.askBy(x.brokerName, dateTime(x.createdAt))}</span>
                <span className="row-actions">
                  {(x.status === 'available' || (x.status === 'reserved' && !d.units.some((u) => u.unitId === x.unitId && u.reservation))) && <button className="link" onClick={() => form.open(reserve({ ...x, reservation: null }, x.id))}>{a.approve}<span className="hidden"> {x.number}, {x.brokerName}</span></button>}
                  <button className="link" onClick={() => form.open({ title: a.declineAsk(x.number, x.brokerName), text: a.declineText, fields: [], submitLabel: a.decline, submit: () => send('POST', `${w.api}/reservations/asks/${x.id}/decline`) })}>{a.decline}<span className="hidden"> {x.number}, {x.brokerName}</span></button>
                </span>
              </li>
            ))}
          </ul>
        </section>
      )}
      {d.units.some((u) => u.reservation?.isYou) && <label className="only-mine"><input type="checkbox" checked={mine} onChange={(e) => setMine(e.target.checked)} /> {a.onlyMine}</label>}
      {shown.length === 0 ? <p>{a.noReservations}</p> : (
        <ul className="rows">
          {shown.map((u) => (
            <li key={u.unitId}>
              <span>
                <Link to={`${w.home}/buildings/${u.buildingId}`}><strong>{u.buildingCode} · {u.number}</strong></Link> <span className="muted">{text(u.projectName)}</span>
                {!!u.waiting && <> <Link className="small" to={`${w.home}/inquiries?unit=${u.unitId}`}>{a.waitingCount(number(u.waiting))}</Link></>}
                {u.reservation?.brokerName && <span className="change">{a.forBroker(u.reservation.brokerName)}</span>}
                {u.reservation?.note && <span className="change" dir="auto">{u.reservation.note}</span>}
              </span>
              {u.reservation ? (
                <span>{a.heldBy(u.reservation.holderName, date(u.reservation.endsOn))}{u.reservation.hasLeft && <span className="change">{a.holderLeft}</span>}{urgency(u) && <strong className="warn block">{urgency(u)}</strong>}</span>
              ) : <span className="muted">{a.nobodyHolds}</span>}
              <span className="row-actions">
                <button className="link" onClick={() => form.open(reserve(u))}>{u.reservation ? a.extend : a.setHolder}<span className="hidden"> {u.number}</span></button>
                <button className="link" onClick={() => form.open({
                  title: a.releaseAsk(u.number), text: [a.releaseText, u.waiting ? a.askedToBeTold(number(u.waiting)) : ''].filter(Boolean).join(' '), fields: [], submitLabel: a.release,
                  submit: () => send('POST', `${w.api}/units/${u.unitId}/release`, { version: u.version }),
                })}>{a.release}<span className="hidden"> {u.number}</span></button>
              </span>
            </li>
          ))}
        </ul>
      )}
      {form.dialog}
    </>
  )
}
