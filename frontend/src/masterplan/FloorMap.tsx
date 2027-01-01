import { useRef, type CSSProperties, type MouseEvent, type PointerEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { TransformComponent, TransformWrapper } from 'react-zoom-pan-pinch'
import type { FloorDrawing, Unit } from '../api/types.ts'
import { useLanguage } from '../i18n/language.ts'
import { labelPoint, labelSize } from './outline.ts'

type MapUnit = Pick<Unit, 'number' | 'status'>
type Props = {
  drawing: FloorDrawing; units: MapUnit[]; linkTo: (number: string) => string
  /** Units that don't fit the buyer's choices are shown pale. */
  fits?: (number: string) => boolean
}

/** A floor's drawing with one link per unit. The status comes from the data, never from the drawing. */
export function FloorMap({ drawing, units, linkTo, fits }: Props) {
  const { t, floorName } = useLanguage()
  const navigate = useNavigate()
  const pressedAt = useRef({ x: 0, y: 0 })
  const { width, height } = drawing
  const open = (e: MouseEvent, to: string) => {
    if (e.ctrlKey || e.metaKey || e.shiftKey) return // Let the browser open a new tab.
    e.preventDefault()
    // Keyboard activation has no pointer position; a moved pointer means the drawing was dragged.
    if (e.detail > 0 && Math.hypot(e.clientX - pressedAt.current.x, e.clientY - pressedAt.current.y) > 6) return
    navigate(to)
  }
  return (
    <div className="map floor" dir="ltr" onPointerDownCapture={(e: PointerEvent) => (pressedAt.current = { x: e.clientX, y: e.clientY })}>
      <TransformWrapper maxScale={6} centerOnInit wheel={{ activationKeys: (keys) => keys.includes('Control') || keys.includes('Meta') }} doubleClick={{ disabled: true }}>
        {({ zoomIn, zoomOut, resetTransform }) => (
          <>
            <TransformComponent wrapperClass="map-view" contentClass="map-content">
              <div className="map-sheet" style={{ aspectRatio: `${width} / ${height}`, '--ratio': width / height } as CSSProperties}>
                <img src={drawing.imageUrl} alt="" draggable={false} />
                <svg viewBox={`0 0 ${width} ${height}`} role="group" aria-label={floorName(drawing.floor)}>
                  {drawing.shapes.map((s) => {
                    const u = units.find((x) => x.number === s.unitNumber)
                    if (!u) return null
                    const c = labelPoint(s.points, width / height)
                    const to = linkTo(u.number)
                    return (
                      <a key={u.number} href={to} onClick={(e) => open(e, to)} aria-label={`${t.unit} ${u.number}, ${t[u.status]}`} className={`${u.status}${fits?.(u.number) === false ? ' pale' : ''}`}>
                        <polygon points={s.points.map((p) => `${p.x * width},${p.y * height}`).join(' ')} style={{ strokeWidth: width / 320 }} />
                        <text x={c.x * width} y={c.y * height} fontSize={width * Math.min(1 / 26, labelSize(s.points, u.number))} style={{ strokeWidth: width / 160 }}>{u.number}</text>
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
