import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { inquiriesChangedEvent, send, useLoad } from './api.ts'
import { failureText, useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { useFormDialog } from './useFormDialog.tsx'
import { inquiryStatuses, type InquiryPage } from './types.ts'

export function InquiriesAdmin() {
  const { a, t, text, dateTime } = useAdmin()
  const w = useWorkspace()
  const [params, setParams] = useSearchParams()
  const [problem, setProblem] = useState('')
  const status = inquiryStatuses.find((s) => s === params.get('status'))
  const page = Math.max(1, Math.trunc(Number(params.get('page'))) || 1)
  const load = useLoad<InquiryPage>(`${w.api}/inquiries?page=${page}${status ? `&status=${status}` : ''}`)
  const refresh = () => {
    load.reload()
    window.dispatchEvent(new Event(inquiriesChangedEvent))
  }
  const form = useFormDialog(refresh)
  const go = (nextStatus: string | undefined, nextPage = 1) => setParams({ ...(nextStatus ? { status: nextStatus } : {}), ...(nextPage > 1 ? { page: String(nextPage) } : {}) })

  async function change(id: string, next: string) {
    const r = await send('PUT', `${w.api}/inquiries/${id}/status`, { status: next })
    setProblem(r.ok ? '' : failureText(r, a))
    refresh()
  }

  const d = load.data
  const pages = d ? Math.max(1, Math.ceil(d.total / d.pageSize)) : 1
  return (
    <>
      <PageHead title={a.inquiries} />
      <div className="segments" role="group" aria-label={a.status}>
        {[undefined, ...inquiryStatuses].map((s) => <button key={s ?? 'all'} aria-pressed={s === status} onClick={() => go(s)}>{s ? a.inquiryStatus[s] : a.allStatuses}</button>)}
      </div>
      {problem && <p className="error" role="alert">{problem}</p>}
      {!d ? <Pending load={load} /> : d.items.length === 0 ? <p>{a.noInquiries}</p> : (
        <ul className="inbox">
          {d.items.map((i) => (
            <li key={i.id}>
              <div>
                <strong>{i.fullName}</strong>
                <a href={`tel:${i.phone}`} dir="ltr">{i.phone}</a>
              </div>
              <div>
                <span>{a.inquiryType[i.type]} · {[text(i.projectName), i.zone && text(i.zone), i.buildingCode, i.unitNumber && `${t.unit} ${i.unitNumber}`].filter(Boolean).join(' · ')}</span>
                {i.units.length > 0 && <span>{a.inquiryUnits}: {i.units.map((u) => `${u.buildingCode} · ${u.number}`).join(t.comma)}</span>}
                <span className="muted small">{dateTime(i.createdAt)} · {a.prefers} {i.language === 'ar' ? a.arabic : a.english}</span>
                {i.crmStatus && <span className="small">{i.crmUrl ? <a href={i.crmUrl} target="_blank" rel="noopener noreferrer">{a.openInOdoo}<span className="hidden">: {i.fullName}</span></a> : <span className="muted">{a.odooStatus[i.crmStatus]}</span>}</span>}
              </div>
              <select aria-label={`${a.status}: ${i.fullName}`} value={i.status} onChange={(e) => void change(i.id, e.target.value)}>
                {inquiryStatuses.map((s) => <option key={s} value={s}>{a.inquiryStatus[s]}</option>)}
              </select>
              {i.message && <p dir="auto">{i.message}</p>}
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
