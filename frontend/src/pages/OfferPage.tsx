import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import type { ProjectView, UnitView } from '../api/types.ts'
import { brandStyle } from '../brand.ts'
import { dayFromNow } from '../day.ts'
import { useLanguage } from '../i18n/language.ts'
import { useSharedUrl } from '../via.ts'

/** One unit on paper: the browser prints it or saves it as a PDF. */
export function OfferPage({ project: p, unit: v, title, back }: { project: ProjectView; unit: UnitView; title: string; back: string }) {
  const url = useSharedUrl()
  const { t, lang, setLang, text, money, number, date, delivery, floorName } = useLanguage()
  const [plan, setPlan] = useState('')
  const u = v.unit
  const other = lang === 'en' ? 'ar' : 'en'
  const today = date(dayFromNow())
  useEffect(() => {
    document.title = `${text(p.name)} - ${title} - ${today}` // Becomes the name of the PDF.
  }, [p, title, today, text])
  const plans = v.paymentOptions.filter((_, i) => plan === '' || plan === String(i))
  const facts = [
    [t.type, text(u.type)], [t.area, `${number(u.area)} ${t.sqm}`], [t.bedrooms, number(u.bedrooms)], [t.bathrooms, number(u.bathrooms)],
    [t.floor, u.floor !== null && floorName(u.floor)], [t.delivery, v.delivery && delivery(v.delivery)], [t.finishing, u.finishing && t.finishes[u.finishing]],
  ].filter(([, value]) => value)
  return (
    <div className="offer-page" style={brandStyle(p.developer.color)}>
      <div className="offer-tools">
        <Link to={back}>{t.backToUnit}</Link>
        {v.paymentOptions.length > 1 && (
          <label>{t.planToShow} <select value={plan} onChange={(e) => setPlan(e.target.value)}>
            <option value="">{t.allPlans}</option>
            {v.paymentOptions.map((o, i) => <option key={i} value={i}>{t.planTitle(o.downPaymentPercent, o.years)}</option>)}
          </select></label>
        )}
        <button className="link" lang={other} onClick={() => setLang(other)}>{t.otherLanguage}</button>
        <button className="button" onClick={() => window.print()}>{t.print}</button>
      </div>
      <main className="sheet">
        <header>
          {p.developer.logoUrl && <img src={p.developer.logoUrl} alt="" />}
          <div><strong>{p.developer.name}</strong><span>{text(p.name)} · {text(p.location)}</span></div>
          <p>{t.offerDate}: {today}</p>
        </header>
        <h1>{title}</h1>
        <p className="muted">{[v.zone && text(v.zone), text(v.buildingName)].filter(Boolean).join(' · ')}</p>
        <p className="price">{u.price === null ? t.priceOnRequest : money(u.price, v.currency)}</p>
        <dl className="facts">{facts.map(([label, value]) => <div key={String(label)}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
        {plans.length > 0 && (
          <section>
            <h2>{plans.length === 1 ? t.paymentPlan : t.paymentPlans}</h2>
            <table>
              <thead><tr><th scope="col">{t.paymentPlan}</th><th scope="col">{t.totalPrice}</th><th scope="col">{t.downPayment}</th><th scope="col">{t.instalmentsShort}</th></tr></thead>
              <tbody>
                {plans.map((o) => (
                  <tr key={`${o.downPaymentPercent}-${o.years}`}>
                    <th scope="row">{t.planTitle(o.downPaymentPercent, o.years)}</th><td>{money(o.price, v.currency)}</td><td>{money(o.downPayment, v.currency)}</td>
                    <td>{t.instalments(o.installmentCount)} {money(o.installment, v.currency)}<span className="muted"> ({t.perMonth(money(o.installment / 3, v.currency))})</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        )}
        <div className="sheet-plan">
          {v.floorPlanUrl && <section><h2>{t.floorPlan}</h2><img src={v.floorPlanUrl} alt={`${t.floorPlan}: ${text(u.type)}`} /><p className="muted small">{t.floorPlanNote}</p></section>}
          {v.rooms.length > 0 && (
            <section>
              <h2>{t.rooms}</h2>
              <table><tbody>{v.rooms.map((r, i) => <tr key={i}><th scope="row">{text({ en: r.nameEn, ar: r.nameAr })}</th><td>{number(r.area)} {t.sqm}</td><td>{r.length !== null && r.width !== null && <><bdi dir="ltr">{number(r.length)} × {number(r.width)}</bdi> {t.metres}</>}</td></tr>)}</tbody></table>
            </section>
          )}
        </div>
        <footer>
          {p.whatsApp && <p><strong>{t.salesTeam}:</strong> <bdi dir="ltr">{p.whatsApp}</bdi> ({t.whatsAppShort})</p>}
          <p><strong>{t.latest}:</strong> <bdi dir="ltr">{url.replace(/^https?:\/\//, '')}</bdi></p>
          <p>{t.offerNote(today)} {plans.length > 0 && t.paymentNote}</p>
        </footer>
      </main>
    </div>
  )
}
