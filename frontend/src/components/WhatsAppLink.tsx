import { useParams } from 'react-router-dom'
import { countPress } from '../api/client.ts'
import { useLanguage } from '../i18n/language.ts'
import { useSharedUrl, useVia } from '../via.ts'

/** Opens a chat with whoever shared the link, or else with the sales team. Nothing is sent until the buyer presses send in WhatsApp. */
export function WhatsAppLink({ number, subject, label, url }: { number: string; subject: string; label?: string; url?: string }) {
  const { t } = useLanguage()
  const { slug = '' } = useParams()
  const via = useVia()
  const message = `${t.whatsAppMessage(subject)}\n${useSharedUrl(url)}`
  return (
    <a className="button outline" href={`https://wa.me/${number.replace('+', '')}?text=${encodeURIComponent(message)}`} target="_blank" rel="noopener noreferrer"
      onClick={() => via && countPress(slug, via)}>{label ?? t.whatsApp}</a>
  )
}
