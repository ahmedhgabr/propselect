import { useState } from 'react'
import { send, useLoad } from './api.ts'
import { Dialog, type Field } from './Form.tsx'
import { useAdmin } from './messages.ts'
import { useSession, useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { importLevels, roles, type ActivityPage, type Role, type Team } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

export function TeamAdmin() {
  const { a, lang, dateTime } = useAdmin()
  const w = useWorkspace()
  const session = useSession()
  const load = useLoad<Team>(`${w.api}/team`)
  const form = useFormDialog(load.reload)
  const [link, setLink] = useState('')
  const [invited, setInvited] = useState('')
  const [copied, setCopied] = useState(false)
  const team = load.data
  if (!team) return <Pending load={load} />
  const allowed = roles.filter((r) => r !== 'owner' || w.role === 'owner')
  const roleField = (value: Role): Field => ({ name: 'role', label: a.role, type: 'select', value, options: allowed.map((r) => ({ value: r, label: `${a.roles[r]}: ${a.roleHints[r]}` })) })
  // Owners and administrators always import. Start from "none" so that changing their role gives nothing by accident.
  const importField = (m: Team['members'][number]): Field => ({
    name: 'importAccess', label: a.importAccess, type: 'select', hint: a.importAccessHint, value: m.role === 'owner' || m.role === 'administrator' ? 'none' : m.importAccess,
    options: importLevels.map((l) => ({ value: l, label: a.importLevels[l] })),
  })

  const alertsField = (m: Team['members'][number]): Field => ({ name: 'inquiryAlerts', label: a.inquiryAlerts, type: 'checkbox', value: m.inquiryAlerts, hint: team.emailEnabled ? a.inquiryAlertsHint : a.inquiryAlertsNoMail })

  return (
    <>
      <PageHead title={a.team}>
        <button className="button" onClick={() => form.open({
          title: a.invite, submitLabel: a.inviteSend,
          fields: [{ name: 'email', label: a.email, type: 'email', dir: 'ltr' }, roleField('viewer')],
          submit: async (v) => {
            const r = await send<{ token: string | null }>('POST', `${w.api}/team/invitations`, { ...v, language: lang })
            return r.ok ? { ...r, data: { ...r.data, email: v.email } } : r
          },
          done: (d) => {
            const { token, email } = d as { token: string | null; email: string }
            setCopied(false)
            setInvited(token ? '' : email)
            if (token) setLink(`${location.origin}/join#${token}`)
          },
        })}>{a.invite}</button>
      </PageHead>
      {invited && <p className="note" role="status">{a.invitedText(invited)}</p>}
      <ul className="rows">
        {team.members.map((m) => (
          <li key={m.id}>
            <span><strong>{m.fullName}</strong>{m.isYou && ` (${a.you})`}<br /><bdi className="muted">{m.email}</bdi></span>
            <span>{a.roles[m.role]}<br /><span className="muted">{a.importAccess}: {a.importLevels[m.importAccess]}{m.inquiryAlerts && <> · {a.inquiryAlertsOn}</>}</span></span>
            <span className="row-actions">
              {allowed.includes(m.role) && <>
                <button className="link" onClick={() => form.open({
                  title: m.fullName, fields: [roleField(m.role), importField(m), alertsField(m)],
                  submit: (v) => send('PUT', `${w.api}/team/members/${m.id}/access`, v),
                  done: () => m.isYou && session.refresh(), // Your own menu may have to change.
                })}>{a.changeAccess}<span className="hidden"> {m.fullName}</span></button>
                <button className="link danger" onClick={() => form.open({
                  title: a.removeAsk(m.fullName), fields: [], submitLabel: a.remove, submit: () => send('DELETE', `${w.api}/team/members/${m.id}`),
                  done: () => m.isYou && session.refresh(),
                })}>{a.remove}<span className="hidden"> {m.fullName}</span></button>
              </>}
            </span>
          </li>
        ))}
      </ul>
      {team.invitations.length > 0 && (
        <section>
          <h2>{a.pending}</h2>
          <ul className="rows">
            {team.invitations.map((i) => (
              <li key={i.id}>
                <bdi>{i.email}</bdi>
                <span className="muted">{a.roles[i.role]} · {a.expires} {dateTime(i.expiresAt)}</span>
                <button className="link danger" onClick={() => form.open({ title: a.revokeAsk(i.email), fields: [], submitLabel: a.revoke, submit: () => send('DELETE', `${w.api}/team/invitations/${i.id}`) })}>{a.revoke}</button>
              </li>
            ))}
          </ul>
        </section>
      )}
      {form.dialog}
      {link && (
        <Dialog title={a.linkTitle} onClose={() => setLink('')}>
          <p>{a.linkText}</p>
          <input className="copy" readOnly dir="ltr" value={link} aria-label={a.linkTitle} onFocus={(e) => e.target.select()} />
          <div className="form-actions">
            {/* The clipboard is only available over https; the field above can always be copied by hand. */}
            {navigator.clipboard && <button className="button" onClick={() => void navigator.clipboard.writeText(link).then(() => setCopied(true), () => {})}>{copied ? a.copied : a.copy}</button>}
            <button className="button plain" onClick={() => setLink('')}>{a.close}</button>
          </div>
        </Dialog>
      )}
    </>
  )
}

export function ActivityAdmin() {
  const { a, t, dateTime, number } = useAdmin()
  const w = useWorkspace()
  const [page, setPage] = useState(1)
  const load = useLoad<ActivityPage>(`${w.api}/activity?page=${page}`)
  const names: Record<string, string> = { ...a.roles, ...a.unitStatus, ...a.inquiryStatus, ...t.finishes, real: a.photoReal, render: a.photoRender, true: a.yes, false: a.no, draft: a.draft, published: a.published, ...a.importLevels }
  const importCounts = (changes: string) => {
    const c = JSON.parse(changes) as { Added: [null, string]; Changed: [null, string] }
    return `${a.added}: ${number(Number(c.Added[1]))} · ${a.changedCount}: ${number(Number(c.Changed[1]))}`
  }
  const show = (field: string, value: string | null) => {
    if (!value) return a.emptyValue
    if (field === 'Price') return number(Number(value))
    if (field === 'WhatsApp') return `\u200e${value}` // Keeps the plus sign in front in Arabic.
    return names[value[0].toLowerCase() + value.slice(1)] ?? value
  }
  return (
    <>
      <PageHead title={a.activity} />
      {!load.data ? <Pending load={load} /> : load.data.items.length === 0 && page === 1 ? <p>{a.noActivity}</p> : (
        <>
          <ul className="rows history">
            {load.data.items.map((x) => (
              <li key={x.id}>
                <span>
                  <strong>{x.userName ?? a.byItself}</strong> · {a.actionNames[x.action]} {a.entities[x.entityType] ?? x.entityType} <bdi>{x.entityType === 'Membership' ? a.roles[(x.label[0].toLowerCase() + x.label.slice(1)) as Role] : x.label}</bdi>
                  {x.changes && x.entityType === 'Import' && <span className="change">{importCounts(x.changes)}</span>}
                  {x.changes && x.entityType !== 'Import' && Object.entries(JSON.parse(x.changes) as Record<string, [string | null, string | null]>).filter(([field]) => !['Width', 'Height', 'X', 'Y'].includes(field)).map(([field, [from, to]]) => (
                    // Floor and type are stored as internal IDs, which mean nothing to people. Descriptions are too long.
                    <span className="change" key={field}>{a.fields[field] ?? field}{!field.endsWith('Id') && !field.endsWith('At') && !field.startsWith('Description') && <>: <bdi>{show(field, from)}</bdi> <span aria-hidden="true">{'→'}</span> <bdi>{show(field, to)}</bdi></>}</span>
                  ))}
                </span>
                <time className="muted small" dateTime={x.at}>{dateTime(x.at)}</time>
              </li>
            ))}
          </ul>
          {(page > 1 || load.data.hasMore) && (
            <div className="pager">
              <button className="button plain" disabled={page === 1} onClick={() => setPage(page - 1)}>{a.newer}</button>
              <button className="button plain" disabled={!load.data.hasMore} onClick={() => setPage(page + 1)}>{a.older}</button>
            </div>
          )}
        </>
      )}
    </>
  )
}
