import clsx from 'clsx'
import {
  ArrowRight,
  Eye,
  EyeOff,
  Fingerprint,
  KeyRound,
  Lock,
  Mail,
  MapPinCheck,
  ShieldCheck,
  Sparkles,
} from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { Link, Navigate, useLocation, useNavigate } from 'react-router'
import { ApiError } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { BrandLogo } from '../components/BrandLogo'
import { BrandWaves, CircuitGlobe } from '../components/LoginVisuals'
import { Button } from '../components/ui'
import { DESSTI_LOGO } from '../lib/branding'
import { useDesstiBranding, useNow } from '../lib/hooks'
import { useTheme } from '../lib/theme'
import { themeOptions } from '../components/ThemeControls'

const highlights = [
  { icon: Fingerprint, title: 'Registro en un toque', text: 'Entrada, comida y salida desde cualquier dispositivo.' },
  { icon: MapPinCheck, title: 'Validación por ubicación', text: 'Geocercas por sede para asegurar que el registro es real.' },
  { icon: Sparkles, title: 'Reportes al instante', text: 'Puntualidad, retardos y faltas calculados automáticamente.' },
]

const trustChips = ['Conexión cifrada', 'Datos aislados por empresa', 'Registros sellados']

/** Cambio de tema discreto en la esquina del formulario. */
function ThemeToggle() {
  const { mode, setMode } = useTheme()
  return (
    <div role="radiogroup" aria-label="Tema de la interfaz" className="flex gap-0.5 rounded-full bg-white/80 p-1 shadow-sm ring-1 ring-slate-200 backdrop-blur">
      {themeOptions.map(({ value, label, hint, icon: Icon }) => (
        <button
          key={value}
          type="button"
          role="radio"
          aria-checked={mode === value}
          aria-label={`Tema ${label.toLowerCase()}: ${hint}`}
          title={`${label}: ${hint}`}
          onClick={() => setMode(value)}
          className={clsx(
            'grid size-8 place-items-center rounded-full transition-all',
            mode === value ? 'bg-brand-900 text-white shadow' : 'text-slate-500 hover:text-slate-900',
          )}
        >
          <Icon className="size-4" aria-hidden="true" />
        </button>
      ))}
    </div>
  )
}

/** Reloj en vivo del panel: refuerza que el registro es al segundo. */
function LiveClock() {
  const now = useNow(1000)
  const time = now.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false })
  const date = now.toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })
  return (
    <div className="glass inline-flex items-center gap-4 rounded-2xl px-5 py-3.5">
      <span className="relative flex size-2.5">
        <span className="absolute inset-0 animate-ping rounded-full bg-accent-400 opacity-70" />
        <span className="relative size-2.5 rounded-full bg-accent-400" />
      </span>
      <div>
        <p className="font-mono text-2xl font-semibold tabular-nums tracking-wider text-white" aria-live="off">
          {time}
        </p>
        <p className="text-xs capitalize text-white/60">{date}</p>
      </div>
    </div>
  )
}

const inputClass =
  'block h-12 w-full rounded-xl border border-slate-300 bg-slate-50 text-base text-slate-900 transition-all placeholder:text-slate-400 focus:border-accent-500 focus:bg-white focus:outline-none focus:ring-4 focus:ring-accent-500/15'

export function LoginPage() {
  const { status, user, login, verifyTwoFactor } = useAuth()
  const [challenge, setChallenge] = useState<string | null>(null)
  const [code, setCode] = useState('')
  const brandRoot = useDesstiBranding()
  const navigate = useNavigate()
  const location = useLocation()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)

  const requested = (location.state as { from?: string } | null)?.from
  const home = user?.roles.includes('SuperAdmin') ? '/plataforma' : '/'

  if (status === 'authenticated') return <Navigate to={requested ?? home} replace />

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setSubmitting(true)
    try {
      if (challenge) {
        await verifyTwoFactor(challenge, code.trim())
      } else {
        // Se leen del formulario: el autocompletado del navegador llena los campos sin avisar a React.
        const form = new FormData(event.currentTarget as HTMLFormElement)
        const emailValue = String(form.get('email') ?? email).trim()
        const passwordValue = String(form.get('password') ?? password)
        const pending = await login(emailValue, passwordValue)
        if (pending) {
          // Segundo factor: se pide el código de la app autenticadora.
          setChallenge(pending)
          setPassword('')
          return
        }
      }
      // Siempre al inicio de su rol: la ruta pedida antes pudo ser de otra sesión y no corresponderle.
      void navigate('/', { replace: true })
    } catch (err) {
      if (err instanceof ApiError && err.code === 'auth.two_factor_expired') {
        setChallenge(null)
        setCode('')
      }
      if (err instanceof ApiError && err.status === 429) {
        setError('Demasiados intentos. Espera un minuto e inténtalo de nuevo.')
      } else if (err instanceof ApiError) {
        setError(err.message)
      } else {
        setError('No se pudo conectar con el servidor. Revisa tu conexión.')
      }
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <div ref={brandRoot} className="grid min-h-dvh lg:grid-cols-[1.1fr_1fr]">
      {/* Panel de marca: siempre oscuro, con colores fijos para que se lea igual en tema claro y oscuro. */}
      <aside className="relative hidden overflow-hidden bg-brand-950 p-12 text-white lg:flex lg:flex-col lg:justify-between xl:p-14">
        <div className="absolute inset-0 bg-[radial-gradient(ellipse_at_top_right,rgb(255_255_255/0.08),transparent_55%)]" aria-hidden="true" />
        <div className="grid-tech absolute inset-0" aria-hidden="true" />
        <div className="absolute -right-32 -top-32 size-[34rem] animate-aurora rounded-full bg-accent-500/25 blur-3xl" aria-hidden="true" />
        <div className="absolute -bottom-40 -left-24 size-[34rem] animate-aurora rounded-full bg-violet-glow/30 blur-3xl [animation-delay:-8s]" aria-hidden="true" />
        <CircuitGlobe className="pointer-events-none absolute -right-44 top-1/2 size-[40rem] -translate-y-1/2 opacity-70 xl:-right-28" />
        <BrandWaves className="absolute inset-x-0 bottom-0 h-56" />
        <div className="scan-line pointer-events-none absolute inset-x-0 top-0 h-px bg-gradient-to-r from-transparent via-accent-400/70 to-transparent" aria-hidden="true" />

        <div className="relative flex items-center justify-between gap-4">
          <div className="flex items-center gap-3">
            <span className="relative grid size-12 shrink-0 place-items-center overflow-hidden rounded-2xl bg-[#fff] shadow-lg ring-1 ring-white/30">
              <img src={DESSTI_LOGO} alt="" className="size-full origin-[50%_32%] scale-[1.45] object-cover" />
            </span>
            <div>
              <p className="text-xl font-bold leading-tight tracking-tight">
                Dessti<span className="text-accent-400">Accesos</span>
              </p>
              <p className="text-xs text-white/60">por Dess-Ti · Soluciones tecnológicas a la medida</p>
            </div>
          </div>
          <span className="glass hidden items-center gap-2 rounded-full px-3 py-1.5 text-xs font-medium text-white/80 xl:inline-flex">
            <span className="size-2 rounded-full bg-emerald-400 shadow-[0_0_10px_2px_rgb(52_211_153/0.6)]" aria-hidden="true" />
            Sistema en línea
          </span>
        </div>

        <div className="relative max-w-xl">
          <p className="mb-4 inline-flex animate-fade-up items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-xs font-semibold uppercase tracking-[0.2em] text-accent-400">
            <span className="size-1.5 rounded-full bg-accent-400" aria-hidden="true" />
            Control de asistencia
          </p>
          <h2 className="animate-fade-up text-5xl font-extrabold leading-[1.08] tracking-tight [animation-delay:60ms]">
            Tu equipo, <span className="text-gradient">siempre a tiempo.</span>
          </h2>
          <p className="mt-5 max-w-md animate-fade-up text-lg leading-relaxed text-white/75 [animation-delay:120ms]">
            Control de accesos y asistencia con la precisión que tu empresa necesita y la sencillez que tu gente merece.
          </p>
          <ul className="mt-9 max-w-md space-y-3">
            {highlights.map(({ icon: Icon, title, text }, index) => (
              <li
                key={title}
                className="glass group flex animate-fade-up items-start gap-4 rounded-2xl p-4 transition-all duration-300 hover:translate-x-1 hover:border-accent-400/40 hover:bg-white/12"
                style={{ animationDelay: `${240 + index * 120}ms` }}
              >
                <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-accent-400/15 text-accent-400 ring-1 ring-accent-400/30 transition-shadow group-hover:shadow-[0_0_18px_2px_var(--color-accent-400)]">
                  <Icon className="size-5" aria-hidden="true" />
                </span>
                <div>
                  <p className="font-semibold text-white">{title}</p>
                  <p className="text-sm text-white/65">{text}</p>
                </div>
              </li>
            ))}
          </ul>
        </div>

        <div className="relative space-y-4">
          <LiveClock />
          <div className="flex flex-wrap items-center gap-2">
            <ShieldCheck className="size-4 text-accent-400" aria-hidden="true" />
            {trustChips.map((chip) => (
              <span key={chip} className="rounded-full border border-white/15 bg-white/5 px-2.5 py-1 text-xs text-white/75">
                {chip}
              </span>
            ))}
          </div>
        </div>
      </aside>

      <main className="relative grid place-items-center overflow-hidden bg-slate-50 px-5 py-12 sm:px-8">
        <div className="dot-grid absolute inset-0" aria-hidden="true" />
        <div className="absolute -right-24 -top-24 size-80 rounded-full bg-accent-500/15 blur-3xl" aria-hidden="true" />
        <div className="absolute -bottom-32 -left-24 size-80 rounded-full bg-violet-glow/10 blur-3xl" aria-hidden="true" />

        <div className="absolute right-4 top-4 sm:right-6 sm:top-6">
          <ThemeToggle />
        </div>

        <div className="relative w-full max-w-md animate-fade-up">
          <div className="rounded-[2rem] bg-white/80 p-7 shadow-[0_30px_80px_-30px_rgb(2_6_23/0.45)] ring-1 ring-slate-200 backdrop-blur-xl sm:p-10">
            {/* Logo sobre una placa blanca con anillo luminoso: se ve igual en tema claro y oscuro. */}
            <div className="relative mx-auto mb-8 w-fit">
              <div className="absolute -inset-6 rounded-full bg-accent-500/20 blur-2xl" aria-hidden="true" />
              <div className="relative overflow-hidden rounded-[1.75rem] p-[2px]">
                <div className="logo-ring absolute inset-[-60%]" aria-hidden="true" />
                <div className="relative rounded-[1.65rem] bg-[#fff] p-2.5">
                  <BrandLogo className="size-32 sm:size-36" />
                </div>
              </div>
            </div>

            <div className="text-center">
              <p className="mx-auto mb-3 inline-flex items-center gap-1.5 rounded-full bg-accent-50 px-3 py-1 text-xs font-semibold text-accent-700 ring-1 ring-accent-500/20">
                <Lock className="size-3.5" aria-hidden="true" />
                Acceso seguro
              </p>
              <h1 className="text-3xl font-extrabold tracking-tight text-brand-900">Bienvenido</h1>
              <p className="mt-1.5 text-slate-500">{challenge ? 'Un paso más para entrar.' : 'Ingresa con tu cuenta para continuar.'}</p>
            </div>

            {challenge ? (
              <form onSubmit={(event) => void onSubmit(event)} className="mt-8 space-y-5" noValidate>
                <div className="flex items-start gap-3 rounded-2xl bg-accent-50 px-4 py-3 text-sm text-brand-900 ring-1 ring-accent-500/20">
                  <KeyRound className="mt-0.5 size-5 shrink-0 text-accent-700" aria-hidden="true" />
                  <p>Tu cuenta tiene verificación en dos pasos. Escribe el código de 6 dígitos de tu app autenticadora (o uno de tus códigos de recuperación).</p>
                </div>
                <div>
                  <label htmlFor="code" className="mb-1.5 block text-sm font-medium text-slate-700">
                    Código de verificación
                  </label>
                  <input
                    id="code"
                    name="one-time-code"
                    autoComplete="one-time-code"
                    inputMode="numeric"
                    autoFocus
                    maxLength={20}
                    value={code}
                    onChange={(event) => setCode(event.target.value)}
                    className={clsx(inputClass, 'h-14 px-4 text-center font-mono text-2xl tracking-[0.4em]')}
                    placeholder="000000"
                  />
                </div>
                {error && (
                  <p role="alert" className="animate-pop rounded-xl bg-red-50 px-4 py-3 text-sm text-red-700 ring-1 ring-red-200">
                    {error}
                  </p>
                )}
                <Button type="submit" className="shine h-12 w-full rounded-xl text-base shadow-glow" loading={submitting} disabled={code.trim().length < 6}>
                  Verificar y entrar
                  <ArrowRight className="size-4" aria-hidden="true" />
                </Button>
                <button
                  type="button"
                  onClick={() => {
                    setChallenge(null)
                    setCode('')
                    setError(null)
                  }}
                  className="w-full text-sm font-medium text-slate-500 hover:text-slate-800"
                >
                  Usar otra cuenta
                </button>
              </form>
            ) : (
              <form onSubmit={(event) => void onSubmit(event)} className="mt-8 space-y-5" noValidate>
                <div>
                  <label htmlFor="email" className="mb-1.5 block text-sm font-medium text-slate-700">
                    Correo electrónico
                  </label>
                  <div className="group relative">
                    <Mail className="pointer-events-none absolute left-4 top-1/2 size-5 -translate-y-1/2 text-slate-400 transition-colors group-focus-within:text-accent-500" aria-hidden="true" />
                    <input
                      id="email"
                      type="email"
                      name="email"
                      autoComplete="username"
                      inputMode="email"
                      required
                      value={email}
                      onChange={(event) => setEmail(event.target.value)}
                      className={clsx(inputClass, 'pl-12 pr-4')}
                      placeholder="nombre@empresa.com"
                    />
                  </div>
                </div>
                <div>
                  <div className="mb-1.5 flex items-center justify-between">
                    <label htmlFor="password" className="block text-sm font-medium text-slate-700">
                      Contraseña
                    </label>
                    <Link to="/olvide-contrasena" className="text-sm font-medium text-accent-700 hover:underline">
                      ¿Olvidaste tu contraseña?
                    </Link>
                  </div>
                  <div className="group relative">
                    <Lock className="pointer-events-none absolute left-4 top-1/2 size-5 -translate-y-1/2 text-slate-400 transition-colors group-focus-within:text-accent-500" aria-hidden="true" />
                    <input
                      id="password"
                      type={showPassword ? 'text' : 'password'}
                      name="password"
                      autoComplete="current-password"
                      required
                      value={password}
                      onChange={(event) => setPassword(event.target.value)}
                      className={clsx(inputClass, 'pl-12 pr-12')}
                    />
                    <button
                      type="button"
                      onClick={() => setShowPassword((visible) => !visible)}
                      aria-label={showPassword ? 'Ocultar contraseña' : 'Mostrar contraseña'}
                      aria-pressed={showPassword}
                      className="absolute right-1.5 top-1/2 grid size-9 -translate-y-1/2 place-items-center rounded-lg text-slate-500 hover:bg-slate-100 hover:text-slate-800"
                    >
                      {showPassword ? <EyeOff className="size-5" aria-hidden="true" /> : <Eye className="size-5" aria-hidden="true" />}
                    </button>
                  </div>
                </div>

                {error && (
                  <p role="alert" className="animate-pop rounded-xl bg-red-50 px-4 py-3 text-sm text-red-700 ring-1 ring-red-200">
                    {error}
                  </p>
                )}

                <Button type="submit" className="shine h-12 w-full rounded-xl text-base shadow-glow" loading={submitting}>
                  Entrar
                  <ArrowRight className="size-4" aria-hidden="true" />
                </Button>
              </form>
            )}

            <p className="mt-7 flex items-center justify-center gap-2 border-t border-slate-200 pt-5 text-xs text-slate-500">
              <ShieldCheck className="size-4 text-accent-600" aria-hidden="true" />
              Protegido con cifrado y verificación en dos pasos.
            </p>
          </div>

          <p className="mt-6 text-center text-xs text-slate-500">
            © {new Date().getFullYear()} Dess-Ti · Soluciones tecnológicas a la medida ·{' '}
            <Link to="/privacidad" className="font-medium text-accent-700 hover:underline">
              Aviso de privacidad
            </Link>
          </p>
        </div>
      </main>
    </div>
  )
}
