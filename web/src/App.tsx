import { lazy, Suspense } from 'react'
import { Navigate, Route, Routes } from 'react-router'
import { useAuth } from './auth/AuthContext'
import { RequireAuth, RequireRole } from './auth/guards'
import { Spinner } from './components/ui'
import { AppShell } from './layout/AppShell'
import { DashboardPage } from './pages/DashboardPage'
import { LoginPage } from './pages/LoginPage'
import { ForgotPasswordPage, ResetPasswordPage } from './pages/PasswordRecoveryPages'
import { PrivacyPage } from './pages/PrivacyPage'

// Pantallas de administración y de historial: se descargan solo al abrirlas.
const AttendancePage = lazy(() => import('./pages/AttendancePage').then((m) => ({ default: m.AttendancePage })))
const EmployeesPage = lazy(() => import('./pages/EmployeesPage').then((m) => ({ default: m.EmployeesPage })))
const HolidaysPage = lazy(() => import('./pages/HolidaysPage').then((m) => ({ default: m.HolidaysPage })))
const PoliciesPage = lazy(() => import('./pages/PoliciesPage').then((m) => ({ default: m.PoliciesPage })))

// Se cargan bajo demanda: el mapa (Leaflet) y las pantallas de plataforma no se descargan para quien no las usa.
const SitesPage = lazy(() => import('./pages/SitesPage').then((m) => ({ default: m.SitesPage })))
const PlatformDashboardPage = lazy(() => import('./pages/PlatformDashboardPage').then((m) => ({ default: m.PlatformDashboardPage })))
const TenantsPage = lazy(() => import('./pages/TenantsPage').then((m) => ({ default: m.TenantsPage })))
const PlatformMonitorPage = lazy(() => import('./pages/PlatformMonitorPage').then((m) => ({ default: m.PlatformMonitorPage })))
const PlatformAnnouncementsPage = lazy(() => import('./pages/PlatformAnnouncementsPage').then((m) => ({ default: m.PlatformAnnouncementsPage })))
const PlatformAuditPage = lazy(() => import('./pages/PlatformAuditPage').then((m) => ({ default: m.PlatformAuditPage })))
const PlatformSettingsPage = lazy(() => import('./pages/PlatformSettingsPage').then((m) => ({ default: m.PlatformSettingsPage })))
const BrandingPage = lazy(() => import('./pages/BrandingPage').then((m) => ({ default: m.BrandingPage })))
const AnalyticsPage = lazy(() => import('./pages/AnalyticsPage').then((m) => ({ default: m.AnalyticsPage })))
const DevicesPage = lazy(() => import('./pages/DevicesPage').then((m) => ({ default: m.DevicesPage })))
const ImportPage = lazy(() => import('./pages/ImportPage').then((m) => ({ default: m.ImportPage })))
const AccessHistoryPage = lazy(() => import('./pages/AccessHistoryPage').then((m) => ({ default: m.AccessHistoryPage })))
const IncidencesPage = lazy(() => import('./pages/IncidencesPage').then((m) => ({ default: m.IncidencesPage })))
const CompliancePage = lazy(() => import('./pages/CompliancePage').then((m) => ({ default: m.CompliancePage })))
const ShiftsPage = lazy(() => import('./pages/ShiftsPage').then((m) => ({ default: m.ShiftsPage })))
const KiosksPage = lazy(() => import('./pages/KiosksPage').then((m) => ({ default: m.KiosksPage })))
const KioskDisplayPage = lazy(() => import('./pages/KioskDisplayPage').then((m) => ({ default: m.KioskDisplayPage })))
const KioskCheckPage = lazy(() => import('./pages/KioskCheckPage').then((m) => ({ default: m.KioskCheckPage })))
const AuditPage = lazy(() => import('./pages/AuditPage').then((m) => ({ default: m.AuditPage })))
const GroupPage = lazy(() => import('./pages/GroupPage').then((m) => ({ default: m.GroupPage })))
const HrPage = lazy(() => import('./pages/HrPage').then((m) => ({ default: m.HrPage })))
const MySpacePage = lazy(() => import('./pages/MySpacePage').then((m) => ({ default: m.MySpacePage })))

function Lazy({ children }: { children: React.ReactNode }) {
  return <Suspense fallback={<Spinner />}>{children}</Suspense>
}

/** El super administrador no tiene datos operativos de empresa: su inicio es el panel de la plataforma. */
function Home() {
  const { hasRole, user } = useAuth()
  if (hasRole('SuperAdmin')) return <Navigate to="/plataforma" replace />
  // Administrador de grupo: al abrir la sesión cae en el panel del grupo; después puede usar el Inicio de su propia operación.
  if (user?.isGroupMode && !sessionStorage.getItem('dessti:group-landed')) {
    sessionStorage.setItem('dessti:group-landed', '1')
    return <Navigate to="/grupo" replace />
  }
  return <DashboardPage />
}

export function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/olvide-contrasena" element={<ForgotPasswordPage />} />
      <Route path="/restablecer" element={<ResetPasswordPage />} />
      {/* Aviso de privacidad: público, lo revisan las tiendas de aplicaciones y los usuarios sin sesión. */}
      <Route path="/privacidad" element={<PrivacyPage />} />
      {/* Pantalla de la tableta: sin usuario, se autentica con su token de vinculación. */}
      <Route path="/kiosco" element={<Lazy><KioskDisplayPage /></Lazy>} />
      <Route element={<RequireAuth />}>
        <Route element={<AppShell />}>
          <Route index element={<Home />} />

          <Route element={<RequireRole roles={['SuperAdmin']} />}>
            <Route path="plataforma" element={<Lazy><PlatformDashboardPage /></Lazy>} />
            <Route path="plataforma/empresas" element={<Lazy><TenantsPage /></Lazy>} />
            <Route path="plataforma/monitoreo" element={<Lazy><PlatformMonitorPage /></Lazy>} />
            <Route path="plataforma/anuncios" element={<Lazy><PlatformAnnouncementsPage /></Lazy>} />
            <Route path="plataforma/bitacora" element={<Lazy><PlatformAuditPage /></Lazy>} />
            <Route path="plataforma/ajustes" element={<Lazy><PlatformSettingsPage /></Lazy>} />
          </Route>

          <Route element={<RequireRole roles={['GroupAdmin']} />}>
            <Route path="grupo" element={<Lazy><GroupPage /></Lazy>} />
          </Route>

          <Route element={<RequireRole roles={['Admin', 'Supervisor', 'Employee']} />}>
            <Route path="asistencia" element={<Lazy><AttendancePage /></Lazy>} />
            <Route path="accesos" element={<Lazy><AccessHistoryPage /></Lazy>} />
            <Route path="incidencias" element={<Lazy><IncidencesPage /></Lazy>} />
            <Route path="checar" element={<Lazy><KioskCheckPage /></Lazy>} />
            <Route path="mi-espacio" element={<Lazy><MySpacePage /></Lazy>} />
          </Route>

          <Route element={<RequireRole roles={['Admin', 'Supervisor']} />}>
            <Route path="empleados" element={<Lazy><EmployeesPage /></Lazy>} />
            <Route path="politicas" element={<Lazy><PoliciesPage /></Lazy>} />
            <Route path="sedes" element={<Lazy><SitesPage /></Lazy>} />
            <Route path="festivos" element={<Lazy><HolidaysPage /></Lazy>} />
          </Route>

          <Route element={<RequireRole roles={['Admin', 'Supervisor']} />}>
            <Route path="dispositivos" element={<Lazy><DevicesPage /></Lazy>} />
            <Route path="indicadores" element={<Lazy><AnalyticsPage /></Lazy>} />
            <Route path="cumplimiento" element={<Lazy><CompliancePage /></Lazy>} />
            <Route path="turnos" element={<Lazy><ShiftsPage /></Lazy>} />
          </Route>

          <Route element={<RequireRole roles={['Admin']} />}>
            <Route path="parametros" element={<Lazy><BrandingPage /></Lazy>} />
            <Route path="empresa" element={<Navigate to="/parametros" replace />} />
            <Route path="carga-masiva" element={<Lazy><ImportPage /></Lazy>} />
            <Route path="kioscos" element={<Lazy><KiosksPage /></Lazy>} />
            <Route path="auditoria" element={<Lazy><AuditPage /></Lazy>} />
            <Route path="rh" element={<Lazy><HrPage /></Lazy>} />
          </Route>

          <Route
            path="*"
            element={
              <div className="py-16 text-center">
                <p className="text-lg font-semibold text-slate-700">Página no encontrada</p>
              </div>
            }
          />
        </Route>
      </Route>
    </Routes>
  )
}
