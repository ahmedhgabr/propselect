import { useLayoutEffect, useMemo, useState, type ReactNode } from 'react'
import { LanguageContext, type LanguageTools } from './language.ts'
import { messages, type Language } from './messages.ts'

const storageKey = 'propselect.language'
// Western digits in both languages, so figures match unit numbers and signage.
const locales: Record<Language, string> = { en: 'en-GB', ar: 'ar-EG-u-nu-latn' }

function initialLanguage(): Language {
  const asked = new URLSearchParams(location.search).get('lang')
  if (asked === 'en' || asked === 'ar') return asked
  try {
    const saved = localStorage.getItem(storageKey)
    if (saved === 'en' || saved === 'ar') return saved
  } catch {
    // Storage may be blocked; the browser's language is a good default.
  }
  return navigator.language.startsWith('ar') ? 'ar' : 'en'
}

export function LanguageProvider({ children }: { children: ReactNode }) {
  const [lang, setLangState] = useState(initialLanguage)

  useLayoutEffect(() => {
    document.documentElement.lang = lang
    document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr'
  }, [lang])

  const tools = useMemo<LanguageTools>(() => {
    const t = messages[lang]
    const locale = locales[lang]
    return {
      lang,
      t,
      setLang(next) {
        setLangState(next)
        try {
          localStorage.setItem(storageKey, next)
        } catch {
          // The choice still applies to this visit.
        }
      },
      text: (value) => value[lang],
      number: (value) => new Intl.NumberFormat(locale).format(value),
      money: (value, currency) =>
        new Intl.NumberFormat(locale, { style: 'currency', currency, currencyDisplay: lang === 'ar' ? 'symbol' : 'code', maximumFractionDigits: 0 }).format(value),
      dateTime: (iso) => new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(iso)),
      date: (day) => new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(day)),
      delivery: ({ year, quarter }) => t.quarter(quarter, year),
      floorName: (floor) => (floor === 0 ? t.groundFloor : floor < 0 ? `${t.basement} ${-floor}` : `${t.floor} ${floor}`),
    }
  }, [lang])

  return <LanguageContext value={tools}>{children}</LanguageContext>
}
