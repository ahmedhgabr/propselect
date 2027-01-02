import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { waitingChangedEvent, send, useLoad } from './api.ts'
import { failureText, useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { useFormDialog } from './useFormDialog.tsx'
import { inquiryStatuses, type InquiryItem, type InquiryPage, type Person } from './types.ts'

export function InquiriesAdmin() {
  const { a, t, text, number, date, dateTime } = useAdmin()
  const w = useWorkspace()
  const [params, setParams] = useSearchParams()
  const [problem, setProblem] = useState('')
  const status = inquiryStatuses.find((s) => s === params.get('status'))
  const page = Math.max(1, Math.trunc(Number(params.get('page'))) || 1)
  // Buyers waiting for a unit: one unit, or all those that are available now.
  const unit = params.get('unit')
  const released = params.has('released')
  const mine = params.has('mine')
  const due = params.has('due')
  const find = params.get('find') ?? ''
  const load = useLoad<InquiryPage>(`${w.api}/inquiries?${new URLSearchParams({ page: String(page), ...(status && { status }), ...(unit && { unit }), ...(released && { released: 'true' }), ...(mine && { mine: 'true' }), ...(due && { due: 'true' }), ...(find && { find }) })}`)
  const people = useLoad<Person[]>(`${w.api}/inquiries/people`).data ?? []
  const counts = useLoad<{ released: number; due: number }>(`${w.api}/inquiries/new-count`)
  const refresh = () => {
    load.reload()
    counts.reload()
    window.dispatchEvent(new Event(waitingChangedEvent))
  }
  const form = useFormDialog(refresh)
  const kept = { ...(mine && { mine: '' }), ...(due && { due: '' }), ...(find && { find }) }
  const go = (nextStatus: string | undefined, nextPage = 1) => setParams({ ...(unit && { unit }), ...(released && { released: '' }), ...kept, ...(nextStatus ? { status: nextStatus } : {}), ...(nextPage > 1 ? { page: String(nextPage) } : {}) })

  async function change(id: string, next: string) {
    const r = await send('PUT', `${w.api}/inquiries/${id}/status`, { status: next })
    setProblem(r.ok ? '' : failureText(r, a))
    refresh()
  }

  const followUp = (i: InquiryItem) => form.open({
    title: a.followUpOf(i.fullName),
    fields: [
      { name: 'ownerId', label: a.owner, type: 'select', value: i.ownerId, options: [{ value: '', label: a.nobody }, ...(i.ownerLeft ? [{ value: i.ownerId!, label: `${i.ownerName} (${a.holderLeft})` }] : []), ...people.map((p) => ({ value: p.id, label: p.isYou ? a.holderMe(p.name) : p.name }))] },
      { name: 'followUpOn', label: a.followUpOn, type: 'date', value: i.followUpOn },
      { name: 'note', label: a.followUpNote, type: 'textarea', value: i.note, hint: a.followUpNoteHint },
    ],
    submit: (v) => send('PUT', `${w.api}/inquiries/${i.id}/follow-up`, { ...v, version: i.version }),
  })
  const d = load.data
  const pages = d ? Math.max(1, Math.ceil(d.total / d.pageSize)) : 1
  return (
    <>
      <PageHead title={a.inquiries} />
      {unit || released ? <p className="note">{unit ? a.waitingForUnit : a.waitingReleased} <button className="link" onClick={() => setParams({})}>{a.showAllInquiries}</button></p>
        : counts.data && counts.data.released > 0 && <p className="note">{a.releasedCount(number(counts.data.released))} <button className="link" onClick={() => setParams({ released: '' })}>{a.showThem}</button></p>}
      {!due && !!counts.data?.due && <p className="note">{a.dueCount(number(counts.data.due))} <button className="link" onClick={() => setParams({ mine: '', due: '' })}>{a.showThem}</button></p>}
      <form className="unit-filters find-inquiry" role="search" onSubmit={(e) => {
        e.preventDefault()
        const wanted = String(new FormData(e.currentTarget).get('find')).trim()
        setParams({ ...(status && { status }), ...(mine && { mine: '' }), ...(due && { due: '' }), ...(wanted && { find: wanted }) })
      }}>
        <div className="field"><label htmlFor="find-inquiry">{a.findInquiry}</label><input id="find-inquiry" key={find} name="find" type="search" autoComplete="off" maxLength={100} defaultValue={find} placeholder={a.findInquiryHint} /></div>
        <button className="button plain">{a.search}</button>
        <label className="pick"><input type="checkbox" checked={mine} onChange={(e) => setParams({ ...(status && { status }), ...(due && { due: '' }), ...(find && { find }), ...(e.target.checked && { mine: '' }) })} /> {a.onlyMyInquiries}</label>
        <label className="pick"><input type="checkbox" checked={due} onChange={(e) => setParams({ ...(status && { status }), ...(mine && { mine: '' }), ...(find && { find }), ...(e.target.checked && { due: '' }) })} /> {a.onlyDue}</label>
      </form>
      <div className="segments" role="group" aria-label={a.status}>
        {[undefined, ...inquiryStatuses].map((s) => <button key={s ?? 'all'} aria-pressed={s === status} onClick={() => go(s)}>{s ? a.inquiryStatus[s] : a.allStatuses}</button>)}
      </div>
      {problem && <p className="error" role="alert">{problem}</p>}
      {!d ? <Pending load={load} /> : d.items.length === 0 ? <p>{mine || due || find ? a.noneFound : a.noInquiries}</p> : (
        <ul className="inbox">
          {d.items.map((i) => (
            <li key={i.id}>
              <div>
                <strong>{i.fullName}</strong>
                <a href={`tel:${i.phone}`} dir="ltr">{i.phone}</a>
              </div>
              <div>
                <span>{a.inquiryType[i.type]} · {[text(i.projectName), i.zone && text(i.zone), i.buildingCode, i.unitNumber && `${t.unit} ${i.unitNumber}`].filter(Boolean).join(' · ')}</span>
                {i.type === 'availability' && i.unitStatus && <span>{a.unitNow}: <b>{a.unitStatus[i.unitStatus]}</b></span>}
                {(i.visitDay || i.visitTime) && <span>{a.visitWish}: <b>{[i.visitDay && date(i.visitDay), i.visitTime && t.dayParts[i.visitTime]].filter(Boolean).join(t.comma)}</b></span>}
                {i.units.length > 0 && <span>{a.inquiryUnits}: {i.units.map((u) => `${u.buildingCode} · ${u.number}`).join(t.comma)}</span>}
                {i.source && <span>{i.byBroker ? a.broker : a.sourceOf}: <bdi>{i.source}</bdi></span>}
                <span className="muted small">{dateTime(i.createdAt)} · {a.prefers} {i.language === 'ar' ? a.arabic : a.english}</span>
                {i.crmStatus && <span className="small">{i.crmUrl ? <a href={i.crmUrl} target="_blank" rel="noopener noreferrer">{a.openInOdoo}<span className="hidden">: {i.fullName}</span></a> : <span className="muted">{a.odooStatus[i.crmStatus]}</span>}</span>}
              </div>
              <select aria-label={`${a.status}: ${i.fullName}`} value={i.status} onChange={(e) => void change(i.id, e.target.value)}>
                {inquiryStatuses.map((s) => <option key={s} value={s}>{a.inquiryStatus[s]}</option>)}
              </select>
              {i.message && <p dir="auto">{i.message}</p>}
              {/* Leads that reached Odoo are followed up there, so that it stays in one place. */}
              {(i.ownerId || i.followUpOn || i.note || i.crmStatus !== 'sent') && <div className="follow-up">
                {i.ownerName && <span>{a.owner}: <b>{i.ownerName}</b>{i.ownerLeft && ` (${a.holderLeft})`}</span>}
                {i.followUpOn && <span className={i.status !== 'closed' && i.followUpOn <= d.today ? 'warn' : undefined}>{a.followUpOn}: <b>{i.followUpOn === d.today ? a.today : date(i.followUpOn)}</b></span>}
                {i.note && <span className="note-text" dir="auto">{i.note}</span>}
                <button className="link small" onClick={() => followUp(i)}>{i.ownerId || i.followUpOn || i.note ? a.editFollowUp : a.addFollowUp}<span className="hidden">: {i.fullName}</span></button>
              </div>}
              {w.can('managePrivacy') && <button className="link danger small to-start" onClick={() => form.open({ title: a.deleteInquiryAsk(i.fullName), text: i.crmStatus === 'sent' ? a.deleteInquiryOdoo : undefined, fields: [], submitLabel: a.deleteInquiry, submit: () => send('DELETE', `${w.api}/inquiries/${i.id}`) })}>{a.deleteInquiry}<span className="hidden">: {i.fullName}</span></button>}
            </li>
          ))}
        </ul>
      )}
      {form.dialog}
      {d && pages > 1 && (
        <div className="pager">
          <button className="button plain" disabled={page <= 1} onClick={() => go(status, page - 1)}>{a.previous}</button>
          <span>{a.pageOf(page, pages)}</span>
          <button className="button plain" disabled={page >= pages} onClick={() => go(status, page + 1)}>{a.next}</button>
        </div>
      )}
    </>
  )
}
