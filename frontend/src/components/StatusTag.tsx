import type { UnitStatus } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'

export function StatusTag({ status }: { status: UnitStatus }) {
  const { t } = useLanguage()
  return <span className={`tag ${status}`}>{t[status]}</span>
}
