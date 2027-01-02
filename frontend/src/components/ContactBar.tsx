import { useEffect, useState, type RefObject } from 'react'
import { useLanguage } from '../i18n/language.ts'
import { WhatsAppLink } from './WhatsAppLink.tsx'

/** On phones, ways to contact the sales team that stay in reach. It makes way while the form itself is on screen. */
export function ContactBar({ form, whatsApp, subject }: { form: RefObject<HTMLElement | null>; whatsApp: string | null; subject: string }) {
  const { t } = useLanguage()
  const [formShown, setFormShown] = useState(false)
  const [copied, setCopied] = useState(false)
  useEffect(() => {
    if (!form.current) return
    const watch = new IntersectionObserver(([e]) => setFormShown(e.isIntersecting))
    watch.observe(form.current)
    return () => watch.disconnect()
  }, [form])

  const call = () => {
    const choice = form.current?.querySelector<HTMLInputElement>('input[value=callback]')
    if (choice) choice.checked = true
    form.current?.scrollIntoView({ block: 'start' })
    form.current?.querySelector<HTMLInputElement>('input[name=fullName]')?.focus({ preventScroll: true })
  }
  async function share() {
    // Without the query, which may hold a buyer's filters.
    const url = `${location.origin}${location.pathname}`
    try {
      if (navigator.share) return await navigator.share({ title: subject, url })
      await navigator.clipboard.writeText(url)
      setCopied(true)
      setTimeout(() => setCopied(false), 3000)
    } catch {
      // Closing the share sheet is not a problem to report.
    }
  }
  // Without https neither way of sharing exists.
  const canShare = typeof navigator.share === 'function' || !!navigator.clipboard
  return (
    <div className="contact-bar" role="group" aria-label={t.contact} hidden={formShown}>
      {whatsApp && <WhatsAppLink number={whatsApp} subject={subject} label={t.whatsAppShort} />}
      <button className="button" onClick={call}>{t.callback}</button>
      {canShare && <button className="button outline" onClick={() => void share()}><span role="status">{copied ? t.linkCopied : t.share}</span></button>}
    </div>
  )
}
