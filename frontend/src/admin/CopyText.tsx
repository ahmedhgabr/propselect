import { useState } from 'react'
import { useAdmin } from './messages.ts'

/** An address to hand on. The field can always be copied by hand, because the clipboard is only available over https. */
export function CopyText({ value, label, button }: { value: string; label: string; button?: string }) {
  const { a } = useAdmin()
  const [copied, setCopied] = useState(false)
  return (
    <span className="copy-text">
      <input className="copy" readOnly dir="ltr" value={value} aria-label={label} onFocus={(e) => e.target.select()} />
      {navigator.clipboard && <button className="button plain" onClick={() => void navigator.clipboard.writeText(value).then(() => setCopied(true), () => {})}><span role="status">{copied ? a.copied : button ?? a.copyLink}</span></button>}
    </span>
  )
}
