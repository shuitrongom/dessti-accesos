import { useQuery } from '@tanstack/react-query'
import clsx from 'clsx'
import { Archive, Check, Eye, KeyRound, Monitor, Moon, Palette, Settings2, ShieldCheck, ShieldOff, Sun, SunMoon, UserRound, type LucideIcon } from 'lucide-react'
import { ThemeScheduleEditor } from '../components/ThemeControls'
import { lazy, Suspense, useState, type ReactNode } from 'react'
import { api } from '../api/client'
import { useSystemHealth } from '../api/queries'
import { useAuth } from '../auth/AuthContext'
import { BrandLogo } from '../components/BrandLogo'
import { ChangePasswordModal } from '../components/ChangePasswordModal'
import { TechHero } from '../components/TechHero'
import { Button, Card, SectionTitle } from '../components/ui'
import { DESSTI_ACCENT, DESSTI_PRIMARY } from '../lib/branding'
import { useTheme, type ThemeMode } from '../lib/theme'

const TwoFactorModal = lazy(() => import('../components/TwoFactorModal').then((m) => ({ default: m.TwoFactorModal })))

const themes: { value: ThemeMode; label: string; hint: string; icon: LucideIcon; preview: string }[] = [
  { value: 'light', label: 'Claro', hint: 'Superficies blancas', icon: Sun, preview: 'bg-[#f8fafc]' },
  { value: 'dark', label: 'Oscuro', hint: 'Ideal de noche', icon: Moon, preview: 'bg-[#0b1422]' },
  { value: 'auto', label: 'Automático', hint: 'Claro de día, oscuro de noche', icon: SunMoon, preview: 'bg-gradient-to-br from-[#f8fafc] from-45% to-[#0b1422] to-55%' },
  { value: 'system', label: 'Sistema', hint: 'Igual que tu equipo', icon: Monitor, preview: 'bg-gradient-to-r from-[#f8fafc] to-[#0b1422]' },
]

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex items-center justify-between gap-4 border-b border-slate-100 py-3 last:border-0">
      <dt className="text-sm text-slate-500">{label}</dt>
      <dd className="min-w-0 truncate text-right text-sm font-semibold text-slate-800">{children}</dd>
    </div>
  )
}

export function PlatformSettingsPage() {
  const { user } = useAuth()
  const { mode, setMode } = useTheme()
  const health = useSystemHealth()
  const twoFactor = useQuery({ queryKey: ['auth', '2fa'], queryFn: () => api<{ enabled: boolean }>('/api/auth/2fa') })
  const [passwordOpen, setPasswordOpen] = useState(false)
  const [twoFactorOpen, setTwoFactorOpen] = useState(false)
  const h = health.data
  const enabled = twoFactor.data?.enabled ?? false

  return (
    <div className="space-y-6">
      <TechHero globe={false}>
        <div className="flex flex-wrap items-center justify-between gap-6">
          <div className="max-w-xl">
            <p className="inline-flex items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-[11px] font-semibold uppercase tracking-[0.2em] text-accent-400">
              <Settings2 className="size-3.5" aria-hidden="true" />
              Ajustes
            </p>
            <h1 className="mt-3 text-2xl font-extrabold tracking-tight sm:text-3xl">Tu cuenta y la plataforma</h1>
            <p className="mt-2 text-sm text-white/70">Seguridad de tu acceso, apariencia e identidad de Dess-Ti.</p>
          </div>
          <div className="relative w-fit">
            <div className="absolute -inset-4 rounded-full bg-accent-500/25 blur-2xl" aria-hidden="true" />
            <div className="relative overflow-hidden rounded-[1.5rem] p-[2px]">
              <div className="logo-ring absolute inset-[-60%]" aria-hidden="true" />
              <div className="relative rounded-[1.4rem] bg-[#fff] p-2">
                <BrandLogo className="size-24" />
              </div>
            </div>
          </div>
        </div>
      </TechHero>

      <div className="grid gap-6 lg:grid-cols-2">
        <Card className="p-5">
          <SectionTitle icon={UserRound} title="Tu cuenta" subtitle="Super administrador de la plataforma." />
          <dl>
            <Row label="Correo">{user?.email ?? '—'}</Row>
            <Row label="Nombre">{user?.fullName ?? '—'}</Row>
            <Row label="Rol">Super administrador</Row>
          </dl>
          <div className="mt-4 flex flex-wrap gap-2">
            <Button variant="secondary" onClick={() => setPasswordOpen(true)}>
              <KeyRound className="size-4" aria-hidden="true" />
              Cambiar contraseña
            </Button>
          </div>
        </Card>

        <Card className="p-5">
          <SectionTitle icon={ShieldCheck} title="Verificación en dos pasos" subtitle="Pide un código de tu celular además de la contraseña." />
          <div
            className={clsx(
              'flex items-start gap-3 rounded-2xl p-4 ring-1',
              enabled ? 'bg-emerald-50 ring-emerald-200' : 'bg-amber-50 ring-amber-200',
            )}
          >
            {enabled ? (
              <ShieldCheck className="mt-0.5 size-5 shrink-0 text-emerald-700" aria-hidden="true" />
            ) : (
              <ShieldOff className="mt-0.5 size-5 shrink-0 text-amber-700" aria-hidden="true" />
            )}
            <div>
              <p className={clsx('font-semibold', enabled ? 'text-emerald-800' : 'text-amber-800')}>
                {twoFactor.isPending ? 'Consultando…' : enabled ? 'Activada' : 'Desactivada'}
              </p>
              <p className="text-sm text-slate-600">
                {enabled
                  ? 'Tu cuenta pide el código de la app autenticadora en cada inicio de sesión.'
                  : 'Tu cuenta controla todas las empresas: te recomendamos activarla.'}
              </p>
            </div>
          </div>
          <Button className="mt-4" variant={enabled ? 'secondary' : 'primary'} onClick={() => setTwoFactorOpen(true)}>
            <ShieldCheck className="size-4" aria-hidden="true" />
            {enabled ? 'Administrar' : 'Activar ahora'}
          </Button>
        </Card>
      </div>

      <Card className="p-5">
        <SectionTitle icon={Palette} title="Apariencia" subtitle="Se guarda en este navegador." />
        <div role="radiogroup" aria-label="Tema de la interfaz" className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          {themes.map(({ value, label, hint, icon: Icon, preview }) => {
            const selected = mode === value
            return (
              <button
                key={value}
                type="button"
                role="radio"
                aria-checked={selected}
                onClick={() => setMode(value)}
                className={clsx(
                  'group relative overflow-hidden rounded-2xl p-3 text-left ring-1 transition-all hover:-translate-y-0.5',
                  selected ? 'bg-accent-50 ring-2 ring-accent-500 shadow-glow' : 'bg-white ring-slate-200 hover:ring-slate-300',
                )}
              >
                {/* Vista previa en miniatura del tema. */}
                <div className={clsx('relative mb-3 h-20 overflow-hidden rounded-xl ring-1 ring-slate-900/10', preview)} aria-hidden="true">
                  <div className="absolute inset-y-0 left-0 w-1/4 bg-[#162a63]" />
                  <div className="absolute left-[30%] right-3 top-3 h-2 rounded-full bg-[#60a5fa]/80" />
                  <div className="absolute left-[30%] right-10 top-7 h-2 rounded-full bg-[#94a3b8]/50" />
                  <div className="absolute bottom-3 left-[30%] h-6 w-1/4 rounded-md bg-[#635bff]/60" />
                </div>
                <span className="flex items-center justify-between gap-2">
                  <span className="flex items-center gap-2 font-semibold text-slate-800">
                    <Icon className="size-4" aria-hidden="true" />
                    {label}
                  </span>
                  {selected && (
                    <span className="grid size-5 place-items-center rounded-full bg-accent-500 text-white">
                      <Check className="size-3.5" aria-hidden="true" />
                    </span>
                  )}
                </span>
                <span className="text-xs text-slate-500">{hint}</span>
              </button>
            )
          })}
        </div>
        <ThemeScheduleEditor className="mt-4 max-w-md" />
      </Card>

      <div className="grid gap-6 lg:grid-cols-2">
        <Card className="p-5">
          <SectionTitle icon={Settings2} title="Configuración del servicio" subtitle="Se define en el servidor (appsettings o variables de entorno)." />
          <dl>
            <Row label="Moneda de cobro">{h?.currency ?? '—'}</Row>
            <Row label="Entorno">{h?.environment ?? '—'}</Row>
            <Row label="Versión">{h?.version ?? '—'}</Row>
            <Row label="Plataforma">{h?.runtime ?? '—'}</Row>
            <Row label="Sistema operativo">{h?.operatingSystem ?? '—'}</Row>
          </dl>
        </Card>

        <Card className="p-5">
          <SectionTitle icon={Eye} title="Identidad de Dess-Ti" subtitle="La ven el inicio de sesión y las pantallas públicas." />
          <div className="flex items-center gap-4">
            <span className="grid size-20 shrink-0 place-items-center overflow-hidden rounded-2xl bg-[#fff] p-1.5 ring-1 ring-slate-200">
              <BrandLogo className="size-full" />
            </span>
            <div className="grid flex-1 gap-2">
              {[
                ['Color principal', DESSTI_PRIMARY],
                ['Color de acento', DESSTI_ACCENT],
              ].map(([label, color]) => (
                <div key={label} className="flex items-center gap-3">
                  <span className="size-8 rounded-lg ring-1 ring-slate-900/10" style={{ background: color }} aria-hidden="true" />
                  <span className="text-sm text-slate-600">{label}</span>
                  <span className="ml-auto font-mono text-xs text-slate-500">{color}</span>
                </div>
              ))}
            </div>
          </div>
          <p className="mt-4 text-xs text-slate-500">
            Cada empresa usa sus propios colores y logo desde su pantalla de Parámetros; estos solo aplican a Dess-Ti.
          </p>
        </Card>
      </div>

      <Card className="p-5">
        <SectionTitle icon={Archive} title="Respaldos y privacidad" />
        <div className="grid gap-4 md:grid-cols-2">
          <div className="rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200/70">
            <p className="font-semibold text-slate-800">Respaldo de la base</p>
            <p className="mt-1 text-sm text-slate-600">
              Programa <code className="rounded bg-slate-100 px-1.5 py-0.5 font-mono text-xs">scripts\backup.ps1</code> en el Programador de tareas del servidor
              para generar copias diarias con rotación.
            </p>
          </div>
          <div className="rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200/70">
            <p className="font-semibold text-slate-800">Lo que la plataforma no ve</p>
            <p className="mt-1 text-sm text-slate-600">
              Como super administrador solo ves totales por empresa. Los nombres, ubicaciones y horarios de los empleados quedan aislados en cada empresa.
            </p>
          </div>
        </div>
      </Card>

      <ChangePasswordModal open={passwordOpen} onClose={() => setPasswordOpen(false)} />
      {twoFactorOpen && (
        <Suspense fallback={null}>
          <TwoFactorModal open onClose={() => setTwoFactorOpen(false)} />
        </Suspense>
      )}
    </div>
  )
}
