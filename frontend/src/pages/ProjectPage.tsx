import { Fragment, useMemo, useRef, useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { useProjectData } from '../api/client.ts'
import type { Building, Progress, ProjectView, Spot, UnitList } from '../api/types.ts'
import { Filters } from '../components/Filters.tsx'
import { InquiryForm } from '../components/InquiryForm.tsx'
import { Layout } from '../components/Layout.tsx'
import { Photos } from '../components/Photos.tsx'
import { Results, type FoundUnit } from '../components/Results.tsx'
import { Spots, SpotViewer } from '../components/SpotViewer.tsx'
import { LocationSection } from '../components/LocationSection.tsx'
import { PageStatus } from '../components/Status.tsx'
import { useLanguage } from '../i18n/language.ts'
import { sortZones } from '../masterplan/borders.ts'
import { MasterplanMap } from '../masterplan/MasterplanMap.tsx'
import { cheapestFirst, hasBudget, isSearching, readSearch, search as find, searchForBuilding } from '../search.ts'

export function ProjectPage() {
  const { slug = '' } = useParams()
  const { t, text, money, date, dateTime, delivery } = useLanguage()
  const [highlighted, setHighlighted] = useState<string | null>(null)
  const results = useRef<HTMLElement>(null)
  // In the address, so that going back from a building returns to the same zone and search, and both can be shared.
  const [params, setParams] = useSearchParams()
  const project = useProjectData<ProjectView>(slug)
  const list = useProjectData<UnitList>(slug, 'units')
  const more = project.state === 'ready' && (project.data.progressAt !== null || project.data.hasSpots)
  const progress = useProjectData<Progress>(...(more ? [slug, 'progress'] : []))
  const [spot, setSpot] = useState<Spot | null>(null)
  const units = useMemo<FoundUnit[]>(() => (list.state === 'ready' ? list.data.units.map((u) => ({ ...u, type: list.data.types[u.type] })) : []), [list])
  if (project.state !== 'ready') return <PageStatus result={project} />
  const plans = list.state === 'ready' ? list.data.plans : []
  const p = project.data
  const zones = p.zoneWord ? sortZones(p.buildings.map((b) => b.zone)) : []
  const zone = zones.find((z) => z === params.get('zone')) ?? null
  const change = (key: string, value: string | null, replace: boolean) => setParams((old) => {
    const changed = new URLSearchParams(old)
    if (value === null) changed.delete(key)
    else changed.set(key, value)
    return changed
  }, { replace })
  const openZone = (next: string | null) => change('zone', next, false)
  const query = searchForBuilding(params)
  const linkTo = (code: string) => `/p/${p.slug}/${code}${query}`

  const search = readSearch(params)
  const searching = isSearching(search)
  const allStatuses = params.get('available') === '0'
  const everywhere = searching ? find(allStatuses ? units : units.filter((u) => u.status === 'available'), search, plans) : []
  const matches = new Map<string, number>()
  for (const u of everywhere) matches.set(u.building, (matches.get(u.building) ?? 0) + 1)
  const inZone = new Set(p.buildings.filter((b) => !zone || b.zone === zone).map((b) => b.code))
  const found = cheapestFirst(everywhere.filter((u) => inZone.has(u.building)))
  const spots = progress.state === 'ready' ? progress.data.spots : []
  const nameOf = (code: string) => {
    const b = p.buildings.find((x) => x.code === code)
    return b ? text(b.name) : code
  }
  const clear = () => setParams(zone ? { zone } : {}, { replace: true })

  const buildingList = (buildings: Building[]) => (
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
            {(b.priceFrom !== null || b.delivery) && <span className="muted">{[b.priceFrom !== null && `${t.from} ${money(b.priceFrom, p.currency)}`, b.delivery && `${t.delivery} ${delivery(b.delivery)}`].filter(Boolean).join(' · ')}</span>}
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
      {units.length > 1 && (
        <section className="finder" aria-labelledby="finder">
          <h2 id="finder">{t.findUnit}</h2>
          <Filters units={units} plans={plans} currency={p.currency} search={search} set={(key, value) => change(key, value, true)}>
            {searching && (
              <>
                <label className="check">
                  <input type="checkbox" checked={allStatuses} onChange={(e) => change('available', e.target.checked ? '0' : null, true)} />
                  {t.showAllStatuses}
                </label>
                {allStatuses && (search.max !== null || hasBudget(search)) && <p className="muted small">{t.pricesHidden}</p>}
                <p className="found">
                  <button className="link" onClick={() => results.current?.scrollIntoView({ block: 'start' })}><span role="status">{t.matching}: <b>{found.length}</b></span></button>
                  <button className="link" onClick={clear}>{t.clearFilters}</button>
                </p>
              </>
            )}
          </Filters>
        </section>
      )}
      {list.state === 'error' && <p className="finder" role="alert">{t.searchFailed} <button className="link" onClick={list.retry}>{t.retry}</button></p>}
      <div className="explore">
        {p.masterplan && (
          <section aria-label={t.masterplan}>
            <MasterplanMap plan={p.masterplan} buildings={p.buildings} linkTo={linkTo} highlighted={highlighted} zoneWord={p.zoneWord} zone={zone} openZone={openZone} spots={spots} openSpot={setSpot} matches={searching && list.state === 'ready' ? matches : null} />
            <p className="muted map-hint">{zones.length > 0 && !zone ? t.mapHintZones : t.mapHint}</p>
          </section>
        )}
        {searching && list.state !== 'error' ? (
          <section className="buildings" ref={results}>
            <h2>{t.matching} {list.state === 'ready' && <span className="muted">({found.length})</span>}</h2>
            {zone && <p>{text(p.zoneWord!)} <bdi>{zone}</bdi> · <button className="link" onClick={() => openZone(null)}>{t.searchEverywhere}</button></p>}
            {list.state === 'loading' ? <p>{t.loading}</p>
              : found.length === 0 ? <p>{t.noMatches} <button className="link" onClick={clear}>{t.clearFilters}</button></p>
                : <Results key={params.toString()} slug={p.slug} units={found} buildings={p.buildings} currency={p.currency} highlight={setHighlighted} linkTo={(u) => `/p/${p.slug}/${u.building}/${u.number}${query}`} />}
          </section>
        ) : <section className="buildings">
          <h2>{t.buildings}</h2>
          {zones.length === 0 ? buildingList(p.buildings) : zones.filter((z) => !zone || z === zone).map((z) => {
            const own = p.buildings.filter((b) => b.zone === z)
            const free = own.reduce((sum, b) => sum + b.availableUnits, 0)
            return (
              <Fragment key={z}>
                <h3>
                  {p.masterplan && !zone ? <button className="link" onClick={() => openZone(z)}>{text(p.zoneWord!)} <bdi>{z}</bdi></button> : <span>{text(p.zoneWord!)} <bdi>{z}</bdi></span>}
                  <span className={free > 0 ? 'count' : 'count none'}>{free > 0 ? <>{t.available} <b>{free}</b></> : t.noneAvailable}</span>
                </h3>
                {buildingList(own)}
              </Fragment>
            )
          })}
          {zones.length > 0 && !zone && p.buildings.some((b) => !b.zone) && <><h3>{t.otherBuildings}</h3>{buildingList(p.buildings.filter((b) => !b.zone))}</>}
          {zone && <button className="button plain" onClick={() => openZone(null)}>{t.allBuildings}</button>}
        </section>}
      </div>
      {p.photos.length > 0 && <Photos photos={p.photos} name={text(p.name)} title={t.photos} />}
      {progress.state === 'ready' && progress.data.photos.length > 0 && <Photos photos={progress.data.photos} name={text(p.name)} title={t.progress} nameOf={nameOf} about={<p className="muted">{t.progressAt}: {date(progress.data.photos[0].takenOn!)}</p>} />}
      {progress.state === 'error' && <p className="photos" role="alert">{t.errorTitle} <button className="link" onClick={progress.retry}>{t.retry}</button></p>}
      {spots.length > 0 && <Spots spots={spots} open={setSpot} />}
      {spot && <SpotViewer spot={spot} close={() => setSpot(null)} />}
      {(p.mapUrl || p.nearby.length > 0) && <LocationSection location={text(p.location)} mapUrl={p.mapUrl} nearby={p.nearby} />}
      <div className="narrow">
        <InquiryForm slug={p.slug} title={t.inquireProject} subject={text(p.name)} developer={p.developer} whatsApp={p.whatsApp} />
      </div>
    </Layout>
  )
}
