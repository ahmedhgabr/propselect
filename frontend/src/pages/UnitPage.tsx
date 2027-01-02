import { useRef } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { useProject, useProjectData } from '../api/client.ts'
import type { UnitView } from '../api/types.ts'
import { ContactBar } from '../components/ContactBar.tsx'
import { InquiryForm } from '../components/InquiryForm.tsx'
import { Layout } from '../components/Layout.tsx'
import { Photos } from '../components/Photos.tsx'
import { SaveButton } from '../components/SaveButton.tsx'
import { PageStatus } from '../components/Status.tsx'
import { StatusTag } from '../components/StatusTag.tsx'
import { useLanguage } from '../i18n/language.ts'
import { OfferPage } from './OfferPage.tsx'
import { searchForProject } from '../search.ts'

export function UnitPage() {
  const { slug = '', building = '', unit = '' } = useParams()
  const { t, text, money, number, dateTime, delivery, floorName } = useLanguage()
  // The filters the buyer came with, so the links at the top lead back to them.
  const [params] = useSearchParams()
  const form = useRef<HTMLDivElement>(null)
  const project = useProject(slug)
  const result = useProjectData<UnitView>(slug, 'buildings', building, 'units', unit)
  if (project.state !== 'ready') return <PageStatus result={project} />
  if (result.state !== 'ready') return <PageStatus result={result} />
  const v = result.data
  const u = v.unit
  const isHouse = u.floor === null
  const title = isHouse ? text(v.buildingName) : `${t.unit} ${u.number}`
  const zone = project.data.buildings.find((b) => b.code === v.buildingCode)?.zone
  const outer = [{ label: text(project.data.name), to: `/p/${slug}${searchForProject(params)}` }, ...(v.zone && zone ? [{ label: text(v.zone), to: `/p/${slug}${searchForProject(params, zone)}` }] : [])]
  const subject = [text(project.data.name), ...(v.zone ? [text(v.zone)] : []), text(v.buildingName), ...(isHouse ? [] : [`${t.unit} ${u.number}`])].join(' · ')
  const buildingUrl = `/p/${slug}/${v.buildingCode}`
  const here = (extra?: string) => {
    const next = new URLSearchParams(params)
    next.delete('offer')
    if (extra) next.set(extra, '')
    return `${buildingUrl}/${u.number}${next.size ? `?${next}` : ''}`
  }
  if (params.has('offer') && u.status === 'available') return <OfferPage project={project.data} unit={v} title={title} back={here()} />

  return (
    <Layout title={title} developer={project.data.developer} crumbs={isHouse ? outer : [...outer, { label: text(v.buildingName), to: `${buildingUrl}${params.size ? `?${params}` : ''}` }]}>
      <div className="intro">
        <h1>{title} <StatusTag status={u.status} /> <SaveButton slug={slug} building={v.buildingCode} number={u.number} name={title} labelled />{u.status === 'available' && <Link className="button outline offer-link" to={here('offer')}>{t.offerSheet}</Link>}</h1>
        {u.status === 'available' && <p className="price">{u.price === null ? t.priceOnRequest : money(u.price, v.currency)}</p>}
        <p className="muted">{t.updated} <time dateTime={v.updatedAt}>{dateTime(v.updatedAt)}</time></p>
      </div>
      <div className="split unit">
        <div>
          <dl className="facts">
            <div><dt>{t.area}</dt><dd>{number(u.area)} {t.sqm}</dd></div>
            <div><dt>{t.bedrooms}</dt><dd>{u.bedrooms}</dd></div>
            <div><dt>{t.bathrooms}</dt><dd>{u.bathrooms}</dd></div>
            {u.floor !== null && <div><dt>{t.floor}</dt><dd>{u.floor === 0 ? t.groundFloor : u.floor < 0 ? floorName(u.floor) : u.floor}</dd></div>}
            {u.finishing && <div><dt>{t.finishing}</dt><dd>{t.finishes[u.finishing]}</dd></div>}
            {v.delivery && <div><dt>{t.delivery}</dt><dd>{delivery(v.delivery)}</dd></div>}
          </dl>
          <section>
            <h2>{t.floorPlan}</h2>
            <p>{text(u.type)}</p>
            {v.floorPlanUrl ? (
              <figure>
                <img src={v.floorPlanUrl} alt={`${t.floorPlan}: ${text(u.type)}`} />
                <figcaption className="muted small">{t.floorPlanNote}</figcaption>
              </figure>
            ) : <p className="muted">{t.noFloorPlan}</p>}
          </section>
          {v.photos.length > 0 && <Photos photos={v.photos} name={text(u.type)} title={t.typePhotos} />}
          {v.rooms.length > 0 && (
            <section>
              <h2>{t.rooms}</h2>
              <table className="room-areas">
                <thead><tr><th scope="col">{t.room}</th><th scope="col">{t.area}</th></tr></thead>
                <tbody>
                  {v.rooms.map((r, i) => (
                    <tr key={i}>
                      <th scope="row">{text({ en: r.nameEn, ar: r.nameAr })}</th>
                      <td>{number(r.area)} {t.sqm}{r.length !== null && r.width !== null && <span className="muted small"><bdi dir="ltr">{number(r.length)} × {number(r.width)}</bdi> {t.metres}</span>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <p className="muted small">{t.roomsNote}</p>
            </section>
          )}
          {v.paymentOptions.length > 0 && (
            <section>
              <h2>{t.paymentPlans}</h2>
              <ul className="plans">
                {v.paymentOptions.map((o) => (
                  <li key={`${o.downPaymentPercent}-${o.years}`}>
                    <strong>{t.planTitle(o.downPaymentPercent, o.years)}</strong>
                    <dl>
                      <div><dt>{t.totalPrice}</dt><dd>{money(o.price, v.currency)}</dd></div>
                      <div><dt>{t.downPayment}</dt><dd>{money(o.downPayment, v.currency)}</dd></div>
                      <div><dt>{t.instalments(o.installmentCount)}</dt><dd>{money(o.installment, v.currency)}<span className="muted small">{t.perMonth(money(o.installment / 3, v.currency))}</span></dd></div>
                    </dl>
                  </li>
                ))}
              </ul>
              <p className="muted small">{t.paymentNote}</p>
            </section>
          )}
        </div>
        <div ref={form}>
          {u.status === 'sold' ? (
            <section className="inquiry">
              <p>{t.soldNote}</p>
              <Link className="button" to={isHouse ? `/p/${slug}` : `${buildingUrl}?available=1`}>{isHouse ? t.buildings : t.seeOthers}</Link>
            </section>
          ) : (
            <>
              {u.status === 'reserved' && <p className="note">{t.reservedNote}</p>}
              <InquiryForm reserved={u.status === 'reserved'} key={`${v.buildingCode}/${u.number}`} slug={slug} title={t.inquire} developer={v.developer} broker={project.data.broker} whatsApp={project.data.whatsApp}
                subject={subject}
                buildingCode={v.buildingCode} unitNumber={u.number} />
            </>
          )}
        </div>
      </div>
      {u.status !== 'sold' && <ContactBar form={form} whatsApp={project.data.whatsApp} subject={subject} />}
    </Layout>
  )
}
