import { useRef, type CSSProperties, type MouseEvent, type PointerEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { TransformComponent, TransformWrapper } from 'react-zoom-pan-pinch'
import type { Building, Masterplan } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'
import { labelPoint, labelSize, widthOf } from './outline.ts'

type Props = { plan: Masterplan; buildings: Building[]; linkTo: (code: string) => string; highlighted: string | null }

/** The drawing with one link per building. Availability comes from the data, never from the drawing. */
export function MasterplanMap({ plan, buildings, linkTo, highlighted }: Props) {
  const { t, text } = useLanguage()
  const navigate = useNavigate()
  const pressedAt = useRef({ x: 0, y: 0 })
  const byCode = new Map(buildings.map((b) => [b.code, b]))

  // Round labels would hide small buildings, so a plan with mostly small ones has the codes written on them instead.
  const small = plan.shapes.filter((s) => widthOf(s.points) < 1 / 20).length > plan.shapes.length / 2

  const open = (e: MouseEvent, to: string) => {
    if (e.ctrlKey || e.metaKey || e.shiftKey) return // Let the browser open a new tab.
    e.preventDefault()
    // Keyboard activation has no pointer position; a moved pointer means the plan was dragged.
    const moved = e.detail > 0 && Math.hypot(e.clientX - pressedAt.current.x, e.clientY - pressedAt.current.y) > 6
    if (!moved) navigate(to)
  }

  return (
    <div className="map" dir="ltr" onPointerDownCapture={(e: PointerEvent) => (pressedAt.current = { x: e.clientX, y: e.clientY })}>
      <TransformWrapper maxScale={small ? 12 : 5} centerOnInit wheel={{ activationKeys: (keys) => keys.includes('Control') || keys.includes('Meta') }} doubleClick={{ disabled: true }}>
        {({ zoomIn, zoomOut, resetTransform }) => (
          <>
            <TransformComponent wrapperClass="map-view" contentClass="map-content">
              <div className="map-sheet" style={{ aspectRatio: `${plan.width} / ${plan.height}`, '--ratio': plan.width / plan.height } as CSSProperties}>
                <img src={plan.imageUrl} alt="" draggable={false} />
                <svg viewBox={`0 0 ${plan.width} ${plan.height}`} role="group" aria-label={t.masterplan}>
                  {plan.shapes.map((shape) => {
                    const b = byCode.get(shape.buildingCode)
                    if (!b) return null
                    const points = shape.points.map((p) => [p.x * plan.width, p.y * plan.height])
                    const c = labelPoint(shape.points, plan.width / plan.height)
                    const [cx, cy] = [c.x * plan.width, c.y * plan.height]
                    const count = b.availableUnits > 0 ? `${b.availableUnits} ${t.available}` : t.noneAvailable
                    const to = linkTo(b.code)
                    return (
                      <a
                        key={b.code}
                        href={to}
                        onClick={(e) => open(e, to)}
                        aria-label={`${text(b.name)}, ${count}`}
                        className={`${b.availableUnits > 0 ? 'open' : 'full'}${highlighted === b.code ? ' on' : ''}${small ? ' small' : ''}`}
                      >
                        <polygon points={points.map((p) => p.join(',')).join(' ')} />
                        {!small && <circle cx={cx} cy={cy} r={plan.width / 42} />}
                        <text x={cx} y={cy} fontSize={small ? plan.width * Math.min(1 / 45, labelSize(shape.points, b.code)) : plan.width / 45}>{b.code}</text>
                      </a>
                    )
                  })}
                </svg>
              </div>
            </TransformComponent>
            <div className="map-tools">
              <button onClick={() => zoomIn()} aria-label={t.zoomIn} title={t.zoomIn}>+</button>
              <button onClick={() => zoomOut()} aria-label={t.zoomOut} title={t.zoomOut}>−</button>
              <button onClick={() => resetTransform()} aria-label={t.zoomReset} title={t.zoomReset}>⤢</button>
            </div>
          </>
        )}
      </TransformWrapper>
    </div>
  )
}
