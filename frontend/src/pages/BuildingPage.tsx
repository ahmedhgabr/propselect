import { useEffect, useRef } from 'react'
import { Link, Navigate, useParams, useSearchParams } from 'react-router-dom'
import { useProjectData } from '../api/client.ts'
import type { BuildingView, ProjectView, Unit } from '../api/types.ts'
import { Layout } from '../components/Layout.tsx'
import { PageStatus } from '../components/Status.tsx'
import { StatusTag } from '../components/StatusTag.tsx'
import { useLanguage } from '../i18n/language.ts'
import { FloorMap } from '../masterplan/FloorMap.tsx'

const priceStep = 100_000

export function BuildingPage() {
  const { slug = '', building = '' } = useParams()
  const { t, text, money, number, floorName } = useLanguage()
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

  // A villa is a single home with nothing to choose between.
  if (b.floors.length === 0 && b.units.length === 1) return <Navigate to={`/p/${slug}/${b.code}/${b.units[0].number}`} replace />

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
  const beds = params.get('beds')
  const max = params.get('max')
  const onlyAvailable = params.get('available') === '1'
  const prices = b.units.flatMap((u) => (u.price === null ? [] : [u.price]))
  const low = Math.ceil(Math.min(...prices) / priceStep) * priceStep
  const high = Math.ceil(Math.max(...prices) / priceStep) * priceStep
  const bedroomChoices = [...new Set(b.units.map((u) => u.bedrooms))].sort((x, y) => x - y)

  const matches = (u: Unit) =>
    (floor === null || u.floor === floor) &&
    (beds === null || u.bedrooms === Number(beds)) &&
    (max === null || (u.price !== null && u.price <= Number(max))) &&
    (!onlyAvailable || u.status === 'available')
  const units = b.units.filter(matches)

  return (
    <Layout title={text(b.name)} developer={project.data.developer} crumbs={[{ label: text(project.data.name), to: `/p/${slug}` }, ...(b.zone && zone ? [{ label: text(b.zone), to: `/p/${slug}?zone=${encodeURIComponent(zone)}` }] : [])]}>
      <div className="intro">
        <h1>{text(b.name)}</h1>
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
              <FloorMap key={drawing.floor} drawing={drawing} units={b.units} linkTo={(n) => `/p/${slug}/${b.code}/${n}`} fits={(n) => units.some((u) => u.number === n)} />
              <p className="key" aria-hidden="true">{(['available', 'reserved', 'sold'] as const).map((s) => <span key={s}><i className={s} />{t[s]}</span>)}</p>
              <p className="muted small">{t.floorTap}</p>
            </div>
          )}
          <h2 id="units">{t.units} <span className="muted">({units.length})</span></h2>
          <div className="filters">
            <label>
              {t.bedrooms}
              <select value={beds ?? ''} onChange={(e) => set('beds', e.target.value || null)}>
                <option value="">{t.any}</option>
                {bedroomChoices.map((n) => <option key={n} value={n}>{n}</option>)}
              </select>
            </label>
            {prices.length > 0 && high > low && (
              <label className="grow">
                <span>{t.maxPrice}: <b>{max === null ? t.any : money(Number(max), b.currency)}</b></span>
                <input type="range" min={low} max={high} step={priceStep} value={max ?? high}
                  onChange={(e) => set('max', Number(e.target.value) >= high ? null : e.target.value)} />
              </label>
            )}
            <label className="check">
              <input type="checkbox" checked={onlyAvailable} onChange={(e) => set('available', e.target.checked ? '1' : null)} />
              {t.onlyAvailable}
            </label>
          </div>
          {units.length === 0 ? (
            <p>{t.noMatches} <button className="link" onClick={() => setParams({}, { replace: true })}>{t.clearFilters}</button></p>
          ) : (
            <ul className="units">
              {units.map((u) => (
                <li key={u.number}>
                  <Link to={`/p/${slug}/${b.code}/${u.number}`} className={u.status}>
                    <strong>{t.unit} {u.number}</strong>
                    <StatusTag status={u.status} />
                    <span>{text(u.type)}{u.floor !== null && ` · ${floorName(u.floor)}`}</span>
                    <span>{number(u.area)} {t.sqm}</span>
                    {u.status === 'available' && <b>{u.price === null ? t.priceOnRequest : money(u.price, b.currency)}</b>}
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </section>
      </div>
    </Layout>
  )
}
