import { lazy, Suspense, useEffect } from 'react'
import { Navigate, Outlet, Route, Routes, useLocation, useSearchParams } from 'react-router-dom'
import { NotFound } from './components/Status.tsx'
import { BuildingPage } from './pages/BuildingPage.tsx'
import { ProjectPage } from './pages/ProjectPage.tsx'
import { ShortlistPage } from './pages/ShortlistPage.tsx'
import { UnitPage } from './pages/UnitPage.tsx'
import { KeepVia } from './via.ts'

// Loaded separately, so buyers never download the management screens.
const AdminApp = lazy(() => import('./admin/AdminApp.tsx'))

/** Lists have the project's own address, so a building can never have the same one, and shared links describe the project. */
function ProjectOrList() {
  const [params] = useSearchParams()
  return params.has('u') || params.has('saved') ? <ShortlistPage /> : <ProjectPage />
}

export default function App() {
  const { pathname } = useLocation()
  useEffect(() => {
    window.scrollTo(0, 0) // Returns a promise in newer browsers, so it must not be the effect's result.
  }, [pathname])
  if (/^\/(w|login|register|join|forgot|reset|confirm)(\/|$)/.test(pathname)) return <Suspense fallback={null}><AdminApp /></Suspense>
  return (
    <Routes>
      <Route path="/" element={<Navigate to="/w" replace />} />
      <Route path="/p/:slug" element={<><KeepVia /><Outlet /></>}>
        <Route index element={<ProjectOrList />} />
        <Route path=":building" element={<BuildingPage />} />
        <Route path=":building/:unit" element={<UnitPage />} />
      </Route>
      <Route path="*" element={<NotFound />} />
    </Routes>
  )
}
