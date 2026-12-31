import { lazy, Suspense, useEffect } from 'react'
import { Navigate, Route, Routes, useLocation } from 'react-router-dom'
import { NotFound } from './components/Status.tsx'
import { BuildingPage } from './pages/BuildingPage.tsx'
import { ProjectPage } from './pages/ProjectPage.tsx'
import { UnitPage } from './pages/UnitPage.tsx'

// Loaded separately, so buyers never download the management screens.
const AdminApp = lazy(() => import('./admin/AdminApp.tsx'))

export default function App() {
  const { pathname } = useLocation()
  useEffect(() => {
    window.scrollTo(0, 0) // Returns a promise in newer browsers, so it must not be the effect's result.
  }, [pathname])
  if (/^\/(w|login|register|join|forgot|reset|confirm)(\/|$)/.test(pathname)) return <Suspense fallback={null}><AdminApp /></Suspense>
  return (
    <Routes>
      <Route path="/" element={<Navigate to="/w" replace />} />
      <Route path="/p/:slug" element={<ProjectPage />} />
      <Route path="/p/:slug/:building" element={<BuildingPage />} />
      <Route path="/p/:slug/:building/:unit" element={<UnitPage />} />
      <Route path="*" element={<NotFound />} />
    </Routes>
  )
}
