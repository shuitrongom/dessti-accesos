import clsx from 'clsx'
import {
  Building2,
  CalendarDays,
  CircleCheck,
  Clock3,
  Coffee,
  Flame,
  History,
  House,
  Sunrise,
  Info,
  MapPin,
  MapPinOff,
  Shuffle,
  Timer,
  TrendingUp,
  UserCheck,
} from 'lucide-react'
import { useMemo, useState } from 'react'
import { Link } from 'react-router'
import { minutesToClock, personalStats } from '../lib/history'
import { ApiError } from '../api/client'
import { useAttendance, useRegisterAccess, useTodayAccess } from '../api/queries'
import { TeamDashboard } from '../components/TeamDashboard'
import { TechHero } from '../components/TechHero'
import type { AccessEvent, AccessKind, AttendanceStatus, TodayAccess } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { ProgressRing } from '../components/charts'
import { Button, Card, ErrorState, Modal, Skeleton, useToast } from '../components/ui'
import { useCountUp, useNow } from '../lib/hooks'
import {
  accessActionLabels,
  accessLabels,
  distanceMeters,
  firstName,
  formatDate,
  formatDistance,
  formatMinutes,
  formatTime,
  greeting,
  monthStart,
  shortTime,
  statusLabels,
  toIsoDate,
} from '../lib/format'
import { getPosition, useWatchPosition } from '../lib/geo'

const statusColor: Record<AttendanceStatus, string> = {
  NoSchedule: '#f97316',
  Pending: '#94a3b8',
  OnTime: '#10b981',
  Late: '#f59e0b',
  Absent: '#ef4444',
  Holiday: '#0ea5e9',
  RestDay: '#a78bfa',
  Justified: '#14b8a6',
}

export function DashboardPage() {
  const { user, hasRole } = useAuth()
  const isManager = hasRole('Admin', 'Supervisor')

  return (
    <div className="space-y-6">
      {user?.employeeId && <MyDay />}
      {user?.employeeId && <MyMonth employeeId={user.employeeId} />}
      {isManager && <TeamDashboard />}
      {!user?.employeeId && !isManager && (
        <Card className="p-6">
          <h2 className="font-semibold text-brand-900">Tu usuario no está asociado a un empleado</h2>
          <p className="mt-1 text-sm text-slate-500">Pide a tu administrador que vincule tu cuenta para poder registrar tu asistencia.</p>
        </Card>
      )}
    </div>
  )
}

/* ───────────── Mi jornada (empleado) ───────────── */

type DayState = 'idle' | 'working' | 'meal' | 'done' | 'holiday' | 'rest'

function minutesOfDay(time: string): number {
  const [h, m] = time.split(':').map(Number)
  return (h ?? 0) * 60 + (m ?? 0)
}

function deriveState(today: TodayAccess): DayState {
  if (today.isHoliday) return 'holiday'
  if (today.schedule && !today.schedule.isWorkday && today.events.length === 0) return 'rest'
  const last = today.events.at(-1)?.kind
  if (!last) return 'idle'
  if (last === 'MealStart') return 'meal'
  if (last === 'CheckOut') return 'done'
  return 'working'
}

/** Segundos trabajados hasta ahora: de la entrada a la salida (o a este momento), descontando la comida. */
function workedSeconds(events: AccessEvent[], now: Date): number {
  const checkIn = events.find((e) => e.kind === 'CheckIn')
  if (!checkIn) return 0
  const checkOut = events.find((e) => e.kind === 'CheckOut')
  const end = checkOut ? new Date(checkOut.occurredAtUtc).getTime() : now.getTime()
  let total = end - new Date(checkIn.occurredAtUtc).getTime()

  const mealStart = events.find((e) => e.kind === 'MealStart')
  if (mealStart) {
    const mealEnd = events.find((e) => e.kind === 'MealEnd')
    const mealEndTime = mealEnd ? new Date(mealEnd.occurredAtUtc).getTime() : end
    total -= Math.max(0, Math.min(mealEndTime, end) - new Date(mealStart.occurredAtUtc).getTime())
  }
  return Math.max(0, Math.floor(total / 1000))
}

function clock(seconds: number): string {
  const h = Math.floor(seconds / 3600)
  const m = Math.floor((seconds % 3600) / 60)
  const s = seconds % 60
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
}

const stateCopy: Record<DayState, { title: string; hint: string }> = {
  idle: { title: 'Listo para empezar', hint: 'Registra tu entrada cuando llegues.' },
  working: { title: 'Jornada en curso', hint: 'Tu tiempo se está contando.' },
  meal: { title: 'En tu comida', hint: 'Disfruta tu descanso. Regístralo al volver.' },
  done: { title: 'Jornada completa', hint: '¡Buen trabajo! Nos vemos mañana.' },
  holiday: { title: 'Día festivo', hint: 'Hoy no hay jornada programada.' },
  rest: { title: 'Día de descanso', hint: 'Hoy no tienes jornada programada.' },
}

const actionIcon: Record<AccessKind, typeof Clock3> = {
  CheckIn: UserCheck,
  MealStart: Coffee,
  MealEnd: Timer,
  CheckOut: CircleCheck,
}

function MyDay() {
  const { user } = useAuth()
  const today = useTodayAccess(true)
  const register = useRegisterAccess()
  const toast = useToast()
  const now = useNow(1000)
  const [locating, setLocating] = useState(false)
  const [rejection, setRejection] = useState<{ code: string; message: string } | null>(null)
  const live = useWatchPosition(Boolean(today.data?.site))

  async function mark(kind: AccessKind) {
    setLocating(true)
    const position = await getPosition()
    setLocating(false)
    try {
      const result = await register.mutateAsync({
        kind,
        source: 'Web',
        latitude: position?.latitude ?? null,
        longitude: position?.longitude ?? null,
        accuracyMeters: position?.accuracy ?? null,
      })
      if (result.withinGeofence === false) {
        toast('error', `${accessLabels[kind]} registrada, pero fuera de la zona de tu sede.`)
      } else {
        toast('success', `${accessLabels[kind]} registrada.`)
      }
    } catch (err) {
      // Fuera de la geocerca o sin ubicación: se explica en un modal (no se registró nada).
      if (
        err instanceof ApiError &&
        ['access.outside_geofence', 'access.location_required', 'access.low_accuracy', 'access.device_not_approved'].includes(err.code ?? '')
      ) {
        setRejection({ code: err.code ?? '', message: err.message })
      } else {
        toast('error', err instanceof ApiError ? err.message : 'No se pudo registrar el acceso.')
      }
    }
  }

  const data = today.data
  const state = data ? deriveState(data) : 'idle'
  const seconds = data ? workedSeconds(data.events, now) : 0

  let progress = 0
  if (data?.schedule?.isWorkday && !data.isHoliday) {
    const nowMin = now.getHours() * 60 + now.getMinutes() + now.getSeconds() / 60
    const start = minutesOfDay(data.schedule.start)
    const end = minutesOfDay(data.schedule.end)
    progress = end > start ? (nowMin - start) / (end - start) : 0
  }
  if (state === 'done') progress = 1

  // Ubicación respecto a la sede. El servidor siempre valida; esto solo da retroalimentación inmediata.
  const site = data?.site ?? null
  const distance =
    site && live.position ? distanceMeters(site.latitude, site.longitude, live.position.latitude, live.position.longitude) : null
  const outside = site !== null && distance !== null && distance > site.radiusMeters
  const blocked = site?.requireInside === true && (outside || live.denied)

  const busy = locating || register.isPending
  const [primary, ...others] = data?.allowedNext ?? []

  return (
    <Card className="overflow-hidden">
      <TechHero flush>
        <div className="flex flex-wrap items-end justify-between gap-4">
          <div>
            <p className="inline-flex items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-[11px] font-semibold uppercase tracking-[0.2em] text-accent-400">
              <span className="size-1.5 rounded-full bg-accent-400" aria-hidden="true" />
              Mi registro
            </p>
            <h1 className="mt-3 text-2xl font-extrabold tracking-tight sm:text-3xl">
              {greeting(now)}
              {user?.fullName ? (
                <>
                  , <span className="text-gradient">{firstName(user.fullName)}</span>
                </>
              ) : (
                ''
              )}
            </h1>
            <p className="mt-1 text-sm capitalize text-white/70">
              {formatDate(toIsoDate(now), { weekday: 'long', day: 'numeric', month: 'long' })}
              {user?.tenantName && <span className="normal-case"> · {user.tenantName}</span>}
            </p>
          </div>
          <p className="glass rounded-2xl px-5 py-3 font-mono text-4xl font-bold tabular-nums tracking-tight sm:text-5xl" aria-label="Hora actual">
            {now.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', hour12: false })}
            <span className="ml-1 text-lg font-semibold text-accent-400">{String(now.getSeconds()).padStart(2, '0')}</span>
          </p>
        </div>
      </TechHero>

      {today.isPending && (
        <div className="grid gap-6 p-6 sm:grid-cols-[auto_1fr] sm:p-8">
          <Skeleton className="mx-auto size-56 rounded-full" />
          <div className="space-y-3">
            <Skeleton className="h-6 w-1/2" />
            <Skeleton className="h-14 w-full" />
            <Skeleton className="h-10 w-full" />
          </div>
        </div>
      )}
      {today.isError && <ErrorState message="No se pudo cargar tu jornada." onRetry={() => void today.refetch()} />}

      {data && (
        <div className="grid gap-8 p-6 sm:p-8 lg:grid-cols-[auto_1fr_16rem]">
          <div className="mx-auto">
            <ProgressRing
              value={progress}
              label="Avance de tu jornada"
              tone={state === 'done' ? 'accent' : state === 'rest' || state === 'holiday' ? 'slate' : 'accent'}
              size={224}
            >
              <div>
                <p className="text-xs font-medium uppercase tracking-wide text-slate-400">Tiempo trabajado</p>
                <p className="mt-1 text-3xl font-extrabold tabular-nums text-brand-900">{clock(seconds)}</p>
                {data.schedule?.isWorkday && !data.isHoliday && (
                  <p className="mt-1 text-xs text-slate-500">
                    Horario {shortTime(data.schedule.start)} – {shortTime(data.schedule.end)}
                    {data.schedule.overnight && <span className="ml-1 font-semibold text-violet-600">(+1 día)</span>}
                    {data.schedule.fromRoster && <span className="block text-[11px] text-accent-700">Según tu rol de turnos</span>}
                  </p>
                )}
              </div>
            </ProgressRing>
          </div>

          <div className="flex flex-col justify-center">
            <p className="flex items-center gap-2 text-sm font-semibold text-accent-700">
              <span className={clsx('size-2.5 rounded-full', state === 'working' ? 'animate-pulse bg-accent-500' : 'bg-slate-300')} aria-hidden="true" />
              {stateCopy[state].title}
            </p>
            <p className="mt-1 text-slate-500">{stateCopy[state].hint}</p>
            <WorkModeBadge mode={data.workMode} />

            {data.schedule === null && !data.isHoliday && (
              <p role="note" className="mt-4 flex items-start gap-2 rounded-xl bg-orange-50 px-4 py-3 text-sm text-orange-800 ring-1 ring-orange-200">
                <Info className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                Aún no tienes un horario asignado. Pídele a tu administrador que te asigne una política; mientras tanto tu asistencia aparecerá como «Sin horario».
              </p>
            )}

            {site && <LocationStatus site={site} distance={distance} accuracy={live.position?.accuracy ?? null} denied={live.denied} />}

            <div className="mt-6 grid gap-3">
              {primary && (
                <Button
                  className={clsx('h-16 rounded-2xl text-lg', !busy && !blocked && 'animate-pulse-ring')}
                  loading={busy}
                  disabled={blocked}
                  onClick={() => void mark(primary)}
                >
                  {(() => {
                    const Icon = actionIcon[primary]
                    return <Icon className="size-6" aria-hidden="true" />
                  })()}
                  {accessActionLabels[primary]}
                </Button>
              )}
              {others.map((kind) => {
                const Icon = actionIcon[kind]
                return (
                  <Button key={kind} variant="secondary" className="h-12 rounded-xl" loading={busy} disabled={blocked} onClick={() => void mark(kind)}>
                    <Icon className="size-5" aria-hidden="true" />
                    {accessActionLabels[kind]}
                  </Button>
                )
              })}
              {!primary && data.events.length > 0 && (
                <p className="rounded-xl bg-emerald-50 px-4 py-3 text-sm font-medium text-emerald-800">Registraste todos tus movimientos de hoy.</p>
              )}
            </div>
            <p className="mt-3 text-xs text-slate-400">
              {site?.requireInside
                ? `Necesitamos tu ubicación para validar que estás en ${site.kind === 'Home' ? 'tu domicilio' : site.name}.`
                : site
                  ? 'Se solicita tu ubicación para validar tu sede. Si no la compartes, el registro se guarda igual.'
                  : 'Hoy puedes registrar desde cualquier lugar.'}
            </p>
          </div>

          <Timeline events={data.events} />
        </div>
      )}

      {user?.employeeId && <WeekStrip employeeId={user.employeeId} />}

      <Modal
        open={rejection !== null}
        title={
          rejection?.code === 'access.location_required'
            ? 'Necesitamos tu ubicación'
            : rejection?.code === 'access.low_accuracy'
              ? 'Tu ubicación es imprecisa'
              : rejection?.code === 'access.device_not_approved'
                ? 'Equipo sin autorizar'
                : 'No se registró tu asistencia'
        }
        onClose={() => setRejection(null)}
      >
        <div className="space-y-5 text-center">
          <span className="mx-auto grid size-16 place-items-center rounded-full bg-red-100 text-red-600">
            <MapPinOff className="size-8" aria-hidden="true" />
          </span>
          <p className="text-slate-700">{rejection?.message}</p>
          {rejection?.code === 'access.outside_geofence' && site && (
            <p className="rounded-xl bg-slate-50 px-4 py-3 text-sm text-slate-600">
              {site.kind === 'Home'
                ? 'Hoy te toca home office: debes estar en el rango de tu domicilio.'
                : `Debes estar dentro de ${site.radiusMeters} m de ${site.name}.`}
              {site.address && <span className="mt-1 block text-xs text-slate-500">{site.address}</span>}
            </p>
          )}
          <p className="text-xs text-slate-500">
            El intento quedó registrado. Si crees que es un error, avisa a tu supervisor o{' '}
            <Link to="/incidencias" className="font-semibold text-accent-700 underline" onClick={() => setRejection(null)}>
              solicita una incidencia
            </Link>
            .
          </p>
          <Button className="w-full" onClick={() => setRejection(null)}>
            Entendido
          </Button>
        </div>
      </Modal>
    </Card>
  )
}

const workModeCopy = {
  Office: { label: 'Hoy trabajas en oficina', icon: Building2, tone: 'bg-sky-50 text-sky-800 ring-sky-200' },
  Home: { label: 'Hoy es home office', icon: House, tone: 'bg-violet-50 text-violet-800 ring-violet-200' },
  Anywhere: { label: 'Hoy puedes registrar desde cualquier lugar', icon: Shuffle, tone: 'bg-slate-50 text-slate-700 ring-slate-200' },
} as const

function WorkModeBadge({ mode }: { mode: TodayAccess['workMode'] }) {
  const copy = workModeCopy[mode]
  const Icon = copy.icon
  return (
    <span className={clsx('mt-3 inline-flex w-fit items-center gap-1.5 rounded-full px-3 py-1 text-xs font-semibold ring-1', copy.tone)}>
      <Icon className="size-3.5" aria-hidden="true" />
      {copy.label}
    </span>
  )
}

function LocationStatus({
  site,
  distance,
  accuracy,
  denied,
}: {
  site: NonNullable<TodayAccess['site']>
  distance: number | null
  accuracy: number | null
  denied: boolean
}) {
  let tone = 'bg-slate-50 text-slate-700 ring-slate-200'
  let Icon = MapPin
  const isHome = site.kind === 'Home'
  const place = isHome ? 'tu domicilio' : site.name
  let title = 'Ubicándote…'
  let detail: string | null = isHome ? `Home office: ${site.address ?? 'tu domicilio'}` : `Sede: ${site.name}`

  if (isHome) Icon = House
  if (denied) {
    tone = 'bg-amber-50 text-amber-900 ring-amber-200'
    Icon = MapPinOff
    title = 'No tenemos tu ubicación'
    detail = site.requireInside
      ? `Activa el permiso de ubicación del navegador para registrar en ${place}.`
      : 'Tu registro se guardará sin ubicación.'
  } else if (distance !== null) {
    const inside = distance <= site.radiusMeters
    if (inside) {
      tone = 'bg-emerald-50 text-emerald-900 ring-emerald-200'
      title = isHome ? 'Estás en tu domicilio' : `Estás en ${site.name}`
      detail = `A ${formatDistance(distance)} del punto de registro.`
    } else {
      tone = site.requireInside ? 'bg-red-50 text-red-900 ring-red-200' : 'bg-amber-50 text-amber-900 ring-amber-200'
      Icon = MapPinOff
      title = `Estás a ${formatDistance(distance)} de ${place}`
      detail = site.requireInside
        ? `Acércate a ${site.radiusMeters} m o menos para poder registrar.`
        : 'Tu registro se guardará, pero se marcará como fuera de sede.'
    }
    if (accuracy !== null && accuracy > Math.max(site.radiusMeters, 30)) {
      detail = `${detail} Tu GPS tiene poca precisión (±${Math.round(accuracy)} m); intenta salir a un lugar abierto.`
    }
  }

  return (
    <div role="status" aria-live="polite" className={clsx('mt-5 flex items-start gap-3 rounded-2xl px-4 py-3 text-sm ring-1', tone)}>
      <Icon className="mt-0.5 size-5 shrink-0" aria-hidden="true" />
      <div>
        <p className="font-semibold">{title}</p>
        {detail && <p className="text-xs opacity-90">{detail}</p>}
      </div>
    </div>
  )
}

function Timeline({ events }: { events: AccessEvent[] }) {
  return (
    <div className="lg:border-l lg:border-slate-100 lg:pl-6">
      <h2 className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
        <Clock3 className="size-4 text-accent-600" aria-hidden="true" />
        Movimientos de hoy
      </h2>
      {events.length === 0 ? (
        <p className="text-sm text-slate-500">Aún no hay movimientos.</p>
      ) : (
        <ol className="space-y-4 border-l-2 border-slate-200 pl-4">
          {events.map((event) => (
            <li key={event.id} className="relative animate-fade-up">
              <span className="absolute -left-[1.45rem] top-1.5 size-2.5 rounded-full bg-accent-500 ring-4 ring-white" aria-hidden="true" />
              <p className="text-sm font-medium text-slate-800">{accessLabels[event.kind]}</p>
              <p className="flex items-center gap-1.5 text-xs tabular-nums text-slate-500">
                {formatTime(event.occurredAtUtc)}
                {event.withinGeofence === true && (
                  <span className="inline-flex items-center gap-0.5 text-emerald-600">
                    <MapPin className="size-3" aria-hidden="true" /> en sede
                  </span>
                )}
                {event.withinGeofence === false && (
                  <span className="inline-flex items-center gap-0.5 text-amber-600">
                    <MapPinOff className="size-3" aria-hidden="true" /> fuera de sede
                  </span>
                )}
              </p>
            </li>
          ))}
        </ol>
      )}
    </div>
  )
}

/** Últimos 7 días de asistencia como puntos de color. */
function WeekStrip({ employeeId }: { employeeId: string }) {
  const days = useMemo(() => {
    const list: string[] = []
    for (let i = 6; i >= 0; i--) {
      const d = new Date()
      d.setDate(d.getDate() - i)
      list.push(toIsoDate(d))
    }
    return list
  }, [])
  const report = useAttendance({ employeeId, from: days[0] ?? '', to: days[6] ?? '' })
  const byDate = new Map((report.data?.days ?? []).map((d) => [d.date, d]))

  return (
    <div className="border-t border-slate-100 bg-slate-50/60 px-6 py-5 sm:px-8">
      <h2 className="mb-3 text-sm font-semibold text-brand-900">Tu semana</h2>
      <ul className="grid grid-cols-7 gap-2">
        {days.map((date) => {
          const day = byDate.get(date)
          const label = formatDate(date, { weekday: 'short' }).replace('.', '')
          return (
            <li key={date} className="flex flex-col items-center gap-1.5">
              <span
                className="grid size-9 place-items-center rounded-full text-xs font-bold text-white sm:size-11"
                style={{ backgroundColor: day ? statusColor[day.status] : 'var(--color-slate-200)', color: day ? '#fff' : 'var(--color-slate-500)' }}
                title={day ? `${formatDate(date)}: ${statusLabels[day.status]}` : `${formatDate(date)}: sin datos`}
              >
                {formatDate(date, { day: 'numeric' })}
              </span>
              <span className="text-[11px] capitalize text-slate-500">{label}</span>
              <span className="sr-only">{day ? statusLabels[day.status] : 'Sin datos'}</span>
            </li>
          )
        })}
      </ul>
    </div>
  )
}

/** Resumen personal del mes en curso, con acceso directo a los historiales. */
function MyMonth({ employeeId }: { employeeId: string }) {
  const from = monthStart()
  const to = toIsoDate(new Date())
  const report = useAttendance({ employeeId, from, to })
  const stats = useMemo(() => personalStats(report.data?.days ?? []), [report.data])
  const punctuality = useCountUp(Math.round(stats.punctuality * 100))

  const tiles = [
    { label: 'Puntualidad del mes', value: `${Math.round(punctuality)}%`, hint: `${stats.onTime} de ${stats.workdays} días`, icon: TrendingUp, tone: 'bg-emerald-100 text-emerald-700' },
    { label: 'Racha puntual', value: `${stats.currentStreak} ${stats.currentStreak === 1 ? 'día' : 'días'}`, hint: `Mejor: ${stats.bestStreak}`, icon: Flame, tone: 'bg-violet-100 text-violet-700' },
    { label: 'Horas del mes', value: formatMinutes(stats.workedMinutes), hint: stats.averageWorkedMinutes ? `Promedio ${formatMinutes(stats.averageWorkedMinutes)}` : 'Sin jornadas aún', icon: Clock3, tone: 'bg-sky-100 text-sky-700' },
    { label: 'Entrada promedio', value: stats.averageCheckInMinutes === null ? '—' : minutesToClock(stats.averageCheckInMinutes), hint: `${stats.late} retardos · ${stats.absent} faltas`, icon: Sunrise, tone: 'bg-amber-100 text-amber-700' },
  ]

  return (
    <section aria-labelledby="mi-mes" className="space-y-3">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <h2 id="mi-mes" className="text-lg font-bold tracking-tight text-brand-900">
          Tu mes
        </h2>
        <div className="flex gap-2 text-sm">
          <Link to="/accesos" className="inline-flex items-center gap-1.5 rounded-full bg-white px-3 py-1.5 font-medium text-slate-700 ring-1 ring-slate-200 transition-colors hover:bg-slate-50">
            <History className="size-4" aria-hidden="true" />
            Hist. accesos
          </Link>
          <Link to="/asistencia" className="inline-flex items-center gap-1.5 rounded-full bg-white px-3 py-1.5 font-medium text-slate-700 ring-1 ring-slate-200 transition-colors hover:bg-slate-50">
            <CalendarDays className="size-4" aria-hidden="true" />
            Hist. asistencia
          </Link>
        </div>
      </div>
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        {tiles.map(({ label, value, hint, icon: Icon, tone }) => (
          <Card key={label} className="p-4">
            <div className="flex items-center justify-between gap-2">
              <p className="text-xs font-medium text-slate-500">{label}</p>
              <span className={clsx('grid size-8 place-items-center rounded-lg', tone)}>
                <Icon className="size-4" aria-hidden="true" />
              </span>
            </div>
            {report.isPending ? (
              <Skeleton className="mt-2 h-8 w-20" />
            ) : (
              <p className="mt-2 text-2xl font-extrabold tabular-nums text-brand-900">{value}</p>
            )}
            <p className="text-[11px] text-slate-500">{hint}</p>
          </Card>
        ))}
      </div>
    </section>
  )
}
