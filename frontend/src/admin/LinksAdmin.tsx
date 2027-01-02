import { useState } from 'react'
import { send, useLoad } from './api.ts'
import type { Field } from './Form.tsx'
import { useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { Pending } from './Shell.tsx'
import type { ProjectDetails, SourceLink } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

/** Addresses of a project for ads, channels and people, each with a name that its requests carry. */
export function LinksAdmin({ project, url }: { project: ProjectDetails; url: string }) {
  const { a, number } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<SourceLink[]>(`${url}/links`)
  const form = useFormDialog(load.reload)
  const [copied, setCopied] = useState('')
  const address = (x: SourceLink) => `${location.origin}/p/${project.slug}?via=${x.code}`
  const fields = (x?: SourceLink): Field[] => [
    { name: 'name', label: a.linkName, value: x?.name, hint: a.linkNameHint },
    { name: 'whatsApp', label: a.linkWhatsApp, value: x?.whatsApp, dir: 'ltr', hint: a.linkWhatsAppHint },
    ...(x ? [{ name: 'isActive', label: a.linkActive, type: 'checkbox' as const, value: x.isActive, hint: a.linkActiveHint }] : []),
  ]
  return (
    <section>
      <div className="section-head">
        <div><h2>{a.links}</h2><p className="muted">{a.linksAbout}</p></div>
        <button className="button plain" onClick={() => form.open({ title: a.newLink, fields: fields(), submit: (v) => send('POST', `${url}/links`, v) })}>{a.newLink}</button>
      </div>
      {!load.data ? <Pending load={load} /> : load.data.length === 0 ? <p>{a.noLinks}</p> : (
        <ul className="rows">
          {load.data.map((x) => (
            <li key={x.id}>
              <span>
                <strong>{x.name}</strong>{!x.isActive && <> <span className="tag draft">{a.linkOff}</span></>}
                <input className="copy" readOnly dir="ltr" value={address(x)} aria-label={`${a.links}: ${x.name}`} onFocus={(e) => e.target.select()} />
                <span className="change">{a.linkCounts(number(x.requests), number(x.presses))}{x.whatsApp && <> · {a.whatsAppShort} <bdi dir="ltr">{x.whatsApp}</bdi></>}</span>
              </span>
              <span className="row-actions">
                {navigator.clipboard && <button className="link" onClick={() => void navigator.clipboard.writeText(address(x)).then(() => setCopied(x.id), () => {})}><span role="status">{copied === x.id ? a.copied : a.copyLink}</span><span className="hidden"> {x.name}</span></button>}
                <button className="link" onClick={() => form.open({ title: a.editLink, fields: fields(x), submit: (v) => send('PUT', `${w.api}/links/${x.id}`, v) })}>{a.edit}<span className="hidden"> {x.name}</span></button>
                {/* One that brought requests keeps its name on them, so it can only be switched off. */}
                {x.requests === 0 && <button className="link danger" onClick={() => form.open({ title: a.deleteLink(x.name), text: a.deleteLinkText, fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${w.api}/links/${x.id}`) })}>{a.delete}<span className="hidden"> {x.name}</span></button>}
              </span>
            </li>
          ))}
        </ul>
      )}
      {form.dialog}
    </section>
  )
}
