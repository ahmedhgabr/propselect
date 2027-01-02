import { useLanguage } from '../i18n/language.ts'
import { useShortlist } from '../shortlist.ts'

export function SaveButton({ slug, building, number, name, labelled = false }: { slug: string; building: string; number: string; name: string; labelled?: boolean }) {
  const { t } = useLanguage()
  const list = useShortlist(slug)
  const unit = { building, number }
  const saved = list.has(unit)
  return (
    <button className={labelled ? 'save labelled' : 'save'} aria-pressed={saved} aria-label={`${t.save}: ${name}`} disabled={!saved && list.full} title={!saved && list.full ? t.listFull : undefined} onClick={() => list.toggle(unit)}>
      <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 20.5 4.2 12.9a4.9 4.9 0 0 1 0-7 5 5 0 0 1 7 0l.8.8.8-.8a5 5 0 0 1 7 0 4.9 4.9 0 0 1 0 7z" /></svg>
      {labelled && <span>{saved ? t.saved : t.save}</span>}
    </button>
  )
}
