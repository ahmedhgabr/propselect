import type { ReactNode } from 'react'
import type { PlanTerms, Unit } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'
import { areaChoices, finishes, priceRange, type Search } from '../search.ts'
import { AmountInput } from './AmountInput.tsx'

type Props = {
  /** The units to choose from, before any filter. */
  units: Unit[]
  plans: PlanTerms[]
  currency: string
  search: Search
  set: (key: string, value: string | null) => void
  /** Shown after the filters. */
  children?: ReactNode
}

/** A chosen value always stays in its list, even when no unit here has it, so that an active filter is never hidden. */
const withChosen = <T,>(choices: T[], chosen: T | null) => (chosen === null || choices.includes(chosen) ? choices : [...choices, chosen])
const ascending = (a: number, b: number) => a - b

export function Filters({ units, plans, currency, search, set, children }: Props) {
  const { t, text, money, number } = useLanguage()
  const beds = withChosen([...new Set(units.map((u) => u.bedrooms))], search.beds).sort(ascending)
  const areas = withChosen(areaChoices(units.map((u) => u.area)), search.area).sort(ascending)
  const names = new Map(units.map((u) => [u.type.en, text(u.type)]))
  const types = withChosen([...names.keys()], search.type)
  const given = new Set(units.map((u) => u.finishing ?? null))
  const range = priceRange(units.flatMap((u) => (u.price === null ? [] : [u.price])))

  return (
    <div className="filters">
      {(beds.length > 1 || search.beds !== null) && (
        <label>
          {t.bedrooms}
          <select value={search.beds ?? ''} onChange={(e) => set('beds', e.target.value || null)}>
            <option value="">{t.any}</option>
            {beds.map((n) => <option key={n} value={n}>{n}</option>)}
          </select>
        </label>
      )}
      {areas.length > 0 && (
        <label>
          {t.minArea}
          <select value={search.area ?? ''} onChange={(e) => set('area', e.target.value || null)}>
            <option value="">{t.any}</option>
            {areas.map((n) => <option key={n} value={n}>{number(n)} {t.sqm}</option>)}
          </select>
        </label>
      )}
      {(types.length > 1 || search.type !== null) && (
        <label>
          {t.type}
          <select value={search.type ?? ''} onChange={(e) => set('type', e.target.value || null)}>
            <option value="">{t.any}</option>
            {types.map((en) => <option key={en} value={en}>{names.get(en) ?? en}</option>)}
          </select>
        </label>
      )}
      {(given.size > 1 || search.finishing !== null) && (
        <label>
          {t.finishing}
          <select value={search.finishing ?? ''} onChange={(e) => set('finishing', e.target.value || null)}>
            <option value="">{t.any}</option>
            {finishes.filter((f) => given.has(f) || f === search.finishing).map((f) => <option key={f} value={f}>{t.finishes[f]}</option>)}
          </select>
        </label>
      )}
      {range ? (
        <label className="grow">
          <span>{t.maxPrice}: <b>{search.max === null ? t.any : money(search.max, currency)}</b></span>
          <input type="range" min={range.low} max={range.high} step={range.step} value={search.max ?? range.high}
            onChange={(e) => set('max', Number(e.target.value) >= range.high ? null : e.target.value)} />
        </label>
      ) : search.max !== null && (
        <p>{t.maxPrice}: <b>{money(search.max, currency)}</b> <button className="link" onClick={() => set('max', null)}>{t.clearPrice}</button></p>
      )}
      {(plans.length > 0 || search.down !== null) && <label>{t.maxDown}<AmountInput value={search.down} set={(v) => set('down', v)} currency={currency} /></label>}
      {(plans.length > 0 || search.monthly !== null) && <label>{t.maxMonthly}<AmountInput value={search.monthly} set={(v) => set('monthly', v)} currency={currency} /></label>}
      {children}
    </div>
  )
}
