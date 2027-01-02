import { useState } from 'react'
import { Link } from 'react-router-dom'
import type { Building, Unit } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'
import type { Offer } from '../search.ts'
import { OfferLine } from './OfferLine.tsx'
import { SaveButton } from './SaveButton.tsx'
import { StatusTag } from './StatusTag.tsx'

export type FoundUnit = Unit & { building: string; offer?: Offer }

const pageSize = 30

/** Units of several buildings. Give it a new key for a new search, so it starts from the top again. */
export function Results({ units, buildings, slug, currency, linkTo, highlight }: {
  slug: string
  units: FoundUnit[]; buildings: Building[]; currency: string
  linkTo: (u: FoundUnit) => string
  highlight: (building: string | null) => void
}) {
  const { t, text, money, number, floorName } = useLanguage()
  const [shown, setShown] = useState(pageSize)
  const byCode = new Map(buildings.map((b) => [b.code, b]))
  return (
    <>
      <ul className="units">
        {units.slice(0, shown).map((u) => {
          const b = byCode.get(u.building)
          const building = b ? text(b.name) : u.building
          // A villa is known by its building's name.
          const alone = u.floor === null && b?.totalUnits === 1
          return (
            <li key={`${u.building}/${u.number}`}>
              <Link to={linkTo(u)} className={u.status}
                onPointerEnter={() => highlight(u.building)} onPointerLeave={() => highlight(null)}
                onFocus={() => highlight(u.building)} onBlur={() => highlight(null)}>
                <strong>{alone ? building : `${t.unit} ${u.number}`}</strong>
                {u.status === 'available' ? <span className="cost">{u.price === null ? t.priceOnRequest : money(u.price, currency)}</span> : <StatusTag status={u.status} />}
                <span>{alone ? text(u.type) : [building, ...(u.floor === null ? [] : [floorName(u.floor)])].join(' · ')}</span>
                <span>{number(u.area)} {t.sqm}</span>
                {!alone && <span className="muted">{text(u.type)}</span>}
                {u.offer && <OfferLine offer={u.offer} currency={currency} />}
              </Link>
              <SaveButton slug={slug} building={u.building} number={u.number} name={alone ? building : `${building} · ${t.unit} ${u.number}`} />
            </li>
          )
        })}
      </ul>
      {units.length > shown && <button className="button outline" onClick={() => setShown(shown + pageSize)}>{t.showMore}</button>}
    </>
  )
}
