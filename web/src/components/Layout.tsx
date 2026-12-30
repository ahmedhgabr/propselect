import { Fragment, useEffect, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { useLanguage } from '../i18n/language.ts'

type Crumb = { label: string; to: string }

export function Layout({ title, crumbs = [], children }: { title: string; crumbs?: Crumb[]; children: ReactNode }) {
  const { t, lang, setLang } = useLanguage()
  useEffect(() => {
    document.title = [title, ...crumbs.map((c) => c.label).reverse()].join(' · ')
  }, [title, crumbs])
  const other = lang === 'en' ? 'ar' : 'en'
  return (
    <>
      <header className="top">
        <nav aria-label={t.path}>
          {crumbs.map((c) => (
            <Fragment key={c.to}>
              <Link to={c.to}>{c.label}</Link>
              <span aria-hidden="true">/</span>
            </Fragment>
          ))}
          <span aria-current="page">{title}</span>
        </nav>
        <button lang={other} onClick={() => setLang(other)}>{t.otherLanguage}</button>
      </header>
      <main>{children}</main>
    </>
  )
}
