import { useState } from 'react'
import { send, useLoad } from './api.ts'
import { Form } from './Form.tsx'
import { useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'

const periods = [3, 6, 12, 24, 36]

export function PrivacyAdmin() {
  const { a, number } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<{ policyUrl: string | null; keepInquiriesMonths: number | null }>(`${w.api}/privacy`)
  const [saved, setSaved] = useState(false)
  if (!load.data) return <Pending load={load} />
  const p = load.data
  return (
    <>
      <PageHead title={a.privacy} />
      <div className="import-start">
        <p>{a.privacyIntro}</p>
        <Form submitLabel={a.save} done={() => setSaved(true)}
          submit={(v) => {
            setSaved(false)
            return send('PUT', `${w.api}/privacy`, { policyUrl: v.policyUrl, keepInquiriesMonths: v.keepInquiriesMonths === null ? null : Number(v.keepInquiriesMonths) })
          }}
          fields={[
            { name: 'policyUrl', label: a.policyUrl, value: p.policyUrl, dir: 'ltr', hint: a.policyUrlHint },
            { name: 'keepInquiriesMonths', label: a.keepInquiries, type: 'select', value: p.keepInquiriesMonths, hint: a.keepInquiriesHint, options: [{ value: '', label: a.keepForever }, ...periods.map((m) => ({ value: String(m), label: a.months(m, number(m)) }))] },
          ]} />
        {saved && <p role="status">{a.saved}</p>}
      </div>
    </>
  )
}
