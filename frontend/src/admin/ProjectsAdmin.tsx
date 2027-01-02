import { Link, useNavigate, useParams } from 'react-router-dom'
import { sortZones } from '../masterplan/borders.ts'
import { send, useLoad } from './api.ts'
import type { Field, Values } from './Form.tsx'
import { useAdmin } from './messages.ts'
import { SpotsAdmin } from './SpotsAdmin.tsx'
import { LocationAdmin } from './LocationAdmin.tsx'
import { LinksAdmin } from './LinksAdmin.tsx'
import { PhotosAdmin } from './PhotosAdmin.tsx'
import { useWorkspace } from './session.ts'
import { PageHead, Pending } from './Shell.tsx'
import { currencies, type BuildingItem, type PlanPicture, type ProjectDetails, type ProjectListItem, type UnitType } from './types.ts'
import { UnitTypes } from './UnitTypes.tsx'
import { useFormDialog } from './useFormDialog.tsx'
import { publicAddress } from '../via.ts'
import { WebsiteAdmin } from './WebsiteAdmin.tsx'

function useProjectFields() {
  const { a } = useAdmin()
  return (p?: ProjectDetails): Field[] => [
    { name: 'nameEn', label: a.nameEn, value: p?.name.en, dir: 'ltr' },
    { name: 'nameAr', label: a.nameAr, value: p?.name.ar, dir: 'rtl' },
    { name: 'locationEn', label: a.locationEn, value: p?.location.en, dir: 'ltr' },
    { name: 'locationAr', label: a.locationAr, value: p?.location.ar, dir: 'rtl' },
    { name: 'descriptionEn', label: a.descriptionEn, type: 'textarea', value: p?.description?.en, dir: 'ltr' },
    { name: 'descriptionAr', label: a.descriptionAr, type: 'textarea', value: p?.description?.ar, dir: 'rtl', hint: a.descriptionHint },
    { name: 'code', label: a.code, value: p?.code, dir: 'ltr' },
    { name: 'slug', label: a.slug, value: p?.slug, dir: 'ltr', hint: p ? a.slugWarn : a.slugHint },
    { name: 'currency', label: a.currency, type: 'select', value: p?.currency ?? 'EGP', options: currencies.map((c) => ({ value: c, label: c })) },
    { name: 'whatsApp', label: a.whatsApp, value: p?.whatsApp, dir: 'ltr', hint: a.whatsAppHint },
    { name: 'zoneWordEn', label: a.zoneWordEn, value: p?.zoneWord?.en, dir: 'ltr', suggestions: ['Zone', 'Group', 'Phase'] },
    { name: 'zoneWordAr', label: a.zoneWordAr, value: p?.zoneWord?.ar, dir: 'rtl', suggestions: ['منطقة', 'مجموعة', 'مرحلة'], hint: a.zoneWordHint },
    { name: 'showPrices', label: a.showPrices, type: 'checkbox', value: p?.showPrices ?? true },
  ]
}

const planPicture = (api: string, projectId: string, plan: PlanPicture) => `${api}/projects/${projectId}/masterplan/files/${plan.fileId}/small`

export function ProjectsAdmin() {
  const { a, text, number } = useAdmin()
  const w = useWorkspace()
  const navigate = useNavigate()
  const load = useLoad<ProjectListItem[]>(`${w.api}/projects`)
  const form = useFormDialog(load.reload)
  const fields = useProjectFields()
  const manage = w.can('manageProjects')
  return (
    <>
      <PageHead title={a.projects}>
        {manage && <button className="button" onClick={() => form.open({
          title: a.newProject, fields: fields(), submit: (v) => send('POST', `${w.api}/projects`, v),
          done: (d) => void navigate((d as { id: string }).id),
        })}>{a.newProject}</button>}
      </PageHead>
      {!load.data ? <Pending load={load} /> : load.data.length === 0 ? (manage ? (
        <section className="first-steps">
          <h2>{a.firstSteps}</h2>
          <ol>{a.firstStepsList.map(([title, text]) => <li key={title}><div><strong>{title}</strong><span className="muted">{text}</span></div></li>)}</ol>
        </section>
      ) : <p>{a.noProjectsView}</p>) : (
        <ul className="rows projects">
          {load.data.map((p) => (
            <li key={p.id}>
              <Link to={p.id}>
                {p.plan ? <span className="thumb"><img src={planPicture(w.api, p.id, p.plan)} alt="" loading="lazy" /></span> : <span className="thumb" />}
                <strong>{text(p.name)}</strong>
              </Link>
              <span className={`tag ${p.status}`}>{a[p.status]}</span>
              <span className="muted">{p.units === 0 ? a.noUnitsYet : <>{a.available} {number(p.available)} / {number(p.units)}</>}</span>
            </li>
          ))}
        </ul>
      )}
      {form.dialog}
    </>
  )
}

export function ProjectAdmin() {
  const { id } = useParams()
  const { a, t, lang, text, number, delivery } = useAdmin()
  const w = useWorkspace()
  const load = useLoad<ProjectDetails>(`${w.api}/projects/${id}`)
  const form = useFormDialog(load.reload)
  const types = useLoad<UnitType[]>(`${w.api}/projects/${id}/unit-types`)
  const fields = useProjectFields()
  const p = load.data
  if (!p) return <Pending load={load} />
  const manage = w.can('manageProjects')
  const published = p.status === 'published'
  const url = `${w.api}/projects/${p.id}`

  const buildingFields = (b?: BuildingItem): Field[] => [
    { name: 'code', label: a.code, value: b?.code, dir: 'ltr' },
    { name: 'nameEn', label: a.nameEn, value: b?.name.en, dir: 'ltr' },
    { name: 'nameAr', label: a.nameAr, value: b?.name.ar, dir: 'rtl' },
    ...(p.zoneWord ? [{ name: 'zone', label: text(p.zoneWord), value: b ? b.zone : p.buildings[p.buildings.length - 1]?.zone, suggestions: sortZones(p.buildings.map((x) => x.zone)), hint: a.zoneOptional }] : []),
    { name: 'lowestFloor', label: a.lowestFloor, type: 'number', value: b?.lowestFloor },
    { name: 'highestFloor', label: a.highestFloor, type: 'number', value: b?.highestFloor, hint: a.floorsHint },
    { name: 'deliveryQuarter', label: a.deliveryQuarter, type: 'select', value: b?.deliveryQuarter, options: [{ value: '', label: a.notSaid }, ...[1, 2, 3, 4].map((q) => ({ value: String(q), label: a.quarterNames[q - 1] }))] },
    { name: 'deliveryYear', label: a.deliveryYear, type: 'number', value: b?.deliveryYear, hint: a.deliveryHint },
  ]
  const withQuarter = (v: Values) => ({ ...v, deliveryQuarter: v.deliveryQuarter === null ? null : Number(v.deliveryQuarter) })
  const planned = p.buildings.some((b) => b.deliveryYear !== null)
  return (
    <>
      <PageHead title={text(p.name)} back={{ to: `${w.home}/projects`, label: a.projects }} tag={<span className={`tag ${p.status}`}>{a[p.status]}</span>}>
        {published && <a className="button plain" href={publicAddress(p.slug, p.domain)} target="_blank" rel="noreferrer">{a.viewPage}</a>}
        {manage && <>
          <button className="button plain" onClick={() => form.open({ title: a.editProject, fields: fields(p), submit: (v) => send('PUT', url, { ...v, version: p.version }) })}>{a.edit}</button>
          <button className={published ? 'button plain' : 'button'} onClick={() => form.open({
            title: published ? a.unpublishAsk : a.publishAsk, fields: [], submitLabel: published ? a.unpublish : a.publish,
            submit: () => send('POST', `${url}/${published ? 'unpublish' : 'publish'}`),
          })}>{published ? a.unpublish : a.publish}</button>
        </>}
      </PageHead>
      <p className="muted">{text(p.location)} · {p.code} · {p.currency}{p.whatsApp && <> · {a.whatsAppShort} <bdi dir="ltr">{p.whatsApp}</bdi></>}</p>
      {p.description && <p className="description">{text(p.description)}</p>}

      <section>
        <div className="section-head">
          <div><h2>{a.masterplan}</h2><p className="muted">{a.planAbout}</p></div>
          <Link className="button plain" to="masterplan">{manage ? a.planOpen : a.planView}</Link>
        </div>
        {/* The button above leads to the same page, so keyboards and screen readers skip this one. */}
        {p.plan && <Link className="plan-picture" to="masterplan" tabIndex={-1} aria-hidden="true"><img src={planPicture(w.api, p.id, p.plan)} width={p.plan.width} height={p.plan.height} alt="" /></Link>}
      </section>

      <PhotosAdmin project={p} types={types.data ?? []} url={url} manage={manage} reload={load.reload} form={form} />
      <SpotsAdmin project={p} url={url} picture={p.plan && planPicture(w.api, p.id, p.plan)} reload={load.reload} form={form} />

      <LocationAdmin project={p} url={url} manage={manage} reload={load.reload} />

      <section>
        <div className="section-head">
          <h2>{a.buildings}</h2>
          <div className="head-actions">
            {w.importAccess !== 'none' && <Link className="button plain" to="import">{a.importTitle}</Link>}
            {w.can('manageIntegrations') && <Link className="button plain" to="odoo">{a.odooUnits}</Link>}
            {w.can('changeOffers') && p.buildings.some((b) => b.units > 0) && <Link className="button plain" to="prices">{a.changePrices}</Link>}
            {w.importAccess === 'none' && <a className="button plain" href={`${url}/units.xlsx?lang=${lang}`} download>{a.downloadUnits}</a>}
            {manage && <button className="button plain" onClick={() => form.open({ title: a.newBuilding, fields: buildingFields(), submit: (v) => send('POST', `${url}/buildings`, withQuarter(v)) })}>{a.newBuilding}</button>}
          </div>
        </div>
        {p.buildings.length === 0 ? <p>{a.noBuildings}</p> : (
          <div className="table">
            <table>
              <thead><tr><th>{a.code}</th><th>{a.name}</th>{p.zoneWord && <th>{text(p.zoneWord)}</th>}<th>{a.floors}</th>{planned && <th>{t.delivery}</th>}<th>{a.available}</th>{manage && <th><span className="hidden">{a.actions}</span></th>}</tr></thead>
              <tbody>
                {p.buildings.map((b) => (
                  <tr key={b.id}>
                    <td><Link to={`${w.home}/buildings/${b.id}`}>{b.code}</Link></td>
                    <td><Link to={`${w.home}/buildings/${b.id}`}>{text(b.name)}</Link></td>
                    {p.zoneWord && <td><bdi>{b.zone ?? '–'}</bdi></td>}
                    <td>{b.lowestFloor === null ? a.noFloors : <bdi dir="ltr">{b.lowestFloor} – {b.highestFloor}</bdi>}</td>
                    {planned && <td>{b.deliveryYear === null ? '–' : delivery({ year: b.deliveryYear, quarter: b.deliveryQuarter! })}</td>}
                    <td>{b.units === 0 ? <span className="muted">{a.noUnitsYet}</span> : <>{number(b.available)} / {number(b.units)}</>}</td>
                    {manage && <td className="row-actions">
                      <button className="link" onClick={() => form.open({ title: a.editBuilding, fields: buildingFields(b), submit: (v) => send('PUT', `${w.api}/buildings/${b.id}`, withQuarter(v)) })}>{a.edit}<span className="hidden"> {b.code}</span></button>
                      <button className="link danger" onClick={() => form.open({ title: a.deleteBuilding(b.code), fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${w.api}/buildings/${b.id}`) })}>{a.delete}<span className="hidden"> {b.code}</span></button>
                    </td>}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <UnitTypes projectUrl={url} manage={manage} />

      <section>
        <div className="section-head">
          <h2>{a.paymentPlans}</h2>
          {manage && <button className="button plain" onClick={() => form.open({
            title: a.newPlan, submit: (v) => send('POST', `${url}/payment-plans`, v),
            fields: [{ name: 'downPaymentPercent', label: a.downPayment, type: 'number', min: 0 }, { name: 'years', label: a.years, type: 'number', min: 1 },
              { name: 'ownPrices', label: a.ownPrices, type: 'checkbox', hint: a.ownPricesHint }],
          })}>{a.newPlan}</button>}
        </div>
        {p.paymentPlans.length === 0 ? <p>{a.noPlans}</p> : (
          <ul className="rows">
            {p.paymentPlans.map((x) => (
              <li key={x.id}>
                <span>{t.planTitle(x.downPaymentPercent, x.years)}{x.pricedUnits !== null && <span className="change">{a.pricedUnits(number(x.pricedUnits), number(p.buildings.reduce((sum, b) => sum + b.units, 0)))}</span>}</span>
                {manage && <button className="link danger" onClick={() => form.open({ title: a.deletePlan, text: x.pricedUnits ? a.deletePlanPrices : undefined, fields: [], submitLabel: a.delete, submit: () => send('DELETE', `${w.api}/payment-plans/${x.id}`) })}>{a.delete}</button>}
              </li>
            ))}
          </ul>
        )}
      </section>
      {w.can('changeOffers') && <LinksAdmin project={p} url={url} />}
      {manage && <WebsiteAdmin project={p} url={url} reload={load.reload} />}
      {form.dialog}
    </>
  )
}
