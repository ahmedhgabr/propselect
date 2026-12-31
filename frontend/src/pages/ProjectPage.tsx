import { Fragment, useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { useProjectData } from '../api/client.ts'
import type { Building, ProjectView } from '../api/types.ts'
import { InquiryForm } from '../components/InquiryForm.tsx'
import { Layout } from '../components/Layout.tsx'
import { Photos } from '../components/Photos.tsx'
import { PageStatus } from '../components/Status.tsx'
import { useLanguage } from '../i18n/language.ts'
import { sortZones } from '../masterplan/borders.ts'
import { MasterplanMap } from '../masterplan/MasterplanMap.tsx'

export function ProjectPage() {
  const { slug = '' } = useParams()
  const { t, text, money, dateTime } = useLanguage()
  const [highlighted, setHighlighted] = useState<string | null>(null)
  // In the address, so that going back from a building returns to its zone, and a zone can be shared.
  const [params, setParams] = useSearchParams()
  const project = useProjectData<ProjectView>(slug)
  if (project.state !== 'ready') return <PageStatus result={project} />
  const p = project.data
  const zones = p.zoneWord ? sortZones(p.buildings.map((b) => b.zone)) : []
  const zone = zones.find((z) => z === params.get('zone')) ?? null
  const openZone = (next: string | null) => setParams((old) => {
    const changed = new URLSearchParams(old)
    if (next === null) changed.delete('zone')
    else changed.set('zone', next)
    return changed
  })
  const linkTo = (code: string) => `/p/${p.slug}/${code}`

  const list = (buildings: Building[]) => (
    <ul>
      {buildings.map((b) => (
        <li key={b.code}>
          <Link to={linkTo(b.code)}
            onPointerEnter={() => setHighlighted(b.code)} onPointerLeave={() => setHighlighted(null)}
            onFocus={() => setHighlighted(b.code)} onBlur={() => setHighlighted(null)}>
            <strong>{text(b.name)}</strong>
            <span className={b.availableUnits > 0 ? 'count' : 'count none'}>
              {b.availableUnits > 0 ? <>{t.available} <b>{b.availableUnits}</b> / {b.totalUnits}</> : t.noneAvailable}
            </span>
            {b.priceFrom !== null && <span className="muted">{t.from} {money(b.priceFrom, p.currency)}</span>}
          </Link>
        </li>
      ))}
    </ul>
  )

  return (
    <Layout title={text(p.name)} developer={p.developer}>
      <div className="intro">
        <h1>{text(p.name)}</h1>
        <p>{text(p.location)}</p>
        {p.description && <p className="description">{text(p.description)}</p>}
        {p.inventoryUpdatedAt && <p className="muted">{t.updated} <time dateTime={p.inventoryUpdatedAt}>{dateTime(p.inventoryUpdatedAt)}</time></p>}
      </div>
      <div className="explore">
        {p.masterplan && (
          <section aria-label={t.masterplan}>
            <MasterplanMap plan={p.masterplan} buildings={p.buildings} linkTo={linkTo} highlighted={highlighted} zoneWord={p.zoneWord} zone={zone} openZone={openZone} />
            <p className="muted map-hint">{zones.length > 0 && !zone ? t.mapHintZones : t.mapHint}</p>
          </section>
        )}
        <section className="buildings">
          <h2>{t.buildings}</h2>
          {zones.length === 0 ? list(p.buildings) : zones.filter((z) => !zone || z === zone).map((z) => {
            const own = p.buildings.filter((b) => b.zone === z)
            const free = own.reduce((sum, b) => sum + b.availableUnits, 0)
            return (
              <Fragment key={z}>
                <h3>
                  {p.masterplan && !zone ? <button className="link" onClick={() => openZone(z)}>{text(p.zoneWord!)} <bdi>{z}</bdi></button> : <span>{text(p.zoneWord!)} <bdi>{z}</bdi></span>}
                  <span className={free > 0 ? 'count' : 'count none'}>{free > 0 ? <>{t.available} <b>{free}</b></> : t.noneAvailable}</span>
                </h3>
                {list(own)}
              </Fragment>
            )
          })}
          {zones.length > 0 && !zone && p.buildings.some((b) => !b.zone) && <><h3>{t.otherBuildings}</h3>{list(p.buildings.filter((b) => !b.zone))}</>}
          {zone && <button className="button plain" onClick={() => openZone(null)}>{t.allBuildings}</button>}
        </section>
      </div>
      {p.photos.length > 0 && <Photos photos={p.photos} name={text(p.name)} />}
      <div className="narrow">
        <InquiryForm slug={p.slug} title={t.inquireProject} subject={text(p.name)} developer={p.developer} whatsApp={p.whatsApp} />
      </div>
    </Layout>
  )
}
