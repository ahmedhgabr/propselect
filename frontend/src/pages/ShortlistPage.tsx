import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { useProjectData } from '../api/client.ts'
import type { ProjectView, UnitList } from '../api/types.ts'
import { ContactBar } from '../components/ContactBar.tsx'
import { InquiryForm } from '../components/InquiryForm.tsx'
import { Layout } from '../components/Layout.tsx'
import { SaveButton } from '../components/SaveButton.tsx'
import { ShareButton } from '../components/ShareButton.tsx'
import { PageStatus } from '../components/Status.tsx'
import { StatusTag } from '../components/StatusTag.tsx'
import { useLanguage } from '../i18n/language.ts'
import { lowestInstalment } from '../search.ts'
import { parseRefs, shareAddress, useShortlist } from '../shortlist.ts'

const sideBySide = 4

/** The buyer's own list, or one that someone shared: then the address names its units. */
export function ShortlistPage() {
  const { slug = '' } = useParams()
  const [params] = useSearchParams()
  const { t, text, money, number, delivery, floorName } = useLanguage()
  const own = useShortlist(slug)
  const project = useProjectData<ProjectView>(slug)
  const list = useProjectData<UnitList>(slug, 'units')
  const form = useRef<HTMLDivElement>(null)
  const [hidden, setHidden] = useState<string[]>([])
  const [chosen, setChosen] = useState<string[] | null>(null)
  useEffect(() => void window.scrollTo(0, 0), [])
  if (project.state !== 'ready') return <PageStatus result={project} />
  if (list.state !== 'ready') return <PageStatus result={list} />
  const p = project.data
  const shared = params.has('u')
  const refs = shared ? parseRefs(params.getAll('u')) : own.units
  const units = refs.flatMap((ref) => {
    const u = list.data.units.find((x) => x.building === ref.building && x.number === ref.number)
    const b = p.buildings.find((x) => x.code === ref.building)
    if (!u || !b) return []
    const alone = u.floor === null && b.totalUnits === 1
    const unit = { ...u, type: list.data.types[u.type] }
    return [{ ...unit, id: `${u.building}/${u.number}`, b, name: alone ? text(b.name) : `${t.unit} ${u.number}`, where: alone ? null : text(b.name), lowest: u.status === 'available' ? lowestInstalment(unit, list.data.plans) : null }]
  })
  const gone = refs.length - units.length
  const title = shared ? t.sharedList : t.savedUnits
  const url = location.origin + shareAddress(slug, units.map((u) => ({ building: u.building, number: u.number })))
  const subject = `${text(p.name)}: ${units.map((u) => (u.where ? `${u.building} ${u.number}` : u.building)).join(t.comma)}`

  const picked = chosen ?? units.slice(0, sideBySide).map((u) => u.id)
  const shown = units.length <= sideBySide ? units : units.filter((u) => picked.includes(u.id))
  type Row = (typeof units)[number]
  const rows: [string, (u: Row) => ReactNode][] = [
    [t.status, (u) => <StatusTag status={u.status} />],
    [t.price, (u) => (u.status !== 'available' ? null : u.price === null ? t.priceOnRequest : <b>{money(u.price, p.currency)}</b>)],
    [t.pricePerMetre, (u) => u.price !== null && money(u.price / u.area, p.currency)],
    [t.lowestInstalment, (u) => u.lowest && <>{money(u.lowest.quarterly / 3, p.currency)}<small>{t.planTitle(u.lowest.plan.downPaymentPercent, u.lowest.plan.years)}</small><small>{t.downPayment}: {money(u.lowest.down, p.currency)}</small></>],
    [t.type, (u) => text(u.type)],
    [t.area, (u) => `${number(u.area)} ${t.sqm}`],
    [t.bedrooms, (u) => number(u.bedrooms)],
    [t.bathrooms, (u) => number(u.bathrooms)],
    [t.floor, (u) => u.floor !== null && floorName(u.floor)],
    [t.delivery, (u) => u.b.delivery && delivery(u.b.delivery)],
    [t.finishing, (u) => u.finishing && t.finishes[u.finishing]],
  ]
  const useful = rows.filter(([, value]) => shown.some((u) => value(u) || value(u) === 0))

  return (
    <Layout title={title} developer={p.developer} crumbs={[{ label: text(p.name), to: `/p/${slug}` }]}>
      <div className="intro">
        <h1>{title}</h1>
        {units.length > 0 && <p className="muted">{shared ? t.sharedAbout : t.savedAbout}</p>}
        {gone > 0 && <p>{t.goneUnits(number(gone))}</p>}
        {units.length > 0 && (
          <div className="list-actions">
            {shared && units.some((u) => !own.has({ building: u.building, number: u.number })) && <button className="button" onClick={() => own.add(units.map((u) => ({ building: u.building, number: u.number })))}>{t.saveAll}</button>}
            <ShareButton className={shared ? 'button outline' : 'button'} title={`${title} · ${text(p.name)}`} url={url} label={t.shareList} />
          </div>
        )}
      </div>
      {units.length === 0 ? <p className="finder">{t.emptyList} <Link to={`/p/${slug}`}>{text(p.name)}</Link></p> : (
        <>
          {units.length > sideBySide && (
            <fieldset className="finder pick">
              <legend>{t.compareUpTo(number(sideBySide))}</legend>
              {units.map((u) => (
                <label className="check" key={u.id}>
                  <input type="checkbox" checked={picked.includes(u.id)} disabled={!picked.includes(u.id) && shown.length >= sideBySide}
                    onChange={(e) => setChosen(e.target.checked ? [...picked, u.id] : picked.filter((id) => id !== u.id))} />
                  {u.where ? `${u.where} · ${u.name}` : u.name}
                </label>
              ))}
            </fieldset>
          )}
          {shown.length > 0 && (
            <div className="table-scroll" tabIndex={0} role="region" aria-label={title}>
              <table className="compare-units" style={{ minWidth: `${7 + shown.length * 9.5}rem` }}>
                <thead>
                  <tr>
                    <td />
                    {shown.map((u) => (
                      <th scope="col" key={u.id}>
                        <div><Link to={`/p/${slug}/${u.building}/${u.number}`}>{u.name}</Link><SaveButton slug={slug} building={u.building} number={u.number} name={u.name} /></div>
                        {u.where && <span className="muted">{u.where}</span>}
                      </th>
                    ))}
                  </tr>
                </thead>
                <tbody>{useful.map(([label, value]) => <tr key={label}><th scope="row">{label}</th>{shown.map((u) => <td key={u.id}>{value(u) || <span className="muted">–</span>}</td>)}</tr>)}</tbody>
              </table>
            </div>
          )}
          {units.some((u) => u.lowest) && <p className="finder muted small">{t.paymentNote}</p>}
          <div className="narrow" ref={form}>
            <InquiryForm slug={slug} title={t.askAboutList} subject={text(p.name)} developer={p.developer} whatsApp={p.whatsApp} whatsAppSubject={subject} url={url}
              units={units.filter((u) => !hidden.includes(u.id)).map((u) => ({ buildingCode: u.building, number: u.number }))}>
              <fieldset className="choices sent-units">
                <legend>{t.unitsToAsk}</legend>
                {units.map((u) => (
                  <label key={u.id}>
                    <input type="checkbox" checked={!hidden.includes(u.id)} onChange={(e) => setHidden(e.target.checked ? hidden.filter((id) => id !== u.id) : [...hidden, u.id])} />
                    <span>{u.where ? `${u.where} · ${u.name}` : u.name}</span>
                  </label>
                ))}
              </fieldset>
            </InquiryForm>
          </div>
          <ContactBar form={form} whatsApp={p.whatsApp} subject={subject} url={url} />
        </>
      )}
    </Layout>
  )
}
