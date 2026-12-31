import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useProjectData } from '../api/client.ts'
import type { ProjectView } from '../api/types.ts'
import { InquiryForm } from '../components/InquiryForm.tsx'
import { Layout } from '../components/Layout.tsx'
import { Photos } from '../components/Photos.tsx'
import { PageStatus } from '../components/Status.tsx'
import { useLanguage } from '../i18n/language.ts'
import { MasterplanMap } from '../masterplan/MasterplanMap.tsx'

export function ProjectPage() {
  const { slug = '' } = useParams()
  const { t, text, money, dateTime } = useLanguage()
  const [highlighted, setHighlighted] = useState<string | null>(null)
  const project = useProjectData<ProjectView>(slug)
  if (project.state !== 'ready') return <PageStatus result={project} />
  const p = project.data
  const linkTo = (code: string) => `/p/${p.slug}/${code}`

  return (
    <Layout title={text(p.name)} developer={p.developer}>
      <div className="intro">
        <h1>{text(p.name)}</h1>
        <p>{text(p.location)}</p>
        {p.description && <p className="description">{text(p.description)}</p>}
        {p.inventoryUpdatedAt && <p className="muted">{t.updated} <time dateTime={p.inventoryUpdatedAt}>{dateTime(p.inventoryUpdatedAt)}</time></p>}
      </div>
      <div className="explore">
        {p.masterplan && (
          <section aria-label={t.masterplan}>
            <MasterplanMap plan={p.masterplan} buildings={p.buildings} linkTo={linkTo} highlighted={highlighted} />
            <p className="muted map-hint">{t.mapHint}</p>
          </section>
        )}
        <section className="buildings">
          <h2>{t.buildings}</h2>
          <ul>
            {p.buildings.map((b) => (
              <li key={b.code}>
                <Link to={linkTo(b.code)}
                  onPointerEnter={() => setHighlighted(b.code)} onPointerLeave={() => setHighlighted(null)}
                  onFocus={() => setHighlighted(b.code)} onBlur={() => setHighlighted(null)}>
                  <strong>{text(b.name)}</strong>
                  <span className={b.availableUnits > 0 ? 'count' : 'count none'}>
                    {b.availableUnits > 0 ? <>{t.available} <b>{b.availableUnits}</b> / {b.totalUnits}</> : t.noneAvailable}
                  </span>
                  {b.priceFrom !== null && <span className="muted">{t.from} {money(b.priceFrom, p.currency)}</span>}
                </Link>
              </li>
            ))}
          </ul>
        </section>
      </div>
      {p.photos.length > 0 && <Photos photos={p.photos} name={text(p.name)} />}
      <div className="narrow">
        <InquiryForm slug={p.slug} title={t.inquireProject} subject={text(p.name)} developer={p.developer} whatsApp={p.whatsApp} />
      </div>
    </Layout>
  )
}
