import { useEffect, useState } from 'react'
import { send, useLoad } from './api.ts'
import type { Field } from './Form.tsx'
import { failureText, useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { deliveryStatuses, type Delivery, type DeliveryPage, type DeliveryStatus, type OdooConnection, type OdooOverview } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

const refreshMs = 10_000

export function OdooAdmin() {
  const { a, lang, dateTime, number } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/integrations/odoo`
  const [status, setStatus] = useState<DeliveryStatus>()
  const [page, setPage] = useState(1)
  const overview = useLoad<OdooOverview>(url)
  const list = useLoad<DeliveryPage>(`${url}/deliveries?page=${page}${status ? `&status=${status}` : ''}`)
  const [problem, setProblem] = useState('')
  const [busy, setBusy] = useState(false)
  const reload = () => {
    overview.reload()
    list.reload()
  }
  const form = useFormDialog(reload)

  // Sending happens in the background, so the page looks again while something is on its way.
  const waiting = (overview.data?.waiting ?? 0) > 0
  const { reload: reloadOverview } = overview
  const { reload: reloadList } = list
  useEffect(() => {
    if (!waiting) return
    const timer = setInterval(() => {
      reloadOverview()
      reloadList()
    }, refreshMs)
    return () => clearInterval(timer)
  }, [waiting, reloadOverview, reloadList])

  if (!overview.data) return <Pending load={overview} />
  const { connection: c, ...counts } = overview.data
  const act = async (method: string, path: string) => {
    setBusy(true)
    const r = await send(method, url + path)
    setBusy(false)
    setProblem(r.ok ? '' : failureText(r, a))
    reload()
  }
  const languageField = (value: string): Field => ({ name: 'language', label: a.odooLanguage, type: 'select', value, options: [{ value: 'ar', label: a.arabic }, { value: 'en', label: a.english }] })
  const connect = () => form.open({
    title: c ? a.odooChange : a.odooConnect, submitLabel: c ? a.save : a.odooConnect,
    fields: [
      { name: 'url', label: a.odooUrl, value: c?.url, dir: 'ltr', hint: a.odooUrlHint },
      { name: 'database', label: a.odooDatabase, value: c?.database, dir: 'ltr', hint: a.odooDatabaseHint },
      { name: 'login', label: a.odooLogin, value: c?.login, dir: 'ltr', hint: a.odooLoginHint },
      { name: 'apiKey', label: a.odooKey, type: 'password', dir: 'ltr', autoComplete: 'new-password', hint: c ? a.odooKeyKeep : a.odooKeyHint },
      languageField(c?.language ?? lang),
    ],
    submit: (v) => send('PUT', url, v), done: () => setProblem(''),
  })
  const settings = async (current: OdooConnection) => {
    setBusy(true)
    const r = await send<{ id: number; name: string }[]>('GET', `${url}/teams`)
    setBusy(false)
    if (!r.ok) return setProblem(failureText(r, a))
    setProblem('')
    form.open({
      title: a.odooSettings,
      fields: [
        { name: 'teamId', label: a.odooTeam, type: 'select', value: current.teamId, hint: a.odooTeamHint, options: [{ value: '', label: a.odooNoTeam }, ...r.data.map((t) => ({ value: String(t.id), label: t.name }))] },
        languageField(current.language),
      ],
      submit: (v) => send('PUT', `${url}/settings`, { language: v.language, teamId: v.teamId === null ? null : Number(v.teamId) }),
    })
  }

  return (
    <>
      <PageHead title="Odoo" tag={c && (c.state === 'blocked' ? <span className="tag reserved">{a.odooBlocked}</span> : c.problem ? <span className="tag reserved">{a.odooSilent}</span> : <span className="tag published">{a.odooActive}</span>)}>
        {c ? <>
          <button className="button plain" disabled={busy} onClick={() => void act('POST', '/check')}>{a.odooCheck}</button>
          <button className="button plain" disabled={busy} onClick={() => void settings(c)}>{a.odooSettings}</button>
          <button className="button plain" onClick={connect}>{a.odooChange}</button>
        </> : <button className="button" onClick={connect}>{a.odooConnect}</button>}
      </PageHead>
      {problem && <p className="error page-error" role="alert">{problem}</p>}

      {c ? <>
        {c.problem && (
          <div className="note" role="status">
            <strong>{a.errors[c.problem] ?? a.errors.failed}</strong>
            <p>{c.state === 'blocked' ? a.odooBlockedText : a.odooSilentText}{c.state === 'active' && c.nextAttemptAt && <> {a.odooNext} {dateTime(c.nextAttemptAt)}.</>}</p>
          </div>
        )}
        <dl className="facts crm-facts">
          <div><dt>{a.odooUrl}</dt><dd><a href={c.url} target="_blank" rel="noopener noreferrer" dir="ltr">{c.url.replace(/^https?:\/\//, '')}</a></dd></div>
          <div><dt>{a.odooVersion}</dt><dd><bdi>{c.serverVersion}</bdi></dd></div>
          {c.login && <div><dt>{a.odooLogin}</dt><dd><bdi>{c.login}</bdi></dd></div>}
          <div><dt>{a.odooTeam}</dt><dd>{c.teamName ?? a.odooNoTeam}</dd></div>
          <div><dt>{a.odooLanguage}</dt><dd>{c.language === 'ar' ? a.arabic : a.english}</dd></div>
          <div><dt>{a.odooLastSent}</dt><dd>{c.lastSentAt ? dateTime(c.lastSentAt) : a.odooNever}</dd></div>
          <div><dt>{a.odooKeySaved}</dt><dd>{dateTime(c.keySavedAt)}</dd></div>
        </dl>
        <p className="muted">{c.oldProtocol ? a.odooOldProtocol : a.odooKeyExpires}</p>
        <button className="link danger" onClick={() => form.open({ title: a.odooDisconnectAsk, fields: [], submitLabel: a.odooDisconnect, submit: () => send('DELETE', url) })}>{a.odooDisconnect}</button>
      </> : (
        <div className="import-start">
          <p>{a.odooIntro}</p>
          <ul className="bullets">{a.odooSteps.map((s) => <li key={s}>{s}</li>)}</ul>
          {counts.waiting > 0 && <p className="note">{a.odooStillWaiting(number(counts.waiting))}</p>}
        </div>
      )}

      {(c || counts.waiting + counts.failed + counts.sent > 0) && (
        <section>
          <div className="section-head">
            <h2>{a.inquiries}</h2>
            {counts.failed > 1 && <button className="button plain" disabled={busy} onClick={() => void act('POST', '/deliveries/retry')}>{a.odooRetryAll}</button>}
          </div>
          <div className="segments" role="group" aria-label={a.status}>
            {[undefined, ...deliveryStatuses].map((s) => (
              <button key={s ?? 'all'} aria-pressed={s === status} onClick={() => {
                setStatus(s)
                setPage(1)
              }}>{s ? <><bdi>{a.odooStatus[s]}</bdi> ({number(counts[s])})</> : a.allStatuses}</button>
            ))}
          </div>
          {!list.data ? <Pending load={list} /> : list.data.items.length === 0 ? <p>{status ? a.odooNoneHere : a.odooNone}</p> : (
            <ul className="rows">{list.data.items.map((d) => <DeliveryRow key={d.id} d={d} busy={busy} retry={() => void act('POST', `/deliveries/${d.id}/retry`)} />)}</ul>
          )}
          {list.data && list.data.total > list.data.pageSize && (
            <div className="pager">
              <button className="button plain" disabled={page <= 1} onClick={() => setPage(page - 1)}>{a.previous}</button>
              <span>{a.pageOf(page, Math.ceil(list.data.total / list.data.pageSize))}</span>
              <button className="button plain" disabled={page * list.data.pageSize >= list.data.total} onClick={() => setPage(page + 1)}>{a.next}</button>
            </div>
          )}
        </section>
      )}
      {form.dialog}
    </>
  )
}

function DeliveryRow({ d, busy, retry }: { d: Delivery; busy: boolean; retry: () => void }) {
  const { a, t, text, number, dateTime } = useAdmin()
  return (
    <li>
      <span>
        <strong>{d.buyerName}</strong> · {[text(d.projectName), d.buildingCode, d.unitNumber && `${t.unit} ${d.unitNumber}`].filter(Boolean).join(' · ')}
        <span className="muted small block">{dateTime(d.createdAt)}</span>
        {d.problem && (
          <span className="small block">
            {a.errors[d.problem] ?? a.errors.failed}{d.problemDetail && <> <bdi>{d.problemDetail}</bdi></>} <span className="muted">{a.odooAttempts(number(d.attempts))}</span>
          </span>
        )}
      </span>
      <span className={`tag ${d.status === 'sent' ? 'published' : d.status === 'failed' ? 'reserved' : 'draft'}`}>{a.odooStatus[d.status]}</span>
      {d.leadUrl && <a href={d.leadUrl} target="_blank" rel="noopener noreferrer">{a.openInOdoo}<span className="hidden">: {d.buyerName}</span></a>}
      {d.status === 'failed' && <button className="link" disabled={busy} onClick={retry}>{a.odooRetry}<span className="hidden"> {d.buyerName}</span></button>}
    </li>
  )
}
