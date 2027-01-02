import { createContext, use } from 'react'
import type { Text } from '../api/types.ts'
import type { Language, Messages } from './messages.ts'

export type LanguageTools = {
  lang: Language
  t: Messages
  setLang: (lang: Language) => void
  text: (value: Text) => string
  number: (value: number) => string
  money: (value: number, currency: string) => string
  dateTime: (iso: string) => string
  /** A day without a time, such as 2026-12-31. */
  date: (day: string) => string
  delivery: (value: { year: number; quarter: number }) => string
  floorName: (floor: number) => string
}

export const LanguageContext = createContext<LanguageTools | null>(null)

export function useLanguage(): LanguageTools {
  const tools = use(LanguageContext)
  if (!tools) throw new Error('LanguageProvider is missing')
  return tools
}
