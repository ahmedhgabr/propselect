import { useLanguage } from '../i18n/language.ts'

/** Opens a chat with the sales team. Nothing is sent until the buyer presses send in WhatsApp. */
export function WhatsAppLink({ number, subject, label, url }: { number: string; subject: string; label?: string; url?: string }) {
  const { t } = useLanguage()
  // Without the query, which may hold a buyer's filters.
  const message = `${t.whatsAppMessage(subject)}\n${url ?? `${window.location.origin}${window.location.pathname}`}`
  return (
    <a className="button outline" href={`https://wa.me/${number.replace('+', '')}?text=${encodeURIComponent(message)}`} target="_blank" rel="noopener noreferrer">{label ?? t.whatsApp}</a>
  )
}
