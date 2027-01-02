import { Fragment, useEffect, type ReactNode } from 'react'
import { Link, useParams } from 'react-router-dom'
import type { Developer } from '../api/types.ts'
import { brandStyle } from '../brand.ts'
import { useShortlist } from '../shortlist.ts'
import { usePreview } from '../via.ts'
import { useLanguage } from '../i18n/language.ts'

type Crumb = { label: string; to: string }

export function Layout({ title, crumbs = [], developer, children }: { title: string; developer: Developer; crumbs?: Crumb[]; children: ReactNode }) {
  const { t, lang, number, setLang } = useLanguage()
  const { slug = '' } = useParams()
  const preview = usePreview()
  const saved = useShortlist(slug).units.length
  useEffect(() => {
    document.title = [title, ...crumbs.map((c) => c.label).reverse()].join(' · ')
  }, [title, crumbs])
  const other = lang === 'en' ? 'ar' : 'en'
  return (
    <div style={brandStyle(developer.color)}>
      <header className="top">
        <nav aria-label={t.path}>
          {developer.logoUrl && <img className="logo" src={developer.logoUrl} alt={developer.name} />}
          {crumbs.map((c) => (
            <Fragment key={c.to}>
              <Link to={c.to}>{c.label}</Link>
              <span aria-hidden="true">/</span>
            </Fragment>
          ))}
          <span aria-current="page">{title}</span>
        </nav>
        <div className="top-actions">
          {saved > 0 && <Link to={`/p/${slug}?saved`}>{t.saved} ({number(saved)})</Link>}
          <button lang={other} onClick={() => setLang(other)}>{t.otherLanguage}</button>
        </div>
      </header>
      {preview && <p className="preview-bar">{t.previewBar}</p>}
      <main>{children}</main>
    </div>
  )
}
