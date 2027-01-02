import { useEffect, useState, type RefObject } from 'react'
import { useLanguage } from '../i18n/language.ts'
import { ShareButton } from './ShareButton.tsx'
import { WhatsAppLink } from './WhatsAppLink.tsx'

/** On phones, ways to contact the sales team that stay in reach. It makes way while the form itself is on screen. */
export function ContactBar({ form, whatsApp, subject, url }: { form: RefObject<HTMLElement | null>; whatsApp: string | null; subject: string; url?: string }) {
  const { t } = useLanguage()
  const [formShown, setFormShown] = useState(false)
  useEffect(() => {
    if (!form.current) return
    const watch = new IntersectionObserver(([e]) => setFormShown(e.isIntersecting))
    watch.observe(form.current)
    return () => watch.disconnect()
  }, [form])

  const call = () => {
    const choice = form.current?.querySelector<HTMLInputElement>('input[value=callback]')
    choice?.click() // So that the form shows the fields of a call.
    form.current?.scrollIntoView({ block: 'start' })
    form.current?.querySelector<HTMLInputElement>('input[name=fullName]')?.focus({ preventScroll: true })
  }
  return (
    <div className="contact-bar" role="group" aria-label={t.contact} hidden={formShown}>
      {whatsApp && <WhatsAppLink number={whatsApp} subject={subject} url={url} label={t.whatsAppShort} />}
      <button className="button" onClick={call}>{t.callback}</button>
      {/* Without the query, which may hold a buyer's filters. */}
      <ShareButton title={subject} url={url ?? `${location.origin}${location.pathname}`} />
    </div>
  )
}
