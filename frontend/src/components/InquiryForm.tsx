import { useId, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { newId, sendInquiry } from '../api/client.ts'
import type { Developer, InquiryType } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'
import { WhatsAppLink } from './WhatsAppLink.tsx'

type Props = { slug: string; title: string; subject: string; developer: Developer; whatsApp: string | null; buildingCode?: string; unitNumber?: string; units?: { buildingCode: string; number: string }[]; whatsAppSubject?: string; url?: string; children?: ReactNode }

const types: InquiryType[] = ['callback', 'siteVisit', 'information']

export function InquiryForm({ slug, title, subject, developer, whatsApp, buildingCode, unitNumber, units, whatsAppSubject, url, children }: Props) {
  const { t, lang } = useLanguage()
  const id = useId()
  const submissionId = useRef<string>(null) // Kept across retries so the server saves one request.
  const [state, setState] = useState<'idle' | 'sending' | 'sent'>('idle')
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [failure, setFailure] = useState('')

  if (state === 'sent')
    return (
      <section className="inquiry" role="status">
        <h2>{t.sentTitle}</h2>
        <p>{t.sentText}</p>
        <p className="muted">{subject}</p>
      </section>
    )

  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    if (state === 'sending') return
    const form = e.currentTarget
    const value = (name: string) => String(new FormData(form).get(name) ?? '')
    setState('sending')
    setErrors({})
    setFailure('')
    submissionId.current ??= newId()
    const result = await sendInquiry(slug, {
      submissionId: submissionId.current,
      type: value('type') as InquiryType,
      fullName: value('fullName'),
      phone: value('phone'),
      message: value('message'),
      website: value('website'),
      language: lang,
      buildingCode,
      unitNumber,
      units,
    })
    if (result === 'sent') return setState('sent')
    setState('idle')
    if (result === 'tooMany') return setFailure(t.tooMany)
    if (result === 'failed') return setFailure(t.sendFailed)
    setErrors(result.errors)
    const first = ['fullName', 'phone', 'message'].find((f) => result.errors[f])
    if (first) (form.elements.namedItem(first) as HTMLElement | null)?.focus()
    else setFailure(t.sendFailed)
  }

  const messageFor = (field: string) => {
    const code = errors[field]?.[0]
    if (!code) return ''
    if (code === 'tooLong') return t.tooLong
    if (field === 'fullName') return t.nameRequired
    if (field === 'phone') return code === 'required' ? t.phoneRequired : t.phoneInvalid
    return t.sendFailed
  }
  const describe = (field: string) => ({
    id: `${id}-${field}`,
    name: field,
    'aria-invalid': !!errors[field],
    'aria-describedby': errors[field] ? `${id}-${field}-error` : undefined,
  })
  const error = (field: string) =>
    errors[field] && <span className="error" id={`${id}-${field}-error`}>{messageFor(field)}</span>

  return (
    <section className="inquiry" aria-labelledby={`${id}-title`}>
      <h2 id={`${id}-title`}>{title}</h2>
      <p className="muted">{subject}</p>
      <form onSubmit={submit} noValidate>
        {children}
        <fieldset className="choices">
          <legend className="hidden">{title}</legend>
          {types.map((type, i) => (
            <label key={type}>
              <input type="radio" name="type" value={type} defaultChecked={i === 0} />
              <span>{t[type]}</span>
            </label>
          ))}
        </fieldset>
        <label htmlFor={`${id}-fullName`}>{t.fullName}</label>
        <input {...describe('fullName')} autoComplete="name" maxLength={150} />
        {error('fullName')}
        <label htmlFor={`${id}-phone`}>{t.phone}</label>
        <input {...describe('phone')} type="tel" autoComplete="tel" dir="ltr" maxLength={30} />
        {error('phone')}
        <label htmlFor={`${id}-message`}>{t.message}</label>
        <textarea {...describe('message')} rows={3} maxLength={1000} />
        {error('message')}
        <div className="hidden" aria-hidden="true">
          <label htmlFor={`${id}-website`}>{t.website}</label>
          <input id={`${id}-website`} name="website" tabIndex={-1} autoComplete="off" />
        </div>
        {failure && <p className="error" role="alert">{failure}</p>}
        <div className="contact">
          <button className="button" disabled={state === 'sending'}>{state === 'sending' ? t.sending : t.send}</button>
          {whatsApp && <WhatsAppLink number={whatsApp} subject={whatsAppSubject ?? subject} url={url} />}
        </div>
        <p className="muted small">{t.privacy(developer.name)}{developer.policyUrl && <> <a href={developer.policyUrl} target="_blank" rel="noopener noreferrer">{t.privacyPolicy}</a></>}</p>
      </form>
    </section>
  )
}
