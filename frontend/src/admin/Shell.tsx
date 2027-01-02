import { useEffect, type ReactNode } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { waitingChangedEvent, useLoad, type Failure, type Load } from './api.ts'
import { useAdmin } from './messages.ts'
import { useSession, useTitle, useWorkspace } from './session.ts'
import type { Permission } from './types.ts'

/** The full logo, or the symbol alone beside a workspace's name. */
export function Logo({ small }: { small?: boolean }) {
  return <Link className="home" to="/w"><img src={small ? '/unitscene/symbol.svg' : '/unitscene/logo.svg'} alt="UnitScene" /></Link>
}

export function TopBar({ children }: { children?: ReactNode }) {
  const { t, lang, setLang } = useAdmin()
  const other = lang === 'en' ? 'ar' : 'en'
  return (
    <header className="top">
      <div className="top-start">{children ?? <Logo />}</div>
      <button lang={other} onClick={() => setLang(other)}>{t.otherLanguage}</button>
    </header>
  )
}

/** A count that waits for someone. Checked again on every page and when someone returns to the tab. */
function Waiting({ path, label }: { path: string; label: (n: string) => string }) {
  const { number } = useAdmin()
  const { pathname } = useLocation()
  const { data, reload } = useLoad<{ count: number; attention?: number }>(`${useWorkspace().api}/${path}`)
  useEffect(reload, [pathname, reload])
  useEffect(() => {
    window.addEventListener('focus', reload)
    window.addEventListener(waitingChangedEvent, reload)
    return () => {
      window.removeEventListener('focus', reload)
      window.removeEventListener(waitingChangedEvent, reload)
    }
  }, [reload])
  const count = data?.attention ?? data?.count
  if (!count) return null
  const shown = count > 99 ? `${number(99)}+` : number(count)
  return <span className="badge"><span aria-hidden="true">{shown}</span><span className="hidden"> {label(number(count))}</span></span>
}

export function Shell({ children }: { children: ReactNode }) {
  const { a } = useAdmin()
  const session = useSession()
  const w = useWorkspace()
  const { pathname } = useLocation()
  type Page = [path: string, label: string, permission: Permission]
  const allowed = (pages: Page[]) => pages.filter(([, , p]) => w.can(p))
  const daily = allowed([['broker', a.myProjects, 'workAsBroker'], ['projects', a.projects, 'view'], ['overview', a.overview, 'view'], ['reservations', a.reservations, 'changeOffers'], ['inquiries', a.inquiries, 'handleInquiries']])
  const settings = allowed([
    ['brand', a.brand, 'manageBrand'], ['odoo', 'Odoo', 'manageIntegrations'], ['team', a.team, 'manageTeam'], ['brokers', a.brokers, 'manageTeam'], ['privacy', a.privacy, 'managePrivacy'], ['activity', a.activity, 'manageTeam'],
  ])
  const open = pathname.slice(w.home.length + 1).split('/')[0]
  const here = open === 'buildings' ? 'projects' : open // Buildings belong to a project, whatever their address.
  const inSettings = settings.some(([path]) => path === here)
  const tab = (path: string, label: ReactNode, current: boolean, key = path) => <Link key={key} to={`${w.home}/${path}`} className={current ? 'active' : undefined} aria-current={current ? 'page' : undefined}>{label}</Link>
  return (
    <>
      <TopBar>
        <Logo small />
        <strong>{w.name}</strong>
        {session.account!.workspaces.length > 1 && <Link to="/w">{a.switchWorkspace}</Link>}
        <button onClick={session.signOut}>{a.signOut}</button>
      </TopBar>
      <nav className="tabs" aria-label={a.menu}>
        {daily.map(([path, label]) => tab(path, <>{label}{path === 'inquiries' && <Waiting path="inquiries/new-count" label={a.newInquiries} />}{path === 'reservations' && <Waiting path="reservations/ending-count" label={a.endingSoon} />}</>, path === here))}
        {settings.length > 0 && tab(settings[0][0], a.settings, inSettings, 'settings')}
      </nav>
      {inSettings && settings.length > 1 && (
        <nav className="tabs sub" aria-label={a.settings}>{settings.map(([path, label]) => tab(path, label, path === here))}</nav>
      )}
      <main className="admin">{children}</main>
    </>
  )
}

export function PageHead({ title, back, tag, children }: { title: string; back?: { to: string; label: string }; tag?: ReactNode; children?: ReactNode }) {
  useTitle(title)
  return (
    <div className="page-head">
      <div>
        {back && <Link to={back.to}>{back.label}</Link>}
        <h1>{title} {tag}</h1>
      </div>
      <div className="head-actions">{children}</div>
    </div>
  )
}

/** Shown until a page's data has arrived. */
export function Pending({ load }: { load: Load<unknown> }) {
  const { t, a } = useAdmin()
  const failure: Failure | null = load.failure
  if (!failure) return <p role="status" className="muted">{t.loading}</p>
  if (failure.status === 403) return <Notice title={a.forbidden} text={a.forbiddenText} />
  if (failure.status === 404 || failure.status === 400) return <Notice title={t.notFoundTitle} text={a.errors.gone} />
  return (
    <div role="alert" className="notice-inline">
      <h1>{t.errorTitle}</h1>
      <p>{t.errorText}</p>
      <button className="button" onClick={load.reload}>{t.retry}</button>
    </div>
  )
}

export function Notice({ title, text }: { title: string; text: string }) {
  return <div role="alert" className="notice-inline"><h1>{title}</h1><p>{text}</p></div>
}
