import { useState } from 'react'
import { send, useLoad } from './api.ts'
import { CopyText } from './CopyText.tsx'
import { Dialog, type Field, type Values } from './Form.tsx'
import { useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { brokerSwitches, usualSwitches, type BrokerItem, type BrokersView, type BrokerSwitches } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

const switchesOf = (v: Values) => Object.fromEntries(brokerSwitches.map((s) => [s, v[s] === true]))

/** Where the developer decides which brokers see which projects, and what each may do there. */
export function BrokersAdmin() {
  const { a, lang, text, number, dateTime } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/brokers`
  const load = useLoad<BrokersView>(url)
  const form = useFormDialog(load.reload)
  const [link, setLink] = useState('')
  const [invited, setInvited] = useState('')
  const d = load.data
  if (!d) return <Pending load={load} />
  const nameOf = (id: string) => text(d.projects.find((p) => p.id === id)?.name ?? { en: '', ar: '' })
  const switchFields = (s: BrokerSwitches): Field[] => brokerSwitches.map((name) => ({ name, label: a.brokerCan[name], type: 'checkbox', value: s[name], hint: a.brokerCanHints[name] || undefined }))

  const invite = () => form.open({
    title: a.inviteBroker, submitLabel: a.inviteSend,
    fields: [
      { name: 'email', label: a.email, type: 'email', dir: 'ltr' },
      ...d.projects.map((p): Field => ({ name: `project.${p.id}`, label: d.projects.length === 1 ? text(p.name) : `${a.chooseProject}: ${text(p.name)}`, type: 'checkbox', value: d.projects.length === 1 })),
      ...switchFields(usualSwitches),
    ],
    submit: async (v) => {
      const projects = d.projects.filter((p) => v[`project.${p.id}`]).map((p) => ({ projectId: p.id, switches: switchesOf(v) }))
      if (!projects.length) return { ok: false, status: 400, errors: { [`project.${d.projects[0]?.id}`]: ['chooseProject'] } }
      const r = await send<{ token: string | null }>('POST', `${url}/invitations`, { email: v.email, projects, language: lang })
      return r.ok ? { ...r, data: { ...r.data, email: v.email } } : r
    },
    done: (result) => {
      const { token, email } = result as { token: string | null; email: string }
      setInvited(token ? '' : email)
      if (token) setLink(`${location.origin}/join#${token}`)
    },
  })
  const openProject = (b: BrokerItem) => form.open({
    title: a.brokerOpen, text: b.fullName,
    fields: [{ name: 'projectId', label: a.chooseProject, type: 'select', options: d.projects.filter((p) => !b.projects.some((x) => x.projectId === p.id)).map((p) => ({ value: p.id, label: text(p.name) })) }, ...switchFields(usualSwitches)],
    submit: (v) => send('PUT', `${url}/${b.id}/projects/${v.projectId}`, switchesOf(v)),
  })

  return (
    <>
      <PageHead title={a.brokers}>{d.projects.length > 0 && <button className="button" onClick={invite}>{a.inviteBroker}</button>}</PageHead>
      <p className="muted">{a.brokersAbout}</p>
      {invited && <p className="note" role="status">{a.invitedText(invited)}</p>}
      {d.brokers.length === 0 ? <p>{d.projects.length === 0 ? a.noProjectsView : a.noBrokers}</p> : d.brokers.map((b) => (
        <section key={b.id} className="broker">
          <div className="section-head">
            <div>
              <h2>{b.fullName}</h2>
              <p className="muted"><bdi>{b.email}</bdi>{b.whatsApp && <> · {a.whatsAppShort} <bdi dir="ltr">{b.whatsApp}</bdi></>}</p>
              {!b.whatsApp && b.projects.some((p) => p.switches.shareLink) && <p className="warn">{a.brokerNoNumber}</p>}
            </div>
            <div className="head-actions">
              {b.projects.length < d.projects.length && <button className="button plain" onClick={() => openProject(b)}>{a.brokerOpen}<span className="hidden">: {b.fullName}</span></button>}
              <button className="button plain" onClick={() => form.open({ title: b.fullName, fields: [{ name: 'whatsApp', label: a.brokerNumber, value: b.whatsApp, dir: 'ltr', hint: a.brokerNumberHint }], submit: (v) => send('PUT', `${url}/${b.id}/whatsapp`, v) })}>{a.brokerNumber}<span className="hidden">: {b.fullName}</span></button>
              <button className="link danger" onClick={() => form.open({ title: a.brokerRemoveAsk(b.fullName), text: a.brokerRemoveText, fields: [], submitLabel: a.remove, submit: () => send('DELETE', `${url}/${b.id}`) })}>{a.remove}<span className="hidden"> {b.fullName}</span></button>
            </div>
          </div>
          <ul className="rows">
            {b.projects.map((p) => {
              const on = brokerSwitches.filter((s) => p.switches[s])
              return (
                <li key={p.projectId}>
                  <span>
                    <strong>{nameOf(p.projectId)}</strong>
                    <span className="change">{on.length ? on.map((s) => a.brokerCan[s]).join(' · ') : a.brokerNothing}</span>
                    {(p.linkWorks || p.requests > 0) && <span className="change">{p.linkWorks && <>{a.brokerLinkOn} · </>}{a.linkCounts(number(p.requests), number(p.presses))}</span>}
                  </span>
                  <span className="row-actions">
                    <button className="link" onClick={() => form.open({ title: a.brokerAccessOf(b.fullName, nameOf(p.projectId)), fields: switchFields(p.switches), submit: (v) => send('PUT', `${url}/${b.id}/projects/${p.projectId}`, switchesOf(v)) })}>{a.changeAccess}<span className="hidden">: {a.brokerAccessOf(b.fullName, nameOf(p.projectId))}</span></button>
                    <button className="link danger" onClick={() => form.open({ title: a.brokerCloseAsk(b.fullName, nameOf(p.projectId)), text: a.brokerCloseText, fields: [], submitLabel: a.brokerClose, submit: () => send('DELETE', `${url}/${b.id}/projects/${p.projectId}`) })}>{a.remove}<span className="hidden">: {a.brokerAccessOf(b.fullName, nameOf(p.projectId))}</span></button>
                  </span>
                </li>
              )
            })}
          </ul>
        </section>
      ))}
      {d.invitations.length > 0 && (
        <section>
          <h2>{a.pending}</h2>
          <ul className="rows">
            {d.invitations.map((i) => (
              <li key={i.id}>
                <span><bdi>{i.email}</bdi><span className="change">{i.projectIds.map(nameOf).join(' · ')}</span></span>
                <span className="muted">{a.expires} {dateTime(i.expiresAt)}</span>
                <button className="link danger" onClick={() => form.open({ title: a.revokeAsk(i.email), fields: [], submitLabel: a.revoke, submit: () => send('DELETE', `${w.api}/team/invitations/${i.id}`) })}>{a.revoke}</button>
              </li>
            ))}
          </ul>
        </section>
      )}
      {form.dialog}
      {link && <Dialog title={a.linkTitle} onClose={() => setLink('')}><p>{a.linkText}</p><CopyText value={link} label={a.linkTitle} /><div className="form-actions"><button className="button plain" onClick={() => setLink('')}>{a.close}</button></div></Dialog>}
    </>
  )
}
