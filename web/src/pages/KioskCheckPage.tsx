import { CircleCheck, Coffee, MonitorSmartphone, ShieldAlert, Timer, UserCheck } from 'lucide-react'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ApiError } from '../api/client'
import { useKioskCheck, useRegisterAccess, useTodayAccess } from '../api/queries'
import type { AccessKind } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Button, Card, Spinner } from '../components/ui'
import { accessActionLabels, accessLabels, firstName } from '../lib/format'

const icons: Record<AccessKind, typeof UserCheck> = {
  CheckIn: UserCheck,
  MealStart: Coffee,
  MealEnd: Timer,
  CheckOut: CircleCheck,
}

/**
 * Se abre al escanear el QR del kiosco con el celular. Con la sesión del empleado, valida el código y le deja elegir el
 * movimiento. El código vence en segundos: si tarda, se vuelve a escanear.
 */
export function KioskCheckPage() {
  const [params] = useSearchParams()
  const code = params.get('k')
  const { user } = useAuth()
  const check = useKioskCheck(code)
  const today = useTodayAccess(Boolean(user?.employeeId))
  const register = useRegisterAccess()
  const [done, setDone] = useState<AccessKind | null>(null)
  const [error, setError] = useState<string | null>(null)

  async function mark(kind: AccessKind) {
    setError(null)
    try {
      await register.mutateAsync({ kind, source: 'Web', kioskCode: code })
      setDone(kind)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo registrar.')
    }
  }

  return (
    <div className="mx-auto max-w-md">
      <Card className="overflow-hidden">
        <div className="bg-gradient-to-br from-brand-900 to-brand-700 px-6 py-6 text-white">
          <p className="flex items-center gap-2 text-sm text-white/70">
            <MonitorSmartphone className="size-4" aria-hidden="true" />
            Registro en kiosco
          </p>
          <h1 className="mt-1 text-2xl font-extrabold">{check.data?.kioskName ?? 'Kiosco'}</h1>
          {check.data?.siteName && <p className="text-sm text-white/70">{check.data.siteName}</p>}
        </div>

        <div className="space-y-4 p-6">
          {!code && <p className="text-sm text-slate-600">Este enlace no trae un código de kiosco. Escanea el QR de la pantalla.</p>}
          {code && (check.isPending || today.isPending) && <Spinner label="Validando el código" />}

          {done ? (
            <div className="space-y-3 text-center">
              <span className="mx-auto grid size-20 animate-pop place-items-center rounded-full bg-emerald-100 text-emerald-600">
                <CircleCheck className="size-10" aria-hidden="true" />
              </span>
              <p className="text-xl font-bold text-brand-900">
                ¡Listo{user?.fullName ? `, ${firstName(user.fullName)}` : ''}!
              </p>
              <p className="text-slate-600">{accessLabels[done]} registrada. Tu nombre aparece en la pantalla del kiosco.</p>
              <Link to="/" className="inline-block text-sm font-semibold text-accent-700 underline">
                Ir a mi registro
              </Link>
            </div>
          ) : (
            check.data && (
              <>
                {!check.data.valid ? (
                  <div role="alert" className="flex items-start gap-3 rounded-2xl bg-amber-50 px-4 py-3 text-amber-900 ring-1 ring-amber-200">
                    <ShieldAlert className="mt-0.5 size-5 shrink-0" aria-hidden="true" />
                    <p className="text-sm">El código ya venció (cambia cada 20 segundos). Vuelve a escanear el QR que aparece ahora en la pantalla.</p>
                  </div>
                ) : (
                  <div className="grid gap-3">
                    {(today.data?.allowedNext ?? []).map((kind, index) => {
                      const Icon = icons[kind]
                      return (
                        <Button
                          key={kind}
                          variant={index === 0 ? 'primary' : 'secondary'}
                          className={index === 0 ? 'h-16 rounded-2xl text-lg' : 'h-12 rounded-xl'}
                          loading={register.isPending}
                          onClick={() => void mark(kind)}
                        >
                          <Icon className="size-5" aria-hidden="true" />
                          {accessActionLabels[kind]}
                        </Button>
                      )
                    })}
                    {today.data && today.data.allowedNext.length === 0 && (
                      <p className="rounded-xl bg-emerald-50 px-4 py-3 text-sm text-emerald-800">Ya registraste todos tus movimientos de hoy.</p>
                    )}
                  </div>
                )}
                {error && (
                  <p role="alert" className="rounded-xl bg-red-50 px-3 py-2 text-sm text-red-700">
                    {error}
                  </p>
                )}
              </>
            )
          )}
        </div>
      </Card>
    </div>
  )
}
