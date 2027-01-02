import { useState } from 'react'
import { useLanguage } from '../i18n/language.ts'
import { useSharedUrl } from '../via.ts'

export function ShareButton({ title, url: address, label, className = 'button outline' }: { title: string; url?: string; label?: string; className?: string }) {
  const { t } = useLanguage()
  const url = useSharedUrl(address)
  const [copied, setCopied] = useState(false)
  // Without https neither way of sharing exists.
  if (typeof navigator.share !== 'function' && !navigator.clipboard) return null
  async function share() {
    try {
      if (navigator.share) return await navigator.share({ title, url })
      await navigator.clipboard.writeText(url)
      setCopied(true)
      setTimeout(() => setCopied(false), 3000)
    } catch {
      // Closing the share sheet is not a problem to report.
    }
  }
  return <button type="button" className={className} onClick={() => void share()}><span role="status">{copied ? t.linkCopied : (label ?? t.share)}</span></button>
}
