import { useEffect, useState } from 'react'
import { Link, Navigate, Route, Routes, useLocation, useNavigate, useParams } from 'react-router-dom'
import { NotFound } from '../components/Status.tsx'
import { send, signedOutEvent } from './api.ts'
import '@fontsource/inter/latin-400.css'
import '@fontsource/inter/latin-600.css'
import '@fontsource/noto-sans-arabic/arabic-400.css'
import '@fontsource/noto-sans-arabic/arabic-600.css'
import './admin.css'
import { ConfirmPage, ForgotPage, JoinPage, LoginPage, RegisterPage, ResetPage } from './AccountPages.tsx'
import { BrandAdmin } from './BrandAdmin.tsx'
import { BrokerBuyersPage, BrokerHomePage, BrokerProjectPage } from './BrokerPages.tsx'
import { BrokersAdmin } from './BrokersAdmin.tsx'
import { BuildingAdmin } from './BuildingAdmin.tsx'
import { FloorDrawings } from './FloorDrawings.tsx'
import { ImportAdmin } from './ImportAdmin.tsx'
import { InquiriesAdmin } from './InquiriesAdmin.tsx'
import { MasterplanAdmin } from './MasterplanAdmin.tsx'
import { useAdmin } from './messages.ts'
import { OdooAdmin } from './OdooAdmin.tsx'
import { OdooUnitsAdmin } from './OdooUnitsAdmin.tsx'
import { OverviewAdmin } from './OverviewAdmin.tsx'
import { PricesAdmin } from './PricesAdmin.tsx'
import { PrivacyAdmin } from './PrivacyAdmin.tsx'
import { ProjectAdmin, ProjectsAdmin } from './ProjectsAdmin.tsx'
import { SessionContext, useSession, useTitle, useUnitSceneLook, WorkspaceContext } from './session.ts'
import { Logo, Notice, Shell, TopBar } from './Shell.tsx'
import { ReservationsAdmin } from './ReservationsAdmin.tsx'
import { ActivityAdmin, TeamAdmin } from './TeamAdmin.tsx'
import type { Account } from './types.ts'

type State = { account: Account | null; loading: boolean; failed: boolean }

export default function AdminApp() {
  const { t } = useAdmin()
  const [state, setState] = useState<State>({ account: null, loading: true, failed: false })
  const [attempt, setAttempt] = useState(0)
  const navigate = useNavigate()
  useUnitSceneLook()

  useEffect(() => {
    let current = true
    void send<Account>('GET', '/api/v1/account').then((r) => {
      if (current) setState({ account: r.ok ? r.data : null, loading: false, failed: !r.ok && r.status !== 401 })
    })
    return () => {
      current = false
    }
  }, [attempt])

  useEffect(() => {
    const signedOut = () => setState({ account: null, loading: false, failed: false })
    window.addEventListener(signedOutEvent, signedOut)
    return () => window.removeEventListener(signedOutEvent, signedOut)
  }, [])

  const refresh = () => {
    setState((s) => ({ ...s, loading: true }))
    setAttempt((n) => n + 1)
  }
  const signOut = async () => {
    const r = await send('POST', '/api/v1/account/logout')
    if (!r.ok && r.status !== 401) return refresh()
    setState({ account: null, loading: false, failed: false })
    void navigate('/login')
  }

  if (state.loading) return <main className="notice" role="status">{t.loading}</main>
  if (state.failed)
    return (
      <main className="notice" role="alert">
        <h1>{t.errorTitle}</h1>
        <p>{t.errorText}</p>
        <button className="button" onClick={refresh}>{t.retry}</button>
      </main>
    )
  return (
    <SessionContext value={{ account: state.account, loading: state.loading, refresh, signOut }}>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="/register" element={<RegisterPage />} />
        <Route path="/join" element={<JoinPage />} />
        <Route path="/forgot" element={<ForgotPage />} />
        <Route path="/reset" element={<ResetPage />} />
        <Route path="/confirm" element={<ConfirmPage />} />
        <Route path="/w" element={<ChooseWorkspace />} />
        <Route path="/w/:workspace/*" element={<WorkspaceRoutes />} />
      </Routes>
    </SessionContext>
  )
}

function SignInFirst() {
  const { pathname } = useLocation()
  return <Navigate to={pathname === '/w' ? '/login' : `/login?next=${encodeURIComponent(pathname)}`} replace />
}

function ChooseWorkspace() {
  const { a } = useAdmin()
  const { account, signOut } = useSession()
  useTitle(a.chooseWorkspace)
  if (!account) return <SignInFirst />
  if (account.workspaces.length === 1) return <Navigate to={`/w/${account.workspaces[0].slug}`} replace />
  return (
    <>
      <TopBar><Logo /><button onClick={signOut}>{a.signOut}</button></TopBar>
      <main className="card">
        <h1>{a.chooseWorkspace}</h1>
        {account.workspaces.length === 0 && <p>{a.noWorkspaces}</p>}
        <ul className="rows">
          {account.workspaces.map((w) => <li key={w.slug}><Link to={`/w/${w.slug}`}><strong>{w.name}</strong></Link><span className="muted">{a.roles[w.role]}</span></li>)}
        </ul>
      </main>
    </>
  )
}

function WorkspaceRoutes() {
  const { a, t } = useAdmin()
  const { account } = useSession()
  const { workspace } = useParams()
  if (!account) return <SignInFirst />
  const current = account.workspaces.find((w) => w.slug === workspace)
  if (!current) return <NotFound />
  return (
    <WorkspaceContext value={current}>
      <Shell>
        <Routes>
          <Route path="/" element={<Navigate to={current.role === 'broker' ? 'broker' : 'projects'} replace />} />
          <Route path="projects" element={<ProjectsAdmin />} />
          <Route path="projects/:id" element={<ProjectAdmin />} />
          <Route path="projects/:id/import" element={<ImportAdmin />} />
          <Route path="projects/:id/odoo" element={<OdooUnitsAdmin />} />
          <Route path="projects/:id/prices" element={<PricesAdmin />} />
          <Route path="projects/:id/masterplan" element={<MasterplanAdmin />} />
          <Route path="buildings/:id" element={<BuildingAdmin />} />
          <Route path="buildings/:id/floors" element={<FloorDrawings />} />
          {/* Unit types used to have a page for the whole company. They are on each project's page now. */}
          <Route path="unit-types" element={<Navigate to="../projects" replace />} />
          <Route path="overview" element={<OverviewAdmin />} />
          <Route path="reservations" element={<ReservationsAdmin />} />
          <Route path="inquiries" element={<InquiriesAdmin />} />
          <Route path="odoo" element={<OdooAdmin />} />
          <Route path="brand" element={<BrandAdmin />} />
          <Route path="privacy" element={<PrivacyAdmin />} />
          <Route path="brokers" element={<BrokersAdmin />} />
          <Route path="broker" element={<BrokerHomePage />} />
          <Route path="broker/projects/:id" element={<BrokerProjectPage />} />
          <Route path="broker/buyers" element={<BrokerBuyersPage />} />
          <Route path="team" element={<TeamAdmin />} />
          <Route path="activity" element={<ActivityAdmin />} />
          <Route path="*" element={<Notice title={t.notFoundTitle} text={a.errors.gone} />} />
        </Routes>
      </Shell>
    </WorkspaceContext>
  )
}
