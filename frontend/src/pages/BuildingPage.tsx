import { useEffect, useRef } from 'react'
import { Link, Navigate, useParams, useSearchParams } from 'react-router-dom'
import { useProjectData } from '../api/client.ts'
import type { BuildingView, ProjectView, Unit } from '../api/types.ts'
import { Filters } from '../components/Filters.tsx'
import { Layout } from '../components/Layout.tsx'
import { OfferLine } from '../components/OfferLine.tsx'
import { Photos } from '../components/Photos.tsx'
import { SaveButton } from '../components/SaveButton.tsx'
import { PageStatus } from '../components/Status.tsx'
import { StatusTag } from '../components/StatusTag.tsx'
import { useLanguage } from '../i18n/language.ts'
import { FloorMap } from '../masterplan/FloorMap.tsx'
import { readSearch, search as find, searchForProject } from '../search.ts'

export function BuildingPage() {
  const { slug = '', building = '' } = useParams()
  const { t, text, money, number, date, delivery, floorName } = useLanguage()
  // Filters live in the address, so a filtered view can be shared and survives going back.
  const [params, setParams] = useSearchParams()
  const list = useRef<HTMLElement>(null)
  const clicked = useRef(false)
  const asked = params.get('floor')
  useEffect(() => {
    if (!clicked.current) return
    clicked.current = false
    // On a phone the drawing is below the floors.
    if (matchMedia('(max-width: 899px)').matches) list.current?.querySelector('.floor-map')?.scrollIntoView({ block: 'start' })
  }, [asked])
  const project = useProjectData<ProjectView>(slug)
  const result = useProjectData<BuildingView>(slug, 'buildings', building)
  if (project.state !== 'ready') return <PageStatus result={project} />
  if (result.state !== 'ready') return <PageStatus result={result} />
  const b = result.data

  const query = params.size ? `?${params}` : ''
  // A villa is a single home with nothing to choose between.
  if (b.floors.length === 0 && b.units.length === 1) return <Navigate to={`/p/${slug}/${b.code}/${b.units[0].number}${query}`} replace />

  const zone = project.data.buildings.find((x) => x.code === b.code)?.zone
  const set = (key: string, value: string | null) =>
    setParams((old) => {
      const next = new URLSearchParams(old)
      if (value === null) next.delete(key)
      else next.set(key, value)
      return next
    }, { replace: true })

  const floor = asked !== null && b.floors.includes(Number(asked)) ? Number(asked) : null
  const drawing = b.floorDrawings.find((d) => d.floor === (b.floors.length === 1 ? b.floors[0] : floor))
  const search = readSearch(params)
  const onlyAvailable = params.get('available') === '1'
  const matches = (u: Unit) => (floor === null || u.floor === floor) && (!onlyAvailable || u.status === 'available')
  const units = find(b.units.filter(matches), search, b.plans)

  return (
    <Layout title={text(b.name)} developer={project.data.developer} crumbs={[{ label: text(project.data.name), to: `/p/${slug}${searchForProject(params)}` }, ...(b.zone && zone ? [{ label: text(b.zone), to: `/p/${slug}${searchForProject(params, zone)}` }] : [])]}>
      <div className="intro">
        <h1>{text(b.name)}</h1>
        {b.delivery && <p>{t.delivery}: {delivery(b.delivery)}</p>}
      </div>
      <div className="split">
        <section className="elevation" aria-labelledby="floors">
          <h2 id="floors">{t.floors}</h2>
          {!drawing && b.floorDrawings.length > 0 && <p className="muted">{t.floorPick}</p>}
          <div className="storeys">
            <button className="all" aria-pressed={floor === null} onClick={() => set('floor', null)}>{t.allFloors}</button>
            {[...b.floors].reverse().map((f) => {
              const onFloor = b.units.filter((u) => u.floor === f)
              const free = onFloor.filter((u) => u.status === 'available').length
              return (
                <button key={f} aria-pressed={floor === f} onClick={() => {
                  clicked.current = true
                  set('floor', String(f))
                }}>
                  <span className="storey-name">{floorName(f)}</span>
                  <span className="windows" aria-hidden="true">{onFloor.map((u) => <i key={u.number} className={u.status} />)}</span>
                  <span className="muted small">{free > 0 ? `${free} ${t.available}` : t.noneAvailable}</span>
                </button>
              )
            })}
          </div>
          <p className="key" aria-hidden="true">
            {(['available', 'reserved', 'sold'] as const).map((s) => <span key={s}><i className={s} />{t[s]}</span>)}
          </p>
        </section>

        <section aria-labelledby="units" ref={list}>
          {drawing && (
            <div className="floor-map">
              <h2>{floorName(drawing.floor)}</h2>
              <FloorMap key={drawing.floor} drawing={drawing} units={b.units} linkTo={(n) => `/p/${slug}/${b.code}/${n}${query}`} fits={(n) => units.some((u) => u.number === n)} />
              <p className="key" aria-hidden="true">{(['available', 'reserved', 'sold'] as const).map((s) => <span key={s}><i className={s} />{t[s]}</span>)}</p>
              <p className="muted small">{t.floorTap}</p>
            </div>
          )}
          <h2 id="units">{t.units} <span className="muted">({units.length})</span></h2>
          <Filters units={b.units} plans={b.plans} currency={b.currency} search={search} set={set}>
            <label className="check">
              <input type="checkbox" checked={onlyAvailable} onChange={(e) => set('available', e.target.checked ? '1' : null)} />
              {t.onlyAvailable}
            </label>
          </Filters>
          {units.length === 0 ? (
            <p>{t.noMatches} <button className="link" onClick={() => setParams({}, { replace: true })}>{t.clearFilters}</button></p>
          ) : (
            <ul className="units">
              {units.map((u) => (
                <li key={u.number}>
                  <Link to={`/p/${slug}/${b.code}/${u.number}${query}`} className={u.status}>
                    <strong>{t.unit} {u.number}</strong>
                    <StatusTag status={u.status} />
                    <span>{text(u.type)}{u.floor !== null && ` · ${floorName(u.floor)}`}</span>
                    <span>{number(u.area)} {t.sqm}</span>
                    {u.status === 'available' && <b>{u.price === null ? t.priceOnRequest : money(u.price, b.currency)}</b>}
                    {u.offer && <OfferLine offer={u.offer} currency={b.currency} />}
                  </Link>
                  <SaveButton slug={slug} building={b.code} number={u.number} name={`${t.unit} ${u.number}`} />
                </li>
              ))}
            </ul>
          )}
        </section>
      </div>
      {b.photos.length > 0 && <Photos photos={b.photos} name={text(b.name)} title={t.photos} />}
      {b.progress.length > 0 && <Photos photos={b.progress} name={text(b.name)} title={t.progress} about={<p className="muted">{t.progressAt}: {date(b.progress[0].takenOn!)}</p>} />}
    </Layout>
  )
}
