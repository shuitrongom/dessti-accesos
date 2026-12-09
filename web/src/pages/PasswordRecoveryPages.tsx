import { ArrowLeft, CheckCircle2, KeyRound, MailCheck } from 'lucide-react'
import { useState, type FormEvent, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ApiError } from '../api/client'
import { useForgotPassword, useResetPassword } from '../api/queries'
import { Button, Field } from '../components/ui'
import { useDesstiBranding } from '../lib/hooks'
import { passwordChecks } from '../lib/password'

/** Marco visual común de las pantallas públicas de recuperación de acceso. */
function AuthCard({ icon, title, description, children }: { icon: ReactNode; title: string; description: string; children: ReactNode }) {
  const brandRoot = useDesstiBranding()
  return (
    <main ref={brandRoot} className="relative grid min-h-dvh place-items-center overflow-hidden bg-brand-950 px-6 py-12">
      <div className="grid-tech absolute inset-0" aria-hidden="true" />
      <div className="absolute -right-32 -top-32 size-[30rem] animate-aurora rounded-full bg-accent-500/25 blur-3xl" aria-hidden="true" />
      <div className="absolute -bottom-40 -left-24 size-[30rem] animate-aurora rounded-full bg-violet-glow/30 blur-3xl [animation-delay:-8s]" aria-hidden="true" />

      <div className="relative w-full max-w-md animate-fade-up rounded-3xl bg-white p-8 shadow-lift sm:p-10">
        <div className="mb-6 flex items-center gap-3">
          <img src="/favicon.svg" alt="" className="size-9" />
          <span className="text-lg font-bold tracking-tight text-brand-900">
            Dessti<span className="text-accent-600">Accesos</span>
          </span>
        </div>
        <span className="grid size-12 place-items-center rounded-2xl bg-accent-100 text-accent-700">{icon}</span>
        <h1 className="mt-4 text-2xl font-extrabold tracking-tight text-brand-900">{title}</h1>
        <p className="mt-1.5 text-sm text-slate-500">{description}</p>
        <div className="mt-6">{children}</div>
        <Link to="/login" className="mt-6 inline-flex items-center gap-1.5 text-sm font-medium text-accent-700 hover:underline">
          <ArrowLeft className="size-4" aria-hidden="true" />
          Volver a iniciar sesión
        </Link>
      </div>
    </main>
  )
}

export function ForgotPasswordPage() {
  const forgot = useForgotPassword()
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await forgot.mutateAsync(email.trim())
      setSent(true)
    } catch (err) {
      if (err instanceof ApiError && err.status === 429) setError('Demasiadas solicitudes. Espera un momento e inténtalo de nuevo.')
      else setError(err instanceof ApiError ? err.message : 'No se pudo conectar con el servidor.')
    }
  }

  if (sent) {
    return (
      <AuthCard
        icon={<MailCheck className="size-6" aria-hidden="true" />}
        title="Revisa tu correo"
        description="Si el correo está registrado, te enviamos un enlace para crear una nueva contraseña. El enlace vence en poco tiempo y solo se puede usar una vez."
      >
        <p className="rounded-xl bg-slate-50 px-4 py-3 text-sm text-slate-600">
          ¿No llegó? Revisa la carpeta de spam o{' '}
          <button type="button" className="font-semibold text-accent-700 hover:underline" onClick={() => setSent(false)}>
            solicítalo de nuevo
          </button>
          .
        </p>
      </AuthCard>
    )
  }

  return (
    <AuthCard
      icon={<KeyRound className="size-6" aria-hidden="true" />}
      title="¿Olvidaste tu contraseña?"
      description="Escribe el correo con el que entras y te enviaremos un enlace seguro para restablecerla."
    >
      <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
        <Field
          label="Correo electrónico"
          type="email"
          autoComplete="username"
          inputMode="email"
          required
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          placeholder="nombre@empresa.com"
        />
        {error && (
          <p role="alert" className="rounded-xl bg-red-50 px-4 py-3 text-sm text-red-700 ring-1 ring-red-200">
            {error}
          </p>
        )}
        <Button type="submit" className="h-12 w-full rounded-xl text-base" loading={forgot.isPending} disabled={!/^\S+@\S+\.\S+$/.test(email.trim())}>
          Enviar enlace
        </Button>
      </form>
    </AuthCard>
  )
}

export function ResetPasswordPage() {
  const [params] = useSearchParams()
  const token = params.get('token') ?? ''
  const reset = useResetPassword()
  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [done, setDone] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const checks = passwordChecks(password)
  const valid = checks.every((c) => c.ok) && password === confirm

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await reset.mutateAsync({ token, newPassword: password })
      setDone(true)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo conectar con el servidor.')
    }
  }

  if (!token) {
    return (
      <AuthCard
        icon={<KeyRound className="size-6" aria-hidden="true" />}
        title="Enlace incompleto"
        description="El enlace no trae el código de restablecimiento. Ábrelo directamente desde el correo o solicita uno nuevo."
      >
        <Link to="/olvide-contrasena" className="font-semibold text-accent-700 hover:underline">
          Solicitar un enlace nuevo
        </Link>
      </AuthCard>
    )
  }

  if (done) {
    return (
      <AuthCard
        icon={<CheckCircle2 className="size-6" aria-hidden="true" />}
        title="Contraseña actualizada"
        description="Ya puedes entrar con tu nueva contraseña. Por seguridad cerramos las sesiones que tenías abiertas en otros dispositivos."
      >
        <Link to="/login" className="inline-flex h-12 w-full items-center justify-center rounded-xl bg-accent-600 font-semibold text-white hover:bg-accent-700">
          Iniciar sesión
        </Link>
      </AuthCard>
    )
  }

  return (
    <AuthCard
      icon={<KeyRound className="size-6" aria-hidden="true" />}
      title="Crea tu nueva contraseña"
      description="Elige una contraseña segura que no uses en otros sitios."
    >
      <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
        <Field label="Nueva contraseña" type="password" autoComplete="new-password" required value={password} onChange={(e) => setPassword(e.target.value)} />
        <ul className="grid grid-cols-2 gap-1.5 text-xs" aria-label="Requisitos de la contraseña">
          {checks.map((check) => (
            <li key={check.label} className={check.ok ? 'text-emerald-700' : 'text-slate-500'}>
              <span aria-hidden="true">{check.ok ? '✓' : '•'}</span> {check.label}
              <span className="sr-only">{check.ok ? ' (cumplido)' : ' (pendiente)'}</span>
            </li>
          ))}
        </ul>
        <Field
          label="Confirma la contraseña"
          type="password"
          autoComplete="new-password"
          required
          value={confirm}
          onChange={(e) => setConfirm(e.target.value)}
          error={confirm && confirm !== password ? 'Las contraseñas no coinciden.' : undefined}
        />
        {error && (
          <p role="alert" className="rounded-xl bg-red-50 px-4 py-3 text-sm text-red-700 ring-1 ring-red-200">
            {error}
          </p>
        )}
        <Button type="submit" className="h-12 w-full rounded-xl text-base" loading={reset.isPending} disabled={!valid}>
          Guardar contraseña
        </Button>
      </form>
    </AuthCard>
  )
}
