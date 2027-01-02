import { useState, type FormEvent, type ReactNode } from 'react'
import { useParams } from 'react-router-dom'
import { send, useLoad } from './api.ts'
import { usePlanName } from './importFields.ts'
import { anyProblem, useAdmin } from './messages.ts'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import type { PriceChangeItem, PricePreview, ProjectDetails, UnitType } from './types.ts'
import { useFormDialog } from './useFormDialog.tsx'

const shownRows = 200

/** Raises or lowers the prices of many units, now or on a chosen day. */
export function PricesAdmin() {
  const { id } = useParams()
  const { a, text, number, money, date, floorName, dateTime } = useAdmin()
  const w = useWorkspace()
  const url = `${w.api}/projects/${id}`
  const project = useLoad<ProjectDetails>(url)
  const types = useLoad<UnitType[]>(`${url}/unit-types`)
  const list = useLoad<PriceChangeItem[]>(`${url}/price-changes`)
  const form = useFormDialog(list.reload)
  const [buildings, setBuildings] = useState<string[]>([])
  const [chosenTypes, setChosenTypes] = useState<string[]>([])
  const [floors, setFloors] = useState<string[]>([])
  const [lists, setLists] = useState<string[]>(['main'])
  const [by, setBy] = useState<'percent' | 'amount'>('percent')
  const [direction, setDirection] = useState(1)
  const [value, setValue] = useState('')
  const [startsOn, setStartsOn] = useState('')
  const [preview, setPreview] = useState<PricePreview | null>(null)
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState('')
  const [done, setDone] = useState('')
  const planName = usePlanName(project.data ?? { paymentPlans: [] } as unknown as ProjectDetails)
  if (!project.data) return <Pending load={project} />
  if (!types.data) return <Pending load={types} />
  const p = project.data
  const plans = p.paymentPlans.filter((x) => x.pricedUnits !== null)
  const allFloors = [...new Set(p.buildings.flatMap((b) => (b.lowestFloor === null ? [] : Array.from({ length: b.highestFloor! - b.lowestFloor + 1 }, (_, i) => b.lowestFloor! + i))))].sort((x, y) => x - y)
  const change = (percent: number | null, amount: number | null) => <bdi dir="ltr">{percent !== null ? `${percent > 0 ? '+' : '−'}${number(Math.abs(percent))}%` : `${amount! > 0 ? '+' : '−'}${money(Math.abs(amount!), p.currency)}`}</bdi>

  const input = () => {
    const signed = value.trim() === '' ? null : Number(value) * direction
    return {
      buildings, types: chosenTypes, floors: floors.map(Number), mainPrice: lists.includes('main'), plans: lists.filter((x) => x !== 'main'),
      percent: by === 'percent' ? signed : null, amount: by === 'amount' ? signed : null, startsOn: startsOn || null,
    }
  }
  const fail = (r: Parameters<typeof anyProblem>[0]) => setProblem(r.errors?.mainPrice ? a.choosePriceList : r.errors?.startsOn ? a.errors.reservationEnd : r.errors?.percent?.[0] === 'priceTooLow' ? a.errors.priceTooLow : r.errors?.percent ? a.enterChange : anyProblem(r, a))
  async function look(e?: FormEvent, notice = '') {
    e?.preventDefault()
    setBusy(true)
    setProblem(notice)
    setDone('')
    const r = await send<PricePreview>('POST', `${url}/price-changes/preview`, input())
    setBusy(false)
    if (r.ok) setPreview(r.data)
    else fail(r)
  }
  async function save() {
    setBusy(true)
    setProblem('')
    const r = await send('POST', `${url}/price-changes`, { ...input(), token: preview!.token })
    setBusy(false)
    if (r.ok) {
      setDone(startsOn ? a.pricePlanned(date(startsOn)) : a.pricesChanged(number(preview!.prices.length)))
      setPreview(null)
      setValue('')
      list.reload()
    } else if (r.code === 'previewOutdated') await look(undefined, a.priceOutdated)
    else fail(r)
  }
  // What was previewed no longer matches the form.
  const edit = <T,>(set: (v: T) => void) => (v: T) => {
    set(v)
    setPreview(null)
    setDone('')
  }
  const scope = (x: PriceChangeItem) => [
    x.buildings.map(text).join(' + ') || a.allBuildings, x.types.map(text).join(' + ') || null, x.floors.map(floorName).join(' + ') || null,
    x.plans.length > 0 ? [...(x.mainPrice ? [a.mainPrice] : []), ...x.plans.map((id) => planName(id))].join(' + ') : null,
  ].filter(Boolean).join(' · ')

  return (
    <>
      <PageHead title={a.changePrices} back={{ to: `${w.home}/projects/${p.id}`, label: text(p.name) }} />
      <p className="muted">{a.changePricesAbout}</p>
      <form className="price-form" onSubmit={(e) => void look(e)}>
        <Picks title={a.buildings} all={a.allBuildings} options={p.buildings.map((b) => ({ value: b.id, label: b.code }))} chosen={buildings} set={edit(setBuildings)} />
        <Picks title={a.type} all={a.allTypes} options={types.data.map((x) => ({ value: x.id, label: text(x.name) }))} chosen={chosenTypes} set={edit(setChosenTypes)} />
        {allFloors.length > 1 && <Picks title={a.floors} all={a.allFloors} options={allFloors.map((f) => ({ value: String(f), label: floorName(f) }))} chosen={floors} set={edit(setFloors)} />}
        {plans.length > 0 && <Picks title={a.whichPrices} options={[{ value: 'main', label: a.mainPrice }, ...plans.map((x) => ({ value: x.id, label: planName(x.id) }))]} chosen={lists} set={edit(setLists)} />}
        <div className="price-by">
          <div className="field"><label htmlFor="direction">{a.priceDirection}</label><select id="direction" value={direction} onChange={(e) => edit(setDirection)(Number(e.target.value))}><option value={1}>{a.raise}</option><option value={-1}>{a.lower}</option></select></div>
          <div className="field"><label htmlFor="by-value">{a.by}</label><input id="by-value" type="number" step="any" min={0} dir="ltr" value={value} onChange={(e) => edit(setValue)(e.target.value)} /></div>
          <div className="field"><label htmlFor="by-unit">{a.measure}</label><select id="by-unit" value={by} onChange={(e) => edit(setBy)(e.target.value as 'percent' | 'amount')}><option value="percent">{a.percent}</option><option value="amount">{p.currency}</option></select></div>
          <div className="field"><label htmlFor="starts-on">{a.startsOn}</label><input id="starts-on" type="date" value={startsOn} onChange={(e) => edit(setStartsOn)(e.target.value)} aria-describedby="starts-hint" /><span id="starts-hint" className="muted small">{a.startsOnHint}</span></div>
        </div>
        <button className={preview ? 'button plain' : 'button'} disabled={busy}>{a.seeNewPrices}</button>
      </form>
      {problem && <p className="error" role="alert">{problem}</p>}
      {done && <p className="note" role="status">{done}</p>}
      {preview && (
        <section aria-label={a.previewTitle}>
          <h2>{a.previewTitle}</h2>
          {preview.tooLow > 0 ? <p className="error" role="alert">{a.errors.priceTooLow}</p> : preview.prices.length === 0 ? <p>{a.errors.noPrices}</p> : <>
            {startsOn && <p>{a.priceLater}</p>}
            <div className="import-run"><button className="button" disabled={busy} onClick={() => void save()}>{startsOn ? a.planPrices(number(preview.prices.length), date(startsOn)) : a.changeNow(number(preview.prices.length))}</button></div>
            <div className="table"><table>
              <thead><tr><th>{a.unit}</th>{plans.length > 0 && <th>{a.whichPrices}</th>}<th>{a.oldPrice}</th><th>{a.newPrice}</th></tr></thead>
              <tbody>{preview.prices.slice(0, shownRows).map((x) => (
                <tr key={x.unitId + x.planId}><td><strong>{x.buildingCode} · {x.number}</strong></td>{plans.length > 0 && <td>{x.planId ? planName(x.planId) : a.mainPrice}</td>}<td>{money(x.from, p.currency)}</td><td><strong>{money(x.to, p.currency)}</strong></td></tr>
              ))}</tbody>
            </table></div>
            {preview.prices.length > shownRows && <p className="muted">{a.showingRows(number(shownRows), number(preview.prices.length))}</p>}
          </>}
        </section>
      )}
      {!!list.data?.length && (
        <section>
          <h2>{a.priceChanges}</h2>
          <ul className="rows">
            {list.data.map((x) => (
              <li key={x.id}>
                <span><strong>{change(x.percent, x.amount)}</strong> {scope(x)}<span className="change">{x.by}</span></span>
                <span className="muted">{x.doneAt === null ? a.startsDay(date(x.startsOn)) : x.problem ? <span className="warn">{dateTime(x.doneAt)}: {a.errors[x.problem] ?? a.errors.failed}</span> : a.pricesDone(number(x.changed!), dateTime(x.doneAt))}</span>
                {x.doneAt === null && <button className="link danger" onClick={() => form.open({ title: a.cancelChangeAsk, fields: [], submitLabel: a.cancelChange, submit: () => send('DELETE', `${w.api}/price-changes/${x.id}`) })}>{a.cancelChange}</button>}
              </li>
            ))}
          </ul>
        </section>
      )}
      {form.dialog}
    </>
  )
}

/** Tick boxes where none ticked means all, if that has a name. */
function Picks({ title, all, options, chosen, set }: { title: ReactNode; all?: string; options: { value: string; label: string }[]; chosen: string[]; set: (v: string[]) => void }) {
  return (
    <fieldset className="picks">
      <legend>{title}</legend>
      {all && <label className="pick"><input type="checkbox" checked={chosen.length === 0} onChange={() => set([])} /> {all}</label>}
      {options.map((o) => <label className="pick" key={o.value}><input type="checkbox" checked={chosen.includes(o.value)} onChange={(e) => set(e.target.checked ? [...chosen, o.value] : chosen.filter((x) => x !== o.value))} /> {o.label}</label>)}
    </fieldset>
  )
}
