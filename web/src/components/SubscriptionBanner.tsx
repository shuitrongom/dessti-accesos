import clsx from 'clsx'
import { CalendarClock } from 'lucide-react'
import { useSubscriptionInfo } from '../api/queries'
import { formatDate } from '../lib/format'

/** Días antes del vencimiento desde los que se avisa a los administradores. */
const WARN_DAYS = 7

/**
 * Aviso a los administradores cuando la suscripción de la empresa está por vencer o ya venció (en tolerancia).
 * Pasada la tolerancia nadie puede iniciar sesión, así que este aviso es la última oportunidad de renovarla.
 */
export function SubscriptionBanner({ enabled }: { enabled: boolean }) {
  const info = useSubscriptionInfo(enabled)
  const data = info.data
  if (!data || data.endsOn === null || data.daysLeft === null) return null

  const inGrace = data.state === 'Grace'
  if (!inGrace && !(data.state === 'Active' && data.daysLeft <= WARN_DAYS)) return null

  const date = formatDate(data.endsOn, { day: 'numeric', month: 'long', year: 'numeric' })
  const text = inGrace
    ? `La suscripción venció el ${date}. Te quedan ${Math.max(0, data.graceDays + data.daysLeft)} ${data.graceDays + data.daysLeft === 1 ? 'día' : 'días'} de tolerancia: después nadie de la empresa podrá iniciar sesión.`
    : data.daysLeft === 0
      ? `La suscripción vence hoy (${date}).`
      : `La suscripción vence en ${data.daysLeft} ${data.daysLeft === 1 ? 'día' : 'días'} (${date}).`

  return (
    <div
      role="alert"
      className={clsx(
        'mb-5 flex animate-fade-up items-start gap-3 rounded-2xl p-4 shadow-card ring-1',
        inGrace ? 'bg-red-50 ring-red-200' : 'bg-amber-50 ring-amber-200',
      )}
    >
      <span className={clsx('grid size-9 shrink-0 place-items-center rounded-xl', inGrace ? 'bg-red-100 text-red-700' : 'bg-amber-100 text-amber-800')}>
        <CalendarClock className="size-4" aria-hidden="true" />
      </span>
      <div className="min-w-0 flex-1">
        <p className="font-semibold text-slate-800">{inGrace ? 'Suscripción vencida' : 'Tu suscripción está por vencer'}</p>
        <p className="mt-1 text-sm text-slate-600">{text} Contacta a Dess-TI para renovarla; cuando se valide el pago se activa al instante.</p>
      </div>
    </div>
  )
}
