import { useEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode } from 'react'
import { TransformComponent, TransformWrapper } from 'react-zoom-pan-pinch'
import type { Text } from '../api/types.ts'
import { allBorders, largest, sortZones } from '../masterplan/borders.ts'
import { area, contains, labelPoint, labelSize, outlinesAt, simplify, type Point } from '../masterplan/outline.ts'
import { loadPicture, outlinesIn, type Picture } from '../masterplan/picture.ts'
import { fits, flip, moveBy, moveTo, turn } from '../masterplan/reshape.ts'
import type { Result } from './api.ts'
import { Dialog, Form, type Values } from './Form.tsx'
import { useAdmin, usePlanWords } from './messages.ts'
import { NewBuilding } from './NewBuilding.tsx'
import type { BuildingItem } from './types.ts'
import { round, type Marks, type Shapes } from './useAutosave.ts'

const rounded = (outline: Point[]) => outline.map((p) => ({ x: round(p.x), y: round(p.y) }))

type Place = Pick<BuildingItem, 'id' | 'code' | 'name' | 'zone'>
/** Only a masterplan has new buildings and zones. */
type ForBuildings = {
  units?: false; buildings: BuildingItem[]
  create: (values: Values) => Promise<Result<BuildingItem>>
  /** What the project calls its zones, or null if it has none. */
  zoneWord: Text | null
  assign: (buildingIds: string[], zone: string | null) => Promise<Result<unknown>>
  rename: (from: string, to: Values[string]) => Promise<Result<{ zone: string }>>
}
/** On the drawing of a floor, the places to mark are its units. */
type ForUnits = { units: true; buildings: Place[]; zoneWord: null; create?: undefined; assign?: undefined; rename?: undefined }
type Props = (ForBuildings | ForUnits) & {
  plan: { isSvg: boolean; width: number; height: number }; fileUrl: string; marks: Marks; change: (next: Marks) => void; locked: boolean; status: ReactNode; live: boolean
}

export function PlanEditor(props: Props) {
  const { plan, fileUrl, marks, change, locked, status, live, zoneWord, units } = props
  const buildings: Place[] = props.buildings
  const { shapes, borders } = marks
  const { t, text, number } = useAdmin()
  const a = usePlanWords(units)
  const [selected, setSelected] = useState<string | null>(() => buildings.find((b) => !shapes[b.id])?.id ?? null)
  const [tool, setTool] = useState<'pick' | 'draw' | 'copy'>('pick')
  /** Every shape that is marked now becomes a new building. */
  const [making, setMaking] = useState(!units && buildings.length === 0)
  /** The shape of a new building while its details are asked for. */
  const [fresh, setFresh] = useState<{ outline: Point[]; options: Point[][]; adjust: boolean } | null>(null)
  const [corners, setCorners] = useState<Point[]>([])
  const [hover, setHover] = useState<Point[] | null>(null)
  const [moving, setMoving] = useState<Point[] | null>(null)
  const [picked, setPicked] = useState<{ building: Place; options: Point[][]; index: number } | null>(null)
  /** The building whose shape is copied, and how the copy is turned. Follows later changes to that shape. */
  const [copied, setCopied] = useState<{ id: string; degrees: number; flipped: boolean } | null>(null)
  const [notice, setNotice] = useState('')
  const [past, setPast] = useState<Marks[]>([])
  const [zone, setZone] = useState<string | null>(null)
  /** Whether dragging draws a loop around buildings instead of moving the plan. */
  const [looping, setLooping] = useState(false)
  const [loop, setLoop] = useState<Point[] | null>(null)
  /** The buildings inside the last loop, while their zone is asked for. */
  const [caught, setCaught] = useState<Place[] | null>(null)
  const [renaming, setRenaming] = useState(false)
  const [unit, setUnit] = useState(2) // Drawing units per screen pixel, so handles stay the same size at any zoom.
  const svg = useRef<SVGSVGElement>(null)
  const frame = useRef<HTMLIFrameElement>(null)
  const pressedAt = useRef({ x: 0, y: 0 })
  const grabbedAt = useRef<Point>({ x: 0, y: 0 })
  const picture = useRef<Picture | 'unreadable' | null>(null)

  const measure = () => {
    const width = svg.current?.getBoundingClientRect().width
    if (width) setUnit(plan.width / width)
  }
  useEffect(() => {
    const observer = new ResizeObserver(measure)
    if (svg.current) observer.observe(svg.current)
    return () => observer.disconnect()
  })

  useEffect(() => {
    let current = true
    picture.current = null
    loadPicture(fileUrl, plan.isSvg, plan.width / plan.height).catch(() => 'unreadable' as const).then((result) => {
      if (current) picture.current = result
    })
    return () => {
      current = false
    }
  }, [fileUrl, plan.isSvg, plan.width, plan.height])

  const building = making ? undefined : buildings.find((b) => b.id === selected)
  const placed = building && shapes[building.id]
  const adding = (making || (!!building && !placed)) && !locked
  const ratio = plan.width / plan.height
  const zones = useMemo(() => (zoneWord ? sortZones(buildings.map((b) => b.zone)) : []), [zoneWord, buildings])
  const drawn = useMemo(() => allBorders(zones, zones.length ? buildings.flatMap((b) => (shapes[b.id] ? [{ zone: b.zone, points: shapes[b.id] }] : [])) : [], borders, ratio), [zones, buildings, shapes, borders, ratio])
  const border = zone !== null && zones.includes(zone) ? borders[zone] : undefined
  const automatic = zone !== null && !border && drawn.find((d) => d.zone === zone)
  /** What the corners belong to: the chosen building, or the adjusted border of the chosen zone. */
  const target = placed || border
  const points = moving ?? target
  const original = copied && shapes[copied.id]
  const copyFrom = original && buildings.find((b) => b.id === copied.id)
  const copy = original && turn(copied.flipped ? flip(original) : original, copied.degrees, ratio)
  // Without its original there is nothing to copy, so go back to the usual way.
  const using = tool === 'copy' && !copy ? 'pick' : tool
  const copyAt = (at: Point) => {
    const next = copy && moveTo(copy, at)
    return next && fits(next) ? next : null
  }

  const update = (next: Partial<Marks>) => {
    setPast((p) => [...p.slice(-49), marks])
    change({ ...marks, ...next })
  }
  const updateShapes = (next: Shapes) => update({ shapes: next })
  const choose = (id: string | null) => {
    setMaking(false)
    setSelected(id)
    setZone(null)
    setLooping(false)
    setCorners([])
    setHover(null)
    setNotice('')
    setPicked(null)
  }
  /** @param adjust Stay on this building afterwards, because its shape is only a start. */
  const place = (outline: Point[], options: Point[][] = [], adjust = false) => {
    if (area(outline) < 0.00002) return setNotice(a.planTooSmall)
    if (making) return setFresh({ outline: rounded(outline), options, adjust })
    if (!building) return
    const next = { ...shapes, [building.id]: rounded(outline) }
    updateShapes(next)
    if (using !== 'copy') setCopied({ id: building.id, degrees: 0, flipped: false })
    // Go on to the next building that is not on the plan, so many can be placed in a row.
    const from = buildings.indexOf(building)
    choose(adjust ? building.id : ([...buildings.slice(from + 1), ...buildings.slice(0, from)].find((b) => !next[b.id])?.id ?? building.id))
    if (options.length > 1) setPicked({ building, options, index: 0 })
  }
  const startNew = () => {
    choose(null)
    setMaking(true)
  }
  const created = (made: Place) => {
    if (!fresh) return
    updateShapes({ ...shapes, [made.id]: fresh.outline })
    if (using !== 'copy') setCopied({ id: made.id, degrees: 0, flipped: false })
    // Ready for the next building, unless this shape still has to be adjusted.
    if (fresh.adjust) choose(made.id)
    else startNew()
    if (fresh.options.length > 1) setPicked({ building: made, options: fresh.options, index: 0 })
    setFresh(null)
  }
  const tryAnother = () => {
    if (!picked) return
    const index = (picked.index + 1) % picked.options.length
    updateShapes({ ...shapes, [picked.building.id]: rounded(picked.options[index]) })
    setPicked({ ...picked, index })
  }
  const undo = () => {
    setPicked(null)
    if (corners.length) return setCorners(corners.slice(0, -1))
    const before = past[past.length - 1]
    if (!before) return
    setPast(past.slice(0, -1))
    change(before)
    // The new building stays in the list without its shape, so the next click should mark it and not make another.
    const lost = making && buildings.find((b) => shapes[b.id] && !before.shapes[b.id])
    if (lost) choose(lost.id)
  }

  const chooseZone = (name: string) => {
    choose(null)
    setZone(name)
  }
  const startLoop = () => {
    choose(null)
    setLooping(true)
  }
  const loopDrag = {
    onPointerDown: (e: PointerEvent<SVGSVGElement>) => {
      if (!looping || locked || e.button !== 0) return
      if (!e.isPrimary) return setLoop(null) // Two fingers zoom.
      e.currentTarget.setPointerCapture(e.pointerId)
      setNotice('')
      setLoop([position(e)])
    },
    onPointerMove: (e: PointerEvent) => {
      if (!loop) return look(e)
      const at = position(e)
      const last = loop[loop.length - 1]
      if (Math.hypot(at.x - last.x, (at.y - last.y) / ratio) > 0.002) setLoop([...loop, at])
    },
    onPointerUp: () => {
      if (!loop) return
      const inside = loop.length < 3 ? [] : buildings.filter((b) => shapes[b.id] && contains(loop, labelPoint(shapes[b.id], ratio)))
      if (inside.length) return setCaught(inside) // The loop stays in view until the zone is saved.
      setLoop(null)
      setNotice(a.planLoopEmpty)
    },
    onPointerCancel: () => setLoop(null),
  }
  const endLoop = () => {
    setCaught(null)
    setLoop(null)
  }
  const adjust = () => {
    if (zone === null || !automatic) return
    // Fewer corners than the automatic border has, so they can be moved by hand.
    const whole = largest(automatic.parts)
    const start = simplify(whole, 0.004) ?? whole
    update({ borders: { ...borders, [zone]: rounded(start) } })
  }
  const renamed = (from: string, to: string) => {
    const move = (m: Marks): Marks => ({ ...m, borders: Object.fromEntries(Object.entries(m.borders).map(([name, p]) => [name === from ? to : name, p])) })
    setPast(past.map(move))
    if (borders[from]) change(move(marks))
    setRenaming(false)
    setZone(to)
  }

  const position = (e: { clientX: number; clientY: number }): Point => {
    const box = svg.current!.getBoundingClientRect()
    return { x: round((e.clientX - box.left) / box.width), y: round((e.clientY - box.top) / box.height) }
  }
  const startCopy = () => {
    if (!building) return
    const from = buildings.indexOf(building)
    const next = [...buildings.slice(from + 1), ...buildings.slice(0, from)].find((b) => !shapes[b.id])
    if (!next) return
    setCopied({ id: building.id, degrees: 0, flipped: false })
    setTool('copy')
    choose(next.id)
  }
  /** Turns the copy before it is placed, or the shape that is already on the plan. */
  const reshape = (degrees: number, mirror = false) => {
    setNotice('')
    setHover(null)
    if (adding) return copied && setCopied(mirror ? { ...copied, flipped: !copied.flipped, degrees: -copied.degrees } : { ...copied, degrees: copied.degrees + degrees })
    if (!placed) return
    const next = moveBy(mirror ? flip(placed) : turn(placed, degrees, ratio), 0, 0)
    if (!fits(next)) return setNotice(a.planNoRoom)
    saveCorners(rounded(next))
  }
  const find = (at: Point) => (frame.current ? outlinesAt(frame.current, at) : [])
  const click = (e: MouseEvent) => {
    if (Math.hypot(e.clientX - pressedAt.current.x, e.clientY - pressedAt.current.y) > 6) return // The plan was dragged.
    if (!adding) return
    const at = position(e)
    setNotice('')
    if (using === 'draw') return setCorners([...corners, at])
    // Otherwise the building that is next in line would get the same place as this one.
    const marked = buildings.find((b) => shapes[b.id] && contains(shapes[b.id], at))
    if (marked) return setNotice(a.planTaken(marked.code))
    if (using === 'copy') {
      const next = copyAt(at)
      return next ? place(next) : setNotice(a.planNoRoom)
    }
    let options = find(at)
    if (!options.length) {
      // No outline in the file here, so look for one in the colours.
      if (!picture.current) return setNotice(a.planLoading)
      if (picture.current !== 'unreadable') options = outlinesIn(picture.current, at)
      // Colours also match lawns, legends and small location maps. The buildings marked so far show what is too large.
      const sizes = Object.values(shapes).map(area)
      if (sizes.length >= 3) options = options.filter((o) => area(o) <= 4 * Math.max(...sizes))
    }
    if (!options.length) return setNotice(a.planNothingHere)
    place(options[0], options)
  }
  const look = (e: PointerEvent) => {
    if (!adding || using === 'draw' || e.pointerType !== 'mouse' || e.buttons) return
    setHover(using === 'copy' ? copyAt(position(e)) : (find(position(e))[0] ?? null))
  }

  const saveCorners = (next: Point[]) => {
    if (building) updateShapes({ ...shapes, [building.id]: next })
    else if (zone !== null) update({ borders: { ...borders, [zone]: next } })
  }
  const handleKey = (e: KeyboardEvent, i: number) => {
    if (!target || locked) return
    const step = e.shiftKey ? 0.02 : 0.0025
    const by = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] }[e.key]
    if (by) saveCorners(target.map((p, n) => (n === i ? { x: round(p.x + by[0]), y: round(p.y + by[1]) } : p)))
    else if ((e.key === 'Delete' || e.key === 'Backspace') && target.length > 3) saveCorners(target.filter((_, n) => n !== i))
    else return
    e.preventDefault()
  }
  const drag = (i: number) => ({
    onPointerDown: (e: PointerEvent<SVGGElement>) => {
      if (locked || e.button !== 0 || !target) return
      e.currentTarget.setPointerCapture(e.pointerId)
      setMoving(target)
    },
    onPointerMove: (e: PointerEvent) => moving && setMoving(moving.map((p, n) => (n === i ? position(e) : p))),
    onPointerUp: () => {
      if (moving && target && moving !== target && moving.some((p, n) => p.x !== target[n].x || p.y !== target[n].y)) saveCorners(moving)
      setMoving(null)
    },
    onPointerCancel: () => setMoving(null),
  })

  const moveKey = (e: KeyboardEvent) => {
    if (!placed || locked) return
    const step = e.shiftKey ? 0.02 : 0.0025
    const by = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] }[e.key]
    if (!by) return
    e.preventDefault()
    saveCorners(rounded(moveBy(placed, by[0], by[1])))
  }
  const dragWhole = {
    onPointerDown: (e: PointerEvent<SVGPolygonElement>) => {
      if (locked || e.button !== 0 || !placed) return
      e.currentTarget.setPointerCapture(e.pointerId)
      grabbedAt.current = position(e)
      setMoving(placed)
    },
    onPointerMove: (e: PointerEvent) => {
      if (!moving || !placed) return
      const at = position(e)
      setMoving(moveBy(placed, at.x - grabbedAt.current.x, at.y - grabbedAt.current.y))
    },
    // A tremble while clicking is not a move.
    onPointerUp: (e: PointerEvent) => {
      if (moving && Math.hypot(e.clientX - pressedAt.current.x, e.clientY - pressedAt.current.y) > 4) saveCorners(rounded(moving))
      setMoving(null)
    },
    onPointerCancel: () => setMoving(null),
  }

  const draw = (list: Point[]) => list.map((p) => `${p.x * plan.width},${p.y * plan.height}`).join(' ')
  const count = buildings.filter((b) => shapes[b.id]).length
  const hint = locked ? '' : looping ? a.planLoopHint : zone !== null ? (border ? a.planCorners : automatic ? a.zoneAuto : a.zoneNoShapes) : making && using === 'pick' ? a.planNewHint : !building && !making ? a.planChoose : placed ? a.planAdjust : using === 'copy' ? a.planCopyHint(copyFrom!.code) : using === 'pick' ? a.planPickHint : corners.length < 3 ? a.planDrawHint : a.planFinishHint
  const box = [{ x: 0.45, y: 0.45 }, { x: 0.55, y: 0.45 }, { x: 0.55, y: 0.55 }, { x: 0.45, y: 0.55 }]

  return (
    <div className="plan-editor">
      <div className="plan-list">
        <div className="section-head">
          <h2>{a.buildings}</h2>
          {!locked && !units && <button className="button plain" aria-pressed={making} onClick={startNew}>{a.newBuilding}</button>}
        </div>
        <p className="muted">{buildings.length === 0 ? a.noBuildings : a.planCount(number(count), number(buildings.length))}</p>
        <ul>
          {buildings.map((b) => (
            <li key={b.id}>
              <button aria-pressed={b.id === building?.id} onClick={() => choose(b.id)}>
                <span><strong><bdi>{b.code}</bdi></strong> <span className="muted">{text(b.name)}</span></span>
                <span className={shapes[b.id] ? 'done' : 'muted'}>{shapes[b.id] ? a.planOn : a.planOff}</span>
              </button>
            </li>
          ))}
        </ul>
        {zoneWord && (
          <>
            <div className="section-head">
              <h2>{text(zoneWord)}</h2>
              {!locked && count > 0 && <button className="button plain" aria-pressed={looping} onClick={() => (looping ? choose(null) : startLoop())}>{a.planLoop}</button>}
            </div>
            {zones.length > 0 && (
              <ul className="zones">
                {zones.map((z) => (
                  <li key={z}>
                    <button aria-pressed={z === zone} onClick={() => chooseZone(z)}>
                      <span><strong><bdi>{z}</bdi></strong> <span className="muted">{a.zoneCount(number(buildings.filter((b) => b.zone === z).length))}</span></span>
                      {borders[z] && <span className="muted">{a.zoneAdjusted}</span>}
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </>
        )}
      </div>
      <div className="plan-work">
        <div className="plan-bar">
          <p role="status"><strong><bdi>{making ? a.newBuilding : zone !== null ? `${text(zoneWord!)} ${zone}` : building?.code}</bdi></strong> {notice || hint}</p>
          <div className="head-actions">
            {adding && (
              <div className="segments" role="group" aria-label={a.planTool}>
                <button aria-pressed={using === 'pick'} onClick={() => { setTool('pick'); setCorners([]); setHover(null); setNotice('') }}>{a.planPick}</button>
                {copy && <button aria-pressed={using === 'copy'} onClick={() => { setTool('copy'); setCorners([]); setHover(null); setNotice('') }}>{a.planCopyOf(copyFrom!.code)}</button>}
                <button aria-pressed={using === 'draw'} onClick={() => { setTool('draw'); setHover(null); setNotice('') }}>{a.planDraw}</button>
              </div>
            )}
            {adding && corners.length >= 3 && <button className="button" onClick={() => place(corners)}>{a.planFinish}</button>}
            {adding && corners.length === 0 && <button className="button plain" onClick={() => {
              const middle = using === 'copy' && copyAt({ x: 0.5, y: 0.5 })
              place(middle || box, [], true)
            }}>{using === 'copy' ? a.planCopyMiddle : a.planBox}</button>}
            {(placed || (adding && using === 'copy')) && !locked && (
              <div className="segments icons" role="group" aria-label={a.planTurn}>
                <button onClick={() => reshape(-5)} aria-label={a.planTurnLeft} title={a.planTurnLeft}>↺</button>
                <button onClick={() => reshape(5)} aria-label={a.planTurnRight} title={a.planTurnRight}>↻</button>
                <button onClick={() => reshape(0, true)} aria-label={a.planFlip} title={a.planFlip}>⇋</button>
              </div>
            )}
            {placed && !locked && count < buildings.length && <button className="button plain" onClick={startCopy}>{a.planCopy}</button>}
            {building && placed && !locked && <button className="button plain" onClick={() => {
              const { [building.id]: _, ...rest } = shapes
              updateShapes(rest)
            }}>{a.planRemove}</button>}
            {automatic && !locked && <button className="button" onClick={adjust}>{a.zoneAdjust}</button>}
            {zone !== null && border && !locked && <button className="button plain" onClick={() => {
              const { [zone]: _, ...rest } = borders
              update({ borders: rest })
            }}>{a.zoneAutomatic}</button>}
            {zone !== null && !locked && <button className="button plain" onClick={() => setRenaming(true)}>{a.zoneRename}</button>}
            <button className="button plain" disabled={locked || (corners.length === 0 && past.length === 0)} onClick={undo}>{a.undo}</button>
          </div>
        </div>
        <div className={`map editing${adding ? ' adding' : ''}${looping ? ' looping' : ''}`} dir="ltr" onPointerDownCapture={(e) => (pressedAt.current = { x: e.clientX, y: e.clientY })}
          onKeyDown={(e) => e.key === 'Escape' && setCorners([])}>
          <TransformWrapper maxScale={10} centerOnInit panning={{ excluded: ['handle'], disabled: looping }} doubleClick={{ disabled: true }} onTransform={measure}
            wheel={{ activationKeys: (keys) => keys.includes('Control') || keys.includes('Meta') }}>
            {({ zoomIn, zoomOut, resetTransform }) => (
              <>
                <TransformComponent wrapperClass="map-view" contentClass="map-content">
                  <div className="map-sheet" style={{ aspectRatio: `${plan.width} / ${plan.height}`, '--ratio': plan.width / plan.height } as CSSProperties}>
                    {plan.isSvg
                      ? <iframe ref={frame} src={fileUrl} sandbox="allow-same-origin" title={a.masterplan} tabIndex={-1} aria-hidden="true" />
                      : <img src={fileUrl} alt="" draggable={false} />}
                    <svg ref={svg} viewBox={`0 0 ${plan.width} ${plan.height}`} role="group" aria-label={a.masterplan} style={{ '--unit': unit } as CSSProperties} onClick={click} {...loopDrag} onPointerLeave={() => setHover(null)}>
                      {drawn.map((d) => {
                        const parts = d.zone === zone && d.adjusted && points ? [points] : d.parts
                        const top = largest(parts).reduce((p, q) => (q.y < p.y ? q : p))
                        return (
                          <g key={d.zone} className={d.zone === zone ? 'border on' : 'border'}>
                            {parts.map((p, i) => <polygon key={i} points={draw(p)} />)}
                            <text x={top.x * plan.width} y={Math.max(top.y * plan.height - 6 * unit, 14 * unit)} fontSize={Math.min(plan.width / 45, 15 * unit)}>{d.zone}</text>
                          </g>
                        )
                      })}
                      {buildings.map((b) => {
                        const outline = b.id === building?.id ? points : shapes[b.id]
                        if (!outline) return null
                        const c = labelPoint(outline, plan.width / plan.height)
                        return (
                          <g key={b.id} className={b.id === building?.id ? 'shape on' : 'shape'} onClick={() => !adding && choose(b.id)}>
                            {b.id === building?.id && placed && !locked
                              ? <polygon className="handle body" points={draw(outline)} tabIndex={0} role="button" aria-label={a.planMove(b.code)} onKeyDown={moveKey} {...dragWhole} />
                              : <polygon points={draw(outline)} />}
                            <text x={c.x * plan.width} y={c.y * plan.height} fontSize={Math.min(plan.width / 45, 26 * unit, plan.width * labelSize(outline, b.code))}>{b.code}</text>
                          </g>
                        )
                      })}
                      {fresh && <polygon className="hover" points={draw(fresh.outline)} />}
                      {hover && adding && <polygon className="hover" points={draw(hover)} />}
                      {loop && <polygon className="loop" points={draw(loop)} />}
                      {corners.length > 0 && <polyline className="drawing" points={draw(corners)} />}
                      {corners.map((p, i) => (
                        <circle key={i} className={i === 0 && corners.length >= 3 ? 'corner first' : 'corner'} cx={p.x * plan.width} cy={p.y * plan.height} r={(i === 0 && corners.length >= 3 ? 9 : 5) * unit}
                          onClick={(e) => {
                            if (i !== 0 || corners.length < 3) return
                            e.stopPropagation()
                            place(corners)
                          }} />
                      ))}
                      {target && points && !locked && points.map((p, i) => {
                        const q = points[(i + 1) % points.length]
                        return !moving && points.length < 200 && (
                          <circle key={`m${i}`} className="handle between" cx={((p.x + q.x) / 2) * plan.width} cy={((p.y + q.y) / 2) * plan.height} r={5 * unit}
                            onClick={(e) => {
                              e.stopPropagation()
                              saveCorners([...target.slice(0, i + 1), { x: round((p.x + q.x) / 2), y: round((p.y + q.y) / 2) }, ...target.slice(i + 1)])
                            }}><title>{a.planAddCorner}</title></circle>
                        )
                      })}
                      {target && points && !locked && points.map((p, i) => (
                        <g key={i} className="handle" tabIndex={0} role="button" aria-label={a.planCorner(number(i + 1))} onKeyDown={(e) => handleKey(e, i)} onClick={(e) => e.stopPropagation()} {...drag(i)}>
                          <circle className="handle touch" cx={p.x * plan.width} cy={p.y * plan.height} r={16 * unit} />
                          <circle className="handle dot" cx={p.x * plan.width} cy={p.y * plan.height} r={7 * unit} />
                        </g>
                      ))}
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
        {picked && !locked && <p>{a.planPicked(picked.building.code)} <button className="link" onClick={tryAnother}>{a.planAnother}</button></p>}
        {status}
        {fresh && !props.units && <NewBuilding buildings={props.buildings} live={live} zoneWord={zoneWord} create={props.create} done={created} cancel={() => setFresh(null)} />}
        {caught && zoneWord && !props.units && (
          <Dialog title={a.planLoopTitle(number(caught.length))} onClose={endLoop}>
            <Form
              fields={[{ name: 'zone', label: text(zoneWord), value: new Set(caught.map((b) => b.zone)).size === 1 ? caught[0].zone : null, suggestions: zones, hint: a.zoneClear }]}
              submitLabel={a.planLoopSave} onCancel={endLoop} submit={(v) => props.assign(caught.map((b) => b.id), String(v.zone ?? '').trim() || null)}
              done={() => {
                endLoop()
                setNotice(a.planLoopDone)
              }} />
          </Dialog>
        )}
        {renaming && zone !== null && !props.units && (
          <Dialog title={`${a.zoneRename}: ${text(zoneWord!)} ${zone}`} onClose={() => setRenaming(false)}>
            <Form fields={[{ name: 'to', label: a.zoneName, value: zone }]} submitLabel={a.save} onCancel={() => setRenaming(false)}
              submit={(v) => props.rename(zone, v.to)} done={(r) => renamed(zone, (r as { zone: string }).zone)} />
          </Dialog>
        )}
      </div>
    </div>
  )
}
