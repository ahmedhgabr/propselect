import { useState } from 'react'
import { useLanguage } from '../i18n/language.ts'

/** Arabic keyboards type ٥٠٠ for 500. Separators and anything else that isn't a digit are left out. */
const digits = (text: string) => text.replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x660)).replace(/\D/g, '').slice(0, 13)

/** A whole amount of money, grouped for reading except while it is being typed. */
export function AmountInput({ value, set, currency }: { value: number | null; set: (value: string | null) => void; currency: string }) {
  const { number } = useLanguage()
  const [typed, setTyped] = useState<string | null>(null)
  return (
    <input type="text" inputMode="numeric" autoComplete="off" dir="ltr" placeholder={currency} value={typed ?? (value === null ? '' : number(value))}
      onFocus={() => setTyped(value === null ? '' : String(value))} onBlur={() => setTyped(null)}
      onChange={(e) => {
        const next = digits(e.target.value)
        setTyped(next)
        set(next || null)
      }} />
  )
}
