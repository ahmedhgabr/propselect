import { useEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type MouseEvent, type PointerEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { TransformComponent, TransformWrapper, type ReactZoomPanPinchRef } from 'react-zoom-pan-pinch'
import type { Building, Masterplan, Spot, Text } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'
import { allBorders, largest, sortZones } from './borders.ts'
import { labelPoint, labelSize, widthOf } from './outline.ts'

type Props = {
  plan: Masterplan; buildings: Building[]; linkTo: (code: string) => string; highlighted: string | null
  /** What the project calls its zones, or null if it has none. */
  zoneWord: Text | null
  /** The zone that fills the map, or null for the whole plan. */
  zone: string | null
  openZone: (zone: string | null) => void
  /** How many units fit the buyer's search, by building, or null without a search. Buildings that are missing have none. */
  matches?: Map<string, number> | null
  /** Places that pictures were taken from. */
  spots?: Spot[]
  openSpot?: (spot: Spot) => void
}

/** A camera, and a cone for the way it looks. Keeps its size on the screen as the plan grows. */
export function SpotMark({ r, direction }: { r: number; direction: number | null }) {
  return (
    <g style={{ transform: 'scale(var(--shrink, 1))' }}>
      <circle className="reach" r={r * 1.7} />
      {direction !== null && <path className="cone" d={`M0 0 L${-r * 1.3} ${-r * 2.6} A${r * 2.9} ${r * 2.9} 0 0 1 ${r * 1.3} ${-r * 2.6} Z`} transform={`rotate(${direction})`} />}
      <circle className="lens" r={r} />
      <path className="camera" d="M-5.5-3h2.6l1.2-1.8h3.4L2.9-3h2.6v7.2h-11z M2.1.5a2.1 2.1 0 1 1-4.2 0a2.1 2.1 0 1 1 4.2 0z" fillRule="evenodd" transform={`scale(${r / 9})`} />
    </g>
  )
}

/** The drawing with one link per building. Availability comes from the data, never from the drawing. */
export function MasterplanMap({ plan, buildings, linkTo, highlighted, zoneWord, zone, openZone, matches, spots, openSpot }: Props) {
  const { t, text, lang } = useLanguage()
  const navigate = useNavigate()
  const pressedAt = useRef({ x: 0, y: 0 })
  const byCode = useMemo(() => new Map(buildings.map((b) => [b.code, b])), [buildings])
  const ratio = plan.width / plan.height
  const map = useRef<ReactZoomPanPinchRef>(null)
  const sheet = useRef<HTMLDivElement>(null)
  const [ready, setReady] = useState(false)
  const shown = useRef<string | null>(null)
  const borders = useMemo(() => {
    const zones = zoneWord ? sortZones(buildings.map((b) => b.zone)) : []
    if (!zones.length) return []
    const placed = plan.shapes.flatMap((s) => (byCode.has(s.buildingCode) ? [{ zone: byCode.get(s.buildingCode)!.zone, points: s.points }] : []))
    return allBorders(zones, placed, Object.fromEntries(plan.borders.map((b) => [b.zone, b.points])), ratio)
  }, [zoneWord, buildings, byCode, plan, ratio])

  const zoneName = (name: string) => `${text(zoneWord!)} ${name}`
  const matchText = (count: number) => (count > 0 ? `${t.matches}: ${count}` : t.noMatch)
  const zoneMatches = (name: string) => buildings.reduce((sum, b) => sum + (b.zone === name ? (matches?.get(b.code) ?? 0) : 0), 0)

  // Round labels would hide small buildings, so a plan with mostly small ones has the codes written on them instead.
  const small = plan.shapes.filter((s) => widthOf(s.points) < 1 / 20).length > plan.shapes.length / 2
  const maxScale = small ? 12 : 5

  const show = (name: string | null) => {
    const view = map.current
    if (!view || !sheet.current) return
    const { wrapperComponent: outer, contentComponent: inner } = view.instance
    const time = matchMedia('(prefers-reduced-motion: reduce)').matches ? 0 : 350
    const points = borders.find((b) => b.zone === name)?.parts.flat()
    shown.current = points ? name : null
    if (!points || !outer || !inner) return void view.resetTransform(time)
    const now = view.state.scale
    const [all, own] = [inner.getBoundingClientRect(), sheet.current.getBoundingClientRect()]
    const at = { x: (own.left - all.left) / now, y: (own.top - all.top) / now, w: own.width / now, h: own.height / now }
    const [xs, ys] = [points.map((p) => at.x + p.x * at.w), points.map((p) => at.y + p.y * at.h)]
    const [left, right, top, bottom] = [Math.min(...xs), Math.max(...xs), Math.min(...ys), Math.max(...ys)]
    const [w, h] = [outer.clientWidth, outer.clientHeight]
    const scale = Math.max(1, Math.min(maxScale, (0.9 * w) / (right - left), (0.9 * h) / (bottom - top)))
    // Keeps the plan's edge at the map's edge, so nothing jumps when the plan is moved afterwards.
    const place = (middle: number, room: number, size: number) => (size * scale <= room ? (room - size * scale) / 2 : Math.min(0, Math.max(room - size * scale, room / 2 - middle * scale)))
    void view.setTransform(place((left + right) / 2, w, all.width / now), place((top + bottom) / 2, h, all.height / now), scale, time)
  }
  useEffect(() => {
    if (!ready || shown.current === zone) return
    show(zone)
    // On a phone the list is below the map.
    if (zone !== null) map.current?.instance.wrapperComponent?.scrollIntoView({ block: 'nearest' })
  })
  const chooseZone = (name: string) => (name === zone ? show(name) : openZone(name))
  const wasDragged = (e: MouseEvent) => e.detail > 0 && Math.hypot(e.clientX - pressedAt.current.x, e.clientY - pressedAt.current.y) > 6

  const open = (e: MouseEvent, to: string, b: Building) => {
    if (e.ctrlKey || e.metaKey || e.shiftKey) return // Let the browser open a new tab.
    e.preventDefault()
    // Keyboard activation has no pointer position; a moved pointer means the plan was dragged.
    if (wasDragged(e)) return
    // Small buildings are hard to hit on the whole plan, so the first click only brings them closer.
    if (small && e.detail > 0 && zone === null && borders.some((d) => d.zone === b.zone) && (map.current?.state.scale ?? 1) < 2.5) return openZone(b.zone)
    navigate(to)
  }

  return (
    <div className="map" dir="ltr" onPointerDownCapture={(e: PointerEvent) => (pressedAt.current = { x: e.clientX, y: e.clientY })}>
      <TransformWrapper ref={map} onInit={() => setReady(true)} maxScale={maxScale} centerOnInit onTransform={(_, now) => sheet.current?.style.setProperty('--shrink', String(1 / now.scale))} wheel={{ activationKeys: (keys) => keys.includes('Control') || keys.includes('Meta') }} doubleClick={{ disabled: true }}>
        {({ zoomIn, zoomOut }) => (
          <>
            <TransformComponent wrapperClass="map-view" contentClass="map-content">
              <div ref={sheet} className="map-sheet" style={{ aspectRatio: `${plan.width} / ${plan.height}`, '--ratio': plan.width / plan.height } as CSSProperties}>
                <img src={plan.imageUrl} alt="" draggable={false} />
                <svg viewBox={`0 0 ${plan.width} ${plan.height}`} role="group" aria-label={t.masterplan}>
                  {borders.map((d) => (
                    <g key={d.zone} className={d.zone === zone ? 'border on' : 'border'} role="button" tabIndex={0} aria-label={matches ? `${zoneName(d.zone)}, ${matchText(zoneMatches(d.zone))}` : zoneName(d.zone)} aria-pressed={d.zone === zone}
                      onClick={(e) => !wasDragged(e) && chooseZone(d.zone)}
                      onKeyDown={(e: KeyboardEvent) => {
                        if (e.key !== 'Enter' && e.key !== ' ') return
                        e.preventDefault()
                        chooseZone(d.zone)
                      }}>
                      {d.parts.map((p, i) => <polygon key={i} style={{ strokeWidth: `calc(${plan.width / 450}px * var(--shrink, 1))` }} points={p.map((q) => `${q.x * plan.width},${q.y * plan.height}`).join(' ')} />)}
                    </g>
                  ))}
                  {plan.shapes.map((shape) => {
                    const b = byCode.get(shape.buildingCode)
                    if (!b) return null
                    const points = shape.points.map((p) => [p.x * plan.width, p.y * plan.height])
                    const c = labelPoint(shape.points, ratio)
                    const [cx, cy] = [c.x * plan.width, c.y * plan.height]
                    const found = matches?.get(b.code) ?? 0
                    const count = matches ? matchText(found) : b.availableUnits > 0 ? `${b.availableUnits} ${t.available}` : t.noneAvailable
                    const to = linkTo(b.code)
                    return (
                      <a
                        key={b.code}
                        href={to}
                        onClick={(e) => open(e, to, b)}
                        aria-label={`${text(b.name)}, ${count}`}
                        className={`${b.availableUnits > 0 ? 'open' : 'full'}${matches && !found ? ' faded' : ''}${highlighted === b.code ? ' on' : ''}${small ? ' small' : ''}`}
                      >
                        <polygon points={points.map((p) => p.join(',')).join(' ')} />
                        {!small && <circle cx={cx} cy={cy} r={plan.width / 42} />}
                        <text x={cx} y={cy} fontSize={small ? plan.width * Math.min(1 / 45, labelSize(shape.points, b.code)) : plan.width / 45}>{b.code}</text>
                        {!small && found > 0 && (
                          <g className="found" transform={`translate(${cx + plan.width / 48} ${cy - plan.width / 48})`}>
                            <circle r={plan.width / 75} />
                            <text fontSize={plan.width / 60}>{found}</text>
                          </g>
                        )}
                      </a>
                    )
                  })}
                  {borders.filter((d) => d.zone !== zone).map((d) => {
                    const c = labelPoint(largest(d.parts), ratio)
                    return <text key={d.zone} className="zone-label" aria-hidden="true" direction={lang === 'ar' ? 'rtl' : 'ltr'} x={c.x * plan.width} y={c.y * plan.height} style={{ fontSize: `calc(${plan.width / 36}px * var(--shrink, 1))`, strokeWidth: `calc(${plan.width / 160}px * var(--shrink, 1))` }}
                      onClick={(e) => !wasDragged(e) && chooseZone(d.zone)}>{zoneName(d.zone)}{matches && ` (${zoneMatches(d.zone)})`}</text>
                  })}
                  {spots?.map((s, i) => {
                    if (s.x === null || s.y === null) return null
                    const r = plan.width / 55
                    return (
                      <g key={i} className="spot" role="button" tabIndex={0} aria-label={t.spotOnMap(text(s.name))} transform={`translate(${s.x * plan.width} ${s.y * plan.height})`}
                        onClick={(e) => !wasDragged(e) && openSpot?.(s)}
                        onKeyDown={(e: KeyboardEvent) => {
                          if (e.key !== 'Enter' && e.key !== ' ') return
                          e.preventDefault()
                          openSpot?.(s)
                        }}>
                        <SpotMark r={r} direction={s.direction} />
                      </g>
                    )
                  })}
                </svg>
              </div>
            </TransformComponent>
            {zone !== null && <button className="map-back" dir="auto" onClick={() => openZone(null)}>{t.wholePlan}</button>}
            <div className="map-tools">
              <button onClick={() => zoomIn()} aria-label={t.zoomIn} title={t.zoomIn}>+</button>
              <button onClick={() => zoomOut()} aria-label={t.zoomOut} title={t.zoomOut}>−</button>
              <button onClick={() => (zone === null ? show(null) : openZone(null))} aria-label={t.zoomReset} title={t.zoomReset}>⤢</button>
            </div>
          </>
        )}
      </TransformWrapper>
    </div>
  )
}
