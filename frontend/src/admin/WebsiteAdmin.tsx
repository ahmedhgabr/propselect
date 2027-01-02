import { useState } from 'react'
import { publicAddress } from '../via.ts'
import { send, useLoad } from './api.ts'
import { CopyText } from './CopyText.tsx'
import { failureText, useAdmin } from './messages.ts'
import { Pending } from './Shell.tsx'
import type { ProjectDetails, Website } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

/** The project on the developer's own website or address, and the private preview. */
export function WebsiteAdmin({ project, url, reload }: { project: ProjectDetails; url: string; reload: () => void }) {
  const { a } = useAdmin()
  const load = useLoad<Website>(`${url}/website`)
  const again = () => {
    load.reload()
    reload() // The project's own address changes its other links.
  }
  const form = useFormDialog(again)
  const [checking, setChecking] = useState(false)
  const [problem, setProblem] = useState('')
  const x = load.data
  const save = (sites: string[], domain: string | null) => send('PUT', `${url}/website`, { allowedSites: sites, domain, version: x?.version })

  async function check() {
    setChecking(true)
    setProblem('')
    const r = await send('POST', `${url}/website/check`)
    setChecking(false)
    if (!r.ok) setProblem(r.errors ? a.domainTaken : failureText(r, a))
    again()
  }

  const embed = `<iframe src="${window.location.origin}/p/${project.slug}" title="${project.name.en.replace(/&/g, '&amp;').replace(/"/g, '&quot;')}" style="width:100%;height:85vh;border:0" allow="fullscreen; clipboard-write; web-share"></iframe>`
  return (
    <>
      <section>
        <div className="section-head">
          <div><h2>{a.privatePreview}</h2><p className="muted">{a.previewAbout}</p></div>
          {x && !x.previewKey && <button className="button plain" onClick={() => void send('POST', `${url}/preview-link`).then(load.reload)}>{a.previewCreate}</button>}
        </div>
        {!x ? <Pending load={load} /> : x.previewKey && (
          <>
            <CopyText value={`${publicAddress(project.slug, null)}?preview=${x.previewKey}`} label={a.privatePreview} />
            <div className="row-actions start">
              <a className="link" href={`/p/${project.slug}?preview=${x.previewKey}`} target="_blank" rel="noreferrer">{a.previewOpen}</a>
              <button className="link" onClick={() => form.open({ title: a.previewReplace, text: a.previewReplaceText, fields: [], submitLabel: a.previewReplace, submit: () => send('POST', `${url}/preview-link`) })}>{a.previewReplace}</button>
              <button className="link danger" onClick={() => form.open({ title: a.previewStop, text: a.previewStopText, fields: [], submitLabel: a.previewStop, submit: () => send('DELETE', `${url}/preview-link`) })}>{a.previewStop}</button>
            </div>
          </>
        )}
      </section>
      {x && (
        <section>
          <div><h2>{a.website}</h2><p className="muted">{a.websiteAbout}</p></div>
          <div className="section-head">
            <h3>{a.embed}</h3>
            <button className="button plain" onClick={() => form.open({
              title: a.embed, submit: (v) => save(String(v.allowedSites ?? '').split(/[\s,]+/), x.domain),
              fields: [{ name: 'allowedSites', label: a.allowedSites, type: 'textarea', value: x.allowedSites.join('\n'), dir: 'ltr', hint: a.allowedSitesHint }],
            })}>{a.allowedSitesEdit}</button>
          </div>
          {x.allowedSites.length === 0 ? <p>{a.noAllowedSites}</p> : (
            <>
              <ul>{x.allowedSites.map((s) => <li key={s}><bdi dir="ltr">{s}</bdi></li>)}</ul>
              <p>{a.embedCode}</p>
              <CopyText value={embed} label={a.embedCode} button={a.embedCopy} />
            </>
          )}
          <div className="section-head">
            <h3>{a.domain}</h3>
            <button className="button plain" onClick={() => {
              setProblem('')
              form.open({
                title: a.domain, submit: (v) => save(x.allowedSites, v.domain as string | null),
                fields: [{ name: 'domain', label: a.domainAddress, value: x.domain, dir: 'ltr', hint: a.domainHint }],
              })
            }}>{x.domain ? a.edit : a.domainAdd}</button>
          </div>
          {!x.domain ? <p>{a.noDomain}</p> : (
            <>
              <p><strong><bdi dir="ltr">{x.domain}</bdi></strong> <span className={`tag ${x.domainWorks ? 'published' : 'draft'}`}>{x.domainWorks ? a.domainWorks : a.domainWaiting}</span></p>
              {!x.domainWorks && (
                <>
                  <p>{a.domainSteps}</p>
                  <div className="table"><table>
                    <thead><tr><th>{a.dnsType}</th><th>{a.dnsName}</th><th>{a.dnsTarget}</th></tr></thead>
                    <tbody><tr><td>CNAME</td><td><bdi dir="ltr">{x.domain}</bdi></td><td><bdi dir="ltr">{x.siteHost}</bdi></td></tr></tbody>
                  </table></div>
                </>
              )}
              <p className="head-actions"><button className="button plain" disabled={checking} onClick={() => void check()}>{checking ? a.domainChecking : a.domainCheck}</button></p>
              {problem && <p className="error" role="alert">{problem}</p>}
            </>
          )}
        </section>
      )}
      {form.dialog}
    </>
  )
}
