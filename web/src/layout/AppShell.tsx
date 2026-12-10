import clsx from 'clsx'
import {
  Activity,
  BarChart3,
  Megaphone,
  Settings2,
  Building2,
  CalendarDays,
  ClipboardList,
  CalendarRange,
  FileCheck2,
  FileUp,
  History,
  QrCode,
  Scale,
  ScrollText,
  MonitorSmartphone,
  LayoutDashboard,
  LogOut,
  MapPin,
  MoreHorizontal,
  Palette,
  PartyPopper,
  Users,
  X,
} from 'lucide-react'
import { lazy, Suspense, useEffect, useState, type ComponentType } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router'
import { useBranding, useLogoUrl, usePendingIncidences, usePlatformAlerts } from '../api/queries'
import { AnnouncementBanner } from '../components/AnnouncementBanner'
import { SubscriptionBanner } from '../components/SubscriptionBanner'
import { ErrorBoundary } from '../components/ErrorBoundary'
import { PhotoEditorModal } from '../components/PhotoEditorModal'
import type { Role } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { ChangePasswordModal } from '../components/ChangePasswordModal'

import { BrandWaves } from '../components/LoginVisuals'
import { applyBranding, DESSTI_ACCENT, DESSTI_LOGO, DESSTI_PRIMARY, resetBranding } from '../lib/branding'
import { useFavicon } from '../lib/hooks'
import { RealtimeProvider } from '../lib/realtime'
import { AccountMenu, MutationActivityBar, TopBar, type AccountInfo, type BellInfo } from './TopBar'

// El modal del segundo factor incluye el generador de QR: solo se descarga si alguien lo abre.
const TwoFactorModal = lazy(() => import('../components/TwoFactorModal').then((m) => ({ default: m.TwoFactorModal })))

interface NavItem {
  to: string
  label: string
  short?: string
  icon: ComponentType<{ className?: string }>
  roles: Role[]
  end?: boolean
  /** Texto para quien solo es empleado (mismo lenguaje que el sistema original: Registro, Hist. accesos…). */
  employeeLabel?: string
}

const navigation: NavItem[] = [
  { to: '/plataforma', label: 'Panel', icon: LayoutDashboard, roles: ['SuperAdmin'], end: true },
  { to: '/plataforma/empresas', label: 'Empresas', icon: Building2, roles: ['SuperAdmin'] },
  { to: '/plataforma/monitoreo', label: 'Monitoreo', icon: Activity, roles: ['SuperAdmin'] },
  { to: '/plataforma/anuncios', label: 'Anuncios', icon: Megaphone, roles: ['SuperAdmin'] },
  { to: '/plataforma/bitacora', label: 'Bitácora', icon: ScrollText, roles: ['SuperAdmin'] },
  { to: '/plataforma/ajustes', label: 'Ajustes', icon: Settings2, roles: ['SuperAdmin'] },
  { to: '/', label: 'Inicio', employeeLabel: 'Registro', icon: LayoutDashboard, roles: ['Admin', 'Supervisor', 'Employee'], end: true },
  { to: '/accesos', label: 'Accesos', employeeLabel: 'Hist. accesos', short: 'Accesos', icon: History, roles: ['Admin', 'Supervisor', 'Employee'] },
  { to: '/asistencia', label: 'Asistencia', employeeLabel: 'Hist. asistencia', short: 'Asistencia', icon: CalendarDays, roles: ['Admin', 'Supervisor', 'Employee'] },
  { to: '/incidencias', label: 'Incidencias', short: 'Incidencias', icon: FileCheck2, roles: ['Admin', 'Supervisor', 'Employee'] },
  { to: '/cumplimiento', label: 'Cumplimiento LFT', short: 'LFT', icon: Scale, roles: ['Admin', 'Supervisor'] },
  { to: '/indicadores', label: 'Indicadores', icon: BarChart3, roles: ['Admin', 'Supervisor'] },
  { to: '/turnos', label: 'Rol de turnos', short: 'Turnos', icon: CalendarRange, roles: ['Admin', 'Supervisor'] },
  { to: '/empleados', label: 'Empleados', icon: Users, roles: ['Admin', 'Supervisor'] },
  { to: '/politicas', label: 'Políticas', icon: ClipboardList, roles: ['Admin', 'Supervisor'] },
  { to: '/sedes', label: 'Sedes', icon: MapPin, roles: ['Admin', 'Supervisor'] },
  { to: '/festivos', label: 'Días festivos', short: 'Festivos', icon: PartyPopper, roles: ['Admin', 'Supervisor'] },
  { to: '/dispositivos', label: 'Dispositivos', icon: MonitorSmartphone, roles: ['Admin', 'Supervisor'] },
  { to: '/carga-masiva', label: 'Carga masiva', short: 'Carga', icon: FileUp, roles: ['Admin'] },
  { to: '/kioscos', label: 'Kioscos QR', short: 'Kioscos', icon: QrCode, roles: ['Admin'] },
  { to: '/auditoria', label: 'Auditoría', icon: ScrollText, roles: ['Admin'] },
  { to: '/parametros', label: 'Parámetros', short: 'Parámetros', icon: Palette, roles: ['Admin'] },
]

const roleLabels: Record<Role, string> = {
  SuperAdmin: 'Super administrador',
  Admin: 'Administrador',
  Supervisor: 'Supervisor',
  Employee: 'Empleado',
}

/** Pantalla actual según la ruta: gana la entrada de menú más específica. */
function currentTitle(items: NavItem[], pathname: string): string {
  let best: NavItem | undefined
  for (const item of items) {
    const matches = item.end || item.to === '/' ? pathname === item.to : pathname === item.to || pathname.startsWith(`${item.to}/`)
    if (matches && (!best || item.to.length > best.to.length)) best = item
  }
  return best?.label ?? 'Dessti Accesos'
}

export function AppShell() {
  const { user, logout, hasRole } = useAuth()
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [passwordOpen, setPasswordOpen] = useState(false)
  const [twoFactorOpen, setTwoFactorOpen] = useState(false)
  const [photoOpen, setPhotoOpen] = useState(false)
  const location = useLocation()

  // El cajón se cierra al navegar.
  useEffect(() => setDrawerOpen(false), [location.pathname])

  // Identidad de la empresa: sus colores tiñen toda la interfaz; el super administrador ve la de Dessti.
  const isTenantUser = Boolean(user) && !hasRole('SuperAdmin') && !user?.mustChangePassword
  const branding = useBranding(isTenantUser)
  const logoUrl = useLogoUrl(isTenantUser ? branding.data?.logoVersion : null)
  const pendingIncidences = usePendingIncidences(isTenantUser && hasRole('Admin', 'Supervisor'))
  const pendingCount = pendingIncidences.data?.count ?? 0
  const isSuperAdmin = Boolean(user) && hasRole('SuperAdmin')
  const alerts = usePlatformAlerts(isSuperAdmin)
  // Solo los avisos urgentes y por revisar encienden la campana; los informativos se ven en el panel.
  const alertCount = alerts.data?.filter((a) => a.severity !== 'Info').length ?? 0
  const bell: BellInfo | null = isSuperAdmin
    ? {
      href: '/plataforma#avisos',
      count: alertCount,
      label: (n) => `${n} ${n === 1 ? 'aviso' : 'avisos'} de la plataforma`,
      emptyLabel: 'Sin avisos de la plataforma',
    }
    : isTenantUser && hasRole('Admin', 'Supervisor')
      ? {
        href: '/incidencias',
        count: pendingCount,
        label: (n) => `${n} ${n === 1 ? 'incidencia' : 'incidencias'} por aprobar`,
        emptyLabel: 'Incidencias: nada por aprobar',
      }
      : null
  // El logo de la empresa también es el ícono de la pestaña del navegador.
  useFavicon(logoUrl)
  // El super administrador trabaja con la identidad de Dess-Ti; cada empresa, con la suya.
  const isPlatformUser = hasRole('SuperAdmin')
  useEffect(() => {
    if (isPlatformUser) {
      applyBranding(DESSTI_PRIMARY, DESSTI_ACCENT)
      return () => resetBranding()
    }
    if (!branding.data) return
    applyBranding(branding.data.primaryColor, branding.data.accentColor)
    return () => resetBranding()
  }, [branding.data, isPlatformUser])

  // Contraseña temporal: no se muestra nada de la aplicación hasta que la persona cree una propia.
  if (user?.mustChangePassword) {
    return (
      <div className="relative grid min-h-dvh place-items-center overflow-hidden bg-brand-950">
        <div className="grid-tech absolute inset-0" aria-hidden="true" />
        <div className="absolute -right-24 -top-24 size-96 animate-aurora rounded-full bg-accent-500/25 blur-3xl" aria-hidden="true" />
        <ChangePasswordModal open forced onClose={() => undefined} />
      </div>
    )
  }

  const onlyEmployee = !hasRole('SuperAdmin', 'Admin', 'Supervisor')
  const items = navigation
    .filter((item) => hasRole(...item.roles))
    .map((item) => (onlyEmployee && item.employeeLabel ? { ...item, label: item.employeeLabel, short: item.employeeLabel.replace('Hist. ', '') } : item))
  const needsMore = items.length > 5
  const tabs = needsMore ? items.slice(0, 4) : items
  const displayName = user?.fullName ?? user?.email ?? ''
  const roleText = user?.roles.map((role) => roleLabels[role]).join(', ') ?? ''
  const workspace = user?.tenantName ?? 'Plataforma'
  const account: AccountInfo = {
    displayName,
    email: user?.email ?? '',
    roleText,
    workspace,
    employeeId: user?.employeeId ?? null,
    photoVersion: user?.photoVersion ?? null,
  }
  const accountActions = {
    account,
    onChangePhoto: () => setPhotoOpen(true),
    onChangePassword: () => setPasswordOpen(true),
    onTwoFactor: () => setTwoFactorOpen(true),
    onLogout: () => void logout(),
  }

  const sidebar = (
    <nav aria-label="Principal" className="relative flex h-full flex-col overflow-hidden bg-brand-950 text-white">
      <div className="pointer-events-none absolute -left-16 -top-16 size-64 rounded-full bg-accent-500/20 blur-3xl" aria-hidden="true" />
      <div className="pointer-events-none absolute -bottom-24 -right-16 size-64 rounded-full bg-violet-glow/20 blur-3xl" aria-hidden="true" />

      <div className="grid-tech pointer-events-none absolute inset-0 opacity-40" aria-hidden="true" />
      <BrandWaves className="absolute inset-x-0 bottom-0 h-40 opacity-40" />

      <div className="relative flex h-20 items-center gap-3 px-5">
        {/* Placa blanca: el logo de la empresa (o el de Dess-Ti) se ve igual en tema claro y oscuro. */}
        <span className="relative grid size-11 shrink-0 place-items-center overflow-hidden rounded-xl bg-[#fff] shadow-lg ring-1 ring-white/30">
          {logoUrl ? (
            <img src={logoUrl} alt={`Logo de ${workspace}`} className="max-h-full max-w-full object-contain p-1" />
          ) : (
            <img src={DESSTI_LOGO} alt="Dess-Ti" className="size-full origin-[50%_32%] scale-[1.45] object-cover" />
          )}
        </span>
        <div className="min-w-0">
          <p className="text-base font-bold leading-tight tracking-tight">
            Dessti<span className="text-accent-400">Accesos</span>
          </p>
          <p className="truncate text-xs text-slate-400" title={workspace}>
            {workspace}
          </p>
        </div>
      </div>

      <ul className="relative flex-1 space-y-1 overflow-y-auto px-3 py-2">
        {items.map(({ to, label, icon: Icon, end }) => (
          <li key={to}>
            <NavLink
              to={to}
              end={end ?? false}
              className={({ isActive }) =>
                clsx(
                  'group relative flex items-center gap-3 rounded-xl px-3 py-2.5 text-sm font-medium transition-all',
                  isActive ? 'bg-white/10 text-white shadow-inner' : 'text-slate-400 hover:bg-white/5 hover:text-white',
                )
              }
            >
              {({ isActive }) => (
                <>
                  <span
                    className={clsx(
                      'absolute left-0 top-1/2 h-5 w-1 -translate-y-1/2 rounded-r-full bg-accent-400 transition-opacity',
                      isActive ? 'opacity-100' : 'opacity-0',
                    )}
                    aria-hidden="true"
                  />
                  <Icon className={clsx('size-5 shrink-0 transition-colors', isActive && 'text-accent-400')} />
                  {label}
                  {to === '/incidencias' && pendingCount > 0 && (
                    <span className="ml-auto grid min-w-5 place-items-center rounded-full bg-red-500 px-1.5 text-[11px] font-bold text-white" aria-label={`${pendingCount} por aprobar`}>
                      {pendingCount}
                    </span>
                  )}
                </>
              )}
            </NavLink>
          </li>
        ))}
      </ul>

      {/* La cuenta vive arriba a la derecha; aquí solo queda la firma del producto. */}
      <div className="relative border-t border-white/10 px-5 py-4">
        <p className="flex items-center gap-2 text-[11px] text-slate-400">
          <span className="relative flex size-2">
            <span className="absolute inset-0 animate-ping rounded-full bg-accent-400 opacity-60" />
            <span className="relative size-2 rounded-full bg-accent-400" />
          </span>
          Registro electrónico protegido
        </p>
      </div>
    </nav>
  )

  return (
    <RealtimeProvider enabled={isTenantUser}>
      <MutationActivityBar />
      <div className="min-h-dvh lg:grid lg:grid-cols-[17rem_1fr]">
        <a
          href="#contenido"
          className="sr-only focus:not-sr-only focus:fixed focus:left-3 focus:top-3 focus:z-50 focus:rounded-md focus:bg-white focus:px-3 focus:py-2"
        >
          Saltar al contenido
        </a>

        <aside className="hidden lg:block">
          <div className="sticky top-0 h-dvh">{sidebar}</div>
        </aside>

        {/* Móvil: barra superior compacta */}
        <header className="sticky top-0 z-30 flex h-14 items-center justify-between bg-brand-950 px-4 text-white lg:hidden">
          <span className="flex items-center gap-2 font-bold tracking-tight">
            <span className="grid size-8 place-items-center overflow-hidden rounded-lg bg-[#fff] ring-1 ring-white/30">
              {logoUrl ? (
                <img src={logoUrl} alt="" className="max-h-full max-w-full object-contain p-0.5" />
              ) : (
                <img src={DESSTI_LOGO} alt="" className="size-full origin-[50%_32%] scale-[1.45] object-cover" />
              )}
            </span>
            Dessti<span className="text-accent-400">Accesos</span>
          </span>
          <AccountMenu {...accountActions} variant="avatar" />
        </header>

        <div className="min-w-0">
          <TopBar {...accountActions} title={currentTitle(items, location.pathname)} bell={bell} showRealtime={isTenantUser} />
          <main id="contenido" className="min-w-0 px-4 pb-28 pt-6 sm:px-6 lg:px-10 lg:pb-10 lg:pt-8">
            <div className="mx-auto max-w-6xl">
              <SubscriptionBanner enabled={isTenantUser && hasRole('Admin')} />
              <AnnouncementBanner enabled={isTenantUser} />
            </div>
            <div className="animate-page mx-auto max-w-6xl" key={location.pathname}>
              <ErrorBoundary resetKey={location.pathname}>
                <Outlet />
              </ErrorBoundary>
            </div>
          </main>
        </div>

        {/* Móvil: barra de pestañas inferior, como una app */}
        <nav
          aria-label="Navegación rápida"
          className="fixed inset-x-0 bottom-0 z-30 border-t border-slate-200 bg-white/90 pb-[env(safe-area-inset-bottom)] backdrop-blur-xl lg:hidden"
        >
          <ul className="mx-auto flex max-w-lg items-stretch justify-around">
            {tabs.map(({ to, label, short, icon: Icon, end }) => (
              <li key={to} className="flex-1">
                <NavLink
                  to={to}
                  end={end ?? false}
                  className={({ isActive }) =>
                    clsx(
                      'flex min-h-14 flex-col items-center justify-center gap-0.5 px-1 text-[11px] font-medium transition-colors',
                      isActive ? 'text-accent-700' : 'text-slate-500',
                    )
                  }
                >
                  <Icon className="size-6" />
                  {short ?? label}
                </NavLink>
              </li>
            ))}
            {needsMore && (
              <li className="flex-1">
                <button
                  type="button"
                  onClick={() => setDrawerOpen(true)}
                  className="flex min-h-14 w-full flex-col items-center justify-center gap-0.5 px-1 text-[11px] font-medium text-slate-500"
                >
                  <MoreHorizontal className="size-6" aria-hidden="true" />
                  Más
                </button>
              </li>
            )}
            {!needsMore && (
              <li className="flex-1">
                <button
                  type="button"
                  onClick={() => void logout()}
                  className="flex min-h-14 w-full flex-col items-center justify-center gap-0.5 px-1 text-[11px] font-medium text-slate-500"
                >
                  <LogOut className="size-6" aria-hidden="true" />
                  Salir
                </button>
              </li>
            )}
          </ul>
        </nav>

        <ChangePasswordModal open={passwordOpen} onClose={() => setPasswordOpen(false)} />
        {photoOpen && user?.employeeId && (
          <PhotoEditorModal open employeeId={user.employeeId} name={displayName} photoVersion={user.photoVersion} onClose={() => setPhotoOpen(false)} />
        )}
        {twoFactorOpen && (
          <Suspense fallback={null}>
            <TwoFactorModal open onClose={() => setTwoFactorOpen(false)} />
          </Suspense>
        )}

        {drawerOpen && (
          <div className="fixed inset-0 z-40 lg:hidden">
            <button type="button" aria-label="Cerrar menú" className="absolute inset-0 bg-brand-950/60 backdrop-blur-sm" onClick={() => setDrawerOpen(false)} />
            <div className="relative h-full w-72 max-w-[85vw] animate-pop">
              {sidebar}
              <button
                type="button"
                onClick={() => setDrawerOpen(false)}
                aria-label="Cerrar menú"
                className="absolute right-3 top-4 rounded-md p-1.5 text-white/70 hover:bg-white/10"
              >
                <X className="size-5" aria-hidden="true" />
              </button>
            </div>
          </div>
        )}
      </div>
    </RealtimeProvider>
  )
}
