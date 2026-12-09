import clsx from 'clsx'
import {
  AlertTriangle,
  ArrowDownRight,
  ArrowUpRight,
  Ban,
  Building2,
  CalendarClock,
  Clock3,
  FileCheck2,
  Flame,
  Info,
  MapPinOff,
  Minus,
  Radio,
  ShieldAlert,
  Timer,
  Trophy,
  UserCheck,
  Users,
  UserX,
} from 'lucide-react'
import { useMemo } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../api/client'
import { useAttendance, useBranding, useLogoUrl, useTeamOverview } from '../api/queries'
import type { AccessKind, AttendanceDay, AttendanceStatus, TeamAlertKind } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { AreaChart, Donut, MeterRow, StackedBars } from './charts'
import { StatusDot, TechHero } from './TechHero'
import { Card, ErrorState, Kpi, SectionTitle, Skeleton } from './ui'
import { DESSTI_LOGO } from '../lib/branding'
import { firstName, formatDate, formatMinutes, formatTime, greeting, statusLabels } from '../lib/format'
import { useCountUp, useNow } from '../lib/hooks'
import { useRealtime } from '../lib/realtime'
import {
  checkInByHour,
  departmentStats,
  needAttention,
  personStats,
  punctualityRate,
  topPunctual,
  trend,
  weekdayStats,
} from '../lib/teamStats'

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

const alertCopy: Record<TeamAlertKind, { icon: typeof Flame; tone: string; label: string }> = {
  LongShift: { icon: Flame, tone: 'bg-red-100 text-red-700', label: 'Turno largo' },
  MissedCheckOut: { icon: Timer, tone: 'bg-amber-100 text-amber-700', label: 'Sin salida' },
  NoSchedule: { icon: Info, tone: 'bg-orange-100 text-orange-700', label: 'Sin horario' },
}

const liveLabels = { live: 'En vivo', connecting: 'Conectando…', reconnecting: 'Reconectando…', offline: 'Sin conexión en vivo' } as const

/** Rango de fechas ISO local del mes en curso: del día 1 a hoy. */
const isoDay = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`

function Delta({ value, goodWhenUp = true }: { value: number | null; goodWhenUp?: boolean }) {
  if (value === null) return null
  if (value === 0) {
    return (
      <span className="inline-flex items-center gap-0.5 text-[11px] font-semibold text-slate-500">
        <Minus className="size-3" aria-hidden="true" /> igual que el mes pasado
      </span>
    )
  }
  const up = value > 0
  const good = up === goodWhenUp
  const Icon = up ? ArrowUpRight : ArrowDownRight
  return (
    <span className={clsx('inline-flex items-center gap-0.5 text-[11px] font-semibold', good ? 'text-emerald-600' : 'text-red-600')}>
      <Icon className="size-3" aria-hidden="true" />
      {Math.abs(value)}% vs. mes pasado
    </span>
  )
}

/**
 * Inicio del administrador y del supervisor. Hoy en vivo, tendencia de 14 días, ranking de puntualidad, departamentos,
 * horarios de llegada y alertas. Todo viene del servidor con el alcance del usuario: nada está fijo en la pantalla.
 */
export function TeamDashboard() {
  const { user, hasRole } = useAuth()
  const now = useNow(1000)
  const { status: liveStatus } = useRealtime()
  const branding = useBranding(true)
  const logoUrl = useLogoUrl(branding.data?.logoVersion)
  const overview = useTeamOverview(true)
  const data = overview.data

  // Mes en curso y mes anterior para las tendencias. El reporte trae nombre y departamento de cada persona.
  const today = isoDay(new Date())
  const monthFrom = `${today.slice(0, 8)}01`
  const prevEnd = new Date(Number(today.slice(0, 4)), Number(today.slice(5, 7)) - 1, 0)
  const prevFrom = isoDay(new Date(prevEnd.getFullYear(), prevEnd.getMonth(), 1))
  const month = useAttendance({ from: monthFrom, to: today })
  const previous = useAttendance({ from: prevFrom, to: isoDay(prevEnd) })

  const days = month.data?.days ?? []
  const timeZone = data?.timeZoneId ?? Intl.DateTimeFormat().resolvedOptions().timeZone
  const people = useMemo(() => personStats(days), [days])
  const ranking = useMemo(() => topPunctual(people), [people])
  const attention = useMemo(() => needAttention(people), [people])
  const departments = useMemo(() => departmentStats(people), [people])
  const hours = useMemo(() => checkInByHour(days, timeZone), [days, timeZone])
  const weekdays = useMemo(() => weekdayStats(days), [days])
  const inside = useMemo(() => days.filter((d) => d.date === today && d.firstCheckInUtc && !d.lastCheckOutUtc), [days, today])

  const summary = data?.month
  const rate = summary ? punctualityRate(summary.onTime, summary.late, summary.absent) : null
  const animatedRate = useCountUp(rate ?? 0)
  const prevSummary = previous.data?.summary
  const prevRate = prevSummary ? punctualityRate(prevSummary.onTime, prevSummary.late, prevSummary.absent) : null
  const rateDelta = rate !== null && prevRate !== null ? trend(rate, prevRate) : null
  const attendanceRate = data && data.activeEmployees > 0 ? Math.round((data.presentToday / data.activeEmployees) * 100) : null
  const avgWorked = useMemo(() => {
    const worked = days.filter((d) => d.workedMinutes > 0)
    return worked.length === 0 ? null : Math.round(worked.reduce((sum, d) => sum + d.workedMinutes, 0) / worked.length)
  }, [days])

  const trendBars = (data?.daily ?? []).map((d) => ({
    label: formatDate(d.date, { day: 'numeric' }),
    title: `${formatDate(d.date, { weekday: 'long', day: 'numeric', month: 'long' })}: ${d.onTime} puntuales, ${d.late} retardos, ${d.absent} faltas`,
    parts: [
      { value: d.onTime, color: statusColor.OnTime },
      { value: d.late, color: statusColor.Late },
      { value: d.absent, color: statusColor.Absent },
    ],
  }))
  const rateSeries = (data?.daily ?? []).map((d) => {
    const r = punctualityRate(d.onTime, d.late, d.absent)
    return { label: formatDate(d.date, { day: 'numeric', month: 'short' }), value: r ?? 0, title: `${formatDate(d.date)}: ${r === null ? 'sin datos' : `${r}% puntualidad`}` }
  })

  const peakHour = hours.reduce((best, count, hour) => (count > (hours[best] ?? 0) ? hour : best), 0)
  const firstHour = Math.max(0, hours.findIndex((c) => c > 0) - 1)
  const lastHour = Math.min(23, 23 - [...hours].reverse().findIndex((c) => c > 0) + 1)
  const visibleHours = hours.some((c) => c > 0) ? hours.slice(firstHour, lastHour + 1).map((count, i) => ({ hour: firstHour + i, count })) : []
  const maxHour = Math.max(1, ...visibleHours.map((h) => h.count))

  const noSchedule = summary?.noSchedule ?? 0
  const counted = summary ? summary.onTime + summary.late + summary.absent + noSchedule + (summary.justified ?? 0) : 0

  // Si falla el resumen, el resto del panel (que sale del reporte de asistencia) sigue funcionando.
  const overviewProblem = overview.isError
    ? overview.error instanceof ApiError && overview.error.status === 404
      ? 'El servidor no tiene esta función todavía: reinicia o actualiza la API para activar el resumen de hoy.'
      : overview.error instanceof ApiError && overview.error.status === 403
        ? 'Tu usuario no tiene permiso para ver el resumen del equipo.'
        : 'No se pudo cargar el resumen de hoy. Revisa tu conexión e inténtalo de nuevo.'
    : null

  return (
    <section aria-labelledby="equipo" className="space-y-6">
      <TechHero>
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="flex min-w-0 items-center gap-4">
            <span className="grid size-14 shrink-0 place-items-center overflow-hidden rounded-2xl bg-[#fff] shadow-lg ring-1 ring-white/30">
              {logoUrl ? (
                <img src={logoUrl} alt="" className="max-h-full max-w-full object-contain p-1.5" />
              ) : (
                <img src={DESSTI_LOGO} alt="" className="size-full origin-[50%_32%] scale-[1.45] object-cover" />
              )}
            </span>
            <div className="min-w-0">
              <p className="inline-flex items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-[11px] font-semibold uppercase tracking-[0.2em] text-accent-400">
                <Radio className="size-3.5" aria-hidden="true" />
                {hasRole('Admin') ? 'Centro de control' : 'Tu equipo'}
              </p>
              <h2 id="equipo" className="mt-2 truncate text-2xl font-extrabold tracking-tight sm:text-3xl">
                {greeting(now)}
                {user?.fullName ? (
                  <>
                    , <span className="text-gradient">{firstName(user.fullName)}</span>
                  </>
                ) : null}
              </h2>
              <p className="text-sm capitalize text-white/70">
                {now.toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })}
                <span className="normal-case"> · {user?.tenantName ?? 'Tu empresa'}</span>
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <span role="status" className="glass inline-flex items-center gap-2 rounded-full px-3 py-1.5 text-xs font-semibold text-white/85">
              <StatusDot tone={liveStatus === 'live' ? 'ok' : liveStatus === 'offline' ? 'down' : 'warn'} />
              {liveLabels[liveStatus]}
            </span>
            <span className="glass rounded-full px-3 py-1.5 font-mono text-xs tabular-nums text-white/85">
              {now.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false })}
            </span>
          </div>
        </div>

        <dl className="mt-7 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          {[
            { label: 'En turno ahora', value: data?.inShiftNow, hint: 'Con entrada y sin salida', icon: Radio },
            {
              label: 'Presentes hoy',
              value: data?.presentToday,
              hint: data ? `de ${data.activeEmployees.toLocaleString('es-MX')} activos${attendanceRate !== null ? ` · ${attendanceRate}%` : ''}` : '',
              icon: UserCheck,
            },
            {
              label: 'Puntualidad del mes',
              value: rate === null ? (summary ? '—' : undefined) : `${Math.round(animatedRate)}%`,
              hint: summary ? `${summary.late} retardos · ${summary.absent} faltas` : '',
              icon: Clock3,
            },
            {
              label: 'Por aprobar',
              value: data?.pendingIncidences,
              hint: data && data.pendingIncidences > 0 ? 'Solicitudes esperando tu revisión' : 'Todo al día',
              icon: FileCheck2,
            },
          ].map((item, i) => (
            <div key={item.label} className="glass animate-fade-up rounded-2xl p-4 transition-colors hover:bg-white/12" style={{ animationDelay: `${100 + i * 80}ms` }}>
              <dt className="flex items-center gap-1.5 text-xs text-white/65">
                <item.icon className="size-3.5 text-accent-400" aria-hidden="true" />
                {item.label}
              </dt>
              <dd className="mt-1 text-3xl font-extrabold tabular-nums">{item.value === undefined ? '—' : typeof item.value === 'number' ? item.value.toLocaleString('es-MX') : item.value}</dd>
              {item.hint && <p className="mt-1 truncate text-xs text-white/60">{item.hint}</p>}
            </div>
          ))}
        </dl>
      </TechHero>

      {overviewProblem && (
        <div role="alert" className="flex flex-wrap items-center gap-3 rounded-2xl bg-amber-50 px-4 py-3 text-sm text-amber-900 ring-1 ring-amber-200">
          <AlertTriangle className="size-5 shrink-0" aria-hidden="true" />
          <p className="min-w-0 flex-1">{overviewProblem}</p>
          <button type="button" onClick={() => void overview.refetch()} className="rounded-lg px-3 py-1.5 font-semibold ring-1 ring-amber-300 transition-colors hover:bg-amber-100">
            Reintentar
          </button>
        </div>
      )}

      {month.isError && (
        <Card>
          <ErrorState message="No se pudo cargar la asistencia del mes." onRetry={() => void month.refetch()} />
        </Card>
      )}

      <LiveFeed />

      {/* Avisos que requieren atención hoy. */}
      {data && (data.rejectedToday > 0 || data.outsideZoneToday > 0 || noSchedule > 0 || data.pendingIncidences > 0) && (
        <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-4" role="list" aria-label="Avisos del día">
          {data.rejectedToday > 0 && (
            <Link role="listitem" to="/accesos" className="group flex items-center gap-3 rounded-2xl bg-red-50 p-3.5 text-red-800 ring-1 ring-red-200 transition-all hover:-translate-y-0.5 hover:shadow-card">
              <Ban className="size-5 shrink-0" aria-hidden="true" />
              <span className="min-w-0 flex-1 text-sm">
                <strong>{data.rejectedToday}</strong> {data.rejectedToday === 1 ? 'intento rechazado' : 'intentos rechazados'} hoy
              </span>
              <span className="text-xs font-semibold opacity-70 group-hover:opacity-100">Revisar</span>
            </Link>
          )}
          {data.outsideZoneToday > 0 && (
            <Link role="listitem" to="/accesos" className="group flex items-center gap-3 rounded-2xl bg-amber-50 p-3.5 text-amber-900 ring-1 ring-amber-200 transition-all hover:-translate-y-0.5 hover:shadow-card">
              <MapPinOff className="size-5 shrink-0" aria-hidden="true" />
              <span className="min-w-0 flex-1 text-sm">
                <strong>{data.outsideZoneToday}</strong> {data.outsideZoneToday === 1 ? 'registro fuera de zona' : 'registros fuera de zona'} hoy
              </span>
              <span className="text-xs font-semibold opacity-70 group-hover:opacity-100">Ver mapa</span>
            </Link>
          )}
          {data.pendingIncidences > 0 && (
            <Link role="listitem" to="/incidencias" className="group flex items-center gap-3 rounded-2xl bg-sky-50 p-3.5 text-sky-900 ring-1 ring-sky-200 transition-all hover:-translate-y-0.5 hover:shadow-card">
              <FileCheck2 className="size-5 shrink-0" aria-hidden="true" />
              <span className="min-w-0 flex-1 text-sm">
                <strong>{data.pendingIncidences}</strong> {data.pendingIncidences === 1 ? 'solicitud por aprobar' : 'solicitudes por aprobar'}
              </span>
              <span className="text-xs font-semibold opacity-70 group-hover:opacity-100">Aprobar</span>
            </Link>
          )}
          {noSchedule > 0 && (
            <Link role="listitem" to="/empleados" className="group flex items-center gap-3 rounded-2xl bg-orange-50 p-3.5 text-orange-900 ring-1 ring-orange-200 transition-all hover:-translate-y-0.5 hover:shadow-card">
              <Info className="size-5 shrink-0" aria-hidden="true" />
              <span className="min-w-0 flex-1 text-sm">
                <strong>{noSchedule}</strong> {noSchedule === 1 ? 'día sin horario asignado' : 'días sin horario asignado'} este mes
              </span>
              {hasRole('Admin') && <span className="text-xs font-semibold opacity-70 group-hover:opacity-100">Asignar</span>}
            </Link>
          )}
        </div>
      )}

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <Kpi
          label="Empleados activos"
          value={data ? data.activeEmployees.toLocaleString('es-MX') : '—'}
          hint={data ? `${data.presentToday} presentes hoy` : undefined}
          icon={<Users className="size-5" />}
          tone="brand"
        />
        <Kpi label="Llegadas puntuales" value={summary?.onTime ?? '—'} hint={<Delta value={rateDelta} />} icon={<UserCheck className="size-5" />} tone="good" />
        <Kpi
          label="Retardos del mes"
          value={summary?.late ?? '—'}
          hint={summary && summary.late > 0 ? `${formatMinutes(people.reduce((s, p) => s + p.lateMinutes, 0))} acumulados` : 'Sin retardos'}
          icon={<Clock3 className="size-5" />}
          tone={summary && summary.late > 0 ? 'warn' : 'violet'}
        />
        <Kpi
          label="Faltas del mes"
          value={summary?.absent ?? '—'}
          hint={avgWorked !== null ? `Jornada promedio ${formatMinutes(avgWorked)}` : undefined}
          icon={<UserX className="size-5" />}
          tone={summary && summary.absent > 0 ? 'bad' : 'good'}
        />
      </div>

      <div className="grid gap-6 lg:grid-cols-[1fr_20rem]">
        <Card className="p-5">
          <SectionTitle icon={CalendarClock} title="Asistencia de los últimos 14 días" subtitle="Puntuales, retardos y faltas por día." />
          {!data ? (
            <Skeleton className="h-40 w-full" />
          ) : trendBars.every((b) => b.parts.every((p) => p.value === 0)) ? (
            <p className="py-10 text-center text-sm text-slate-500">Todavía no hay asistencia calculada en estos días.</p>
          ) : (
            <>
              <StackedBars data={trendBars} caption="Asistencia diaria de los últimos 14 días" />
              <ul className="mt-4 flex flex-wrap gap-4 text-xs text-slate-600">
                {(['OnTime', 'Late', 'Absent'] as const).map((s) => (
                  <li key={s} className="flex items-center gap-1.5">
                    <span className="size-2.5 rounded-full" style={{ backgroundColor: statusColor[s] }} aria-hidden="true" />
                    {statusLabels[s]}
                  </li>
                ))}
              </ul>
            </>
          )}
        </Card>

        <Card className="flex flex-col items-center p-5">
          <h3 className="self-start font-semibold text-brand-900">Distribución del mes</h3>
          <div className="my-4">
            <Donut
              caption="Distribución de asistencia del mes"
              segments={[
                { label: 'Puntuales', value: summary?.onTime ?? 0, color: statusColor.OnTime },
                { label: 'Retardos', value: summary?.late ?? 0, color: statusColor.Late },
                { label: 'Faltas', value: summary?.absent ?? 0, color: statusColor.Absent },
                { label: 'Sin horario', value: noSchedule, color: statusColor.NoSchedule },
                { label: 'Justificados', value: summary?.justified ?? 0, color: statusColor.Justified },
              ]}
              center={
                <div>
                  <p className="text-3xl font-extrabold tabular-nums text-brand-900">{counted.toLocaleString('es-MX')}</p>
                  <p className="text-xs text-slate-500">días-persona</p>
                </div>
              }
            />
          </div>
        </Card>
      </div>

      <div className="grid gap-6 lg:grid-cols-2">
        <Card className="p-5">
          <SectionTitle icon={Radio} title="Tendencia de puntualidad" subtitle="Porcentaje de puntualidad por día, últimos 14 días." />
          {!data ? <Skeleton className="h-44 w-full" /> : <AreaChart data={rateSeries} caption="Puntualidad diaria de los últimos 14 días" />}
        </Card>

        <Card className="p-5">
          <SectionTitle
            icon={Clock3}
            title="¿A qué hora llega tu equipo?"
            subtitle={visibleHours.length > 0 ? `Hora pico: ${String(peakHour).padStart(2, '0')}:00 · primeras entradas del mes.` : 'Aún no hay entradas este mes.'}
          />
          {month.isPending ? (
            <Skeleton className="h-44 w-full" />
          ) : visibleHours.length === 0 ? (
            <p className="py-10 text-center text-sm text-slate-500">Sin entradas registradas este mes.</p>
          ) : (
            <div role="img" aria-label="Entradas por hora del día" className="flex h-44 items-end gap-1.5">
              {visibleHours.map(({ hour, count }) => (
                <div key={hour} className="group flex h-full min-w-0 flex-1 flex-col justify-end gap-1" title={`${String(hour).padStart(2, '0')}:00 · ${count} entradas`}>
                  <span className="text-center text-[10px] font-semibold tabular-nums text-slate-500 opacity-0 transition-opacity group-hover:opacity-100">{count}</span>
                  <div
                    className="animate-pop rounded-t-md transition-all group-hover:brightness-110"
                    style={{
                      height: `${(count / maxHour) * 100}%`,
                      minHeight: count > 0 ? 4 : 2,
                      background: count > 0 ? 'linear-gradient(to top, color-mix(in oklab, var(--color-accent-500) 55%, transparent), var(--color-accent-500))' : 'var(--color-slate-200)',
                      boxShadow: hour === peakHour && count > 0 ? '0 0 16px -4px var(--color-accent-400)' : undefined,
                    }}
                  />
                  <span className="text-center text-[10px] text-slate-500">{String(hour).padStart(2, '0')}</span>
                </div>
              ))}
            </div>
          )}
        </Card>
      </div>

      <div className="grid gap-6 lg:grid-cols-3">
        <Card className="p-5">
          <SectionTitle icon={Trophy} title="Más puntuales" subtitle="Mínimo 3 días calculados en el mes." />
          {month.isPending ? (
            <Skeleton className="h-40 w-full" />
          ) : ranking.length === 0 ? (
            <p className="text-sm text-slate-500">Aún no hay suficientes días para armar el ranking.</p>
          ) : (
            <ol className="space-y-2">
              {ranking.map((p, i) => (
                <li key={p.employeeId} className="flex items-center gap-3 rounded-xl bg-slate-50 p-2.5 ring-1 ring-slate-200/70">
                  <span
                    className={clsx(
                      'grid size-8 shrink-0 place-items-center rounded-full text-sm font-extrabold',
                      i === 0 ? 'bg-amber-400 text-amber-950' : i === 1 ? 'bg-slate-300 text-slate-800' : i === 2 ? 'bg-orange-300 text-orange-950' : 'bg-slate-100 text-slate-600',
                    )}
                    aria-label={`Lugar ${i + 1}`}
                  >
                    {i + 1}
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold text-slate-800">{p.name}</p>
                    <p className="truncate text-xs text-slate-500">{p.department ?? 'Sin departamento'}</p>
                  </div>
                  <span className="text-sm font-extrabold tabular-nums text-emerald-600">{p.rate}%</span>
                </li>
              ))}
            </ol>
          )}
        </Card>

        <Card className="p-5">
          <SectionTitle icon={ShieldAlert} title="Requieren atención" subtitle="Más faltas y minutos de retardo en el mes." />
          {month.isPending ? (
            <Skeleton className="h-40 w-full" />
          ) : attention.length === 0 ? (
            <p className="rounded-xl bg-emerald-50 p-3 text-sm text-emerald-800 ring-1 ring-emerald-200">Nadie tiene faltas ni retardos este mes. 🎉</p>
          ) : (
            <ul className="space-y-2">
              {attention.map((p) => (
                <li key={p.employeeId} className="flex items-center gap-3 rounded-xl bg-slate-50 p-2.5 ring-1 ring-slate-200/70">
                  <span className="grid size-8 shrink-0 place-items-center rounded-full bg-gradient-to-br from-accent-500 to-violet-glow text-xs font-bold text-white" aria-hidden="true">
                    {p.name.slice(0, 1).toUpperCase()}
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold text-slate-800">{p.name}</p>
                    <p className="truncate text-xs text-slate-500">
                      {p.absent > 0 && <span className="font-semibold text-red-600">{p.absent} {p.absent === 1 ? 'falta' : 'faltas'}</span>}
                      {p.absent > 0 && p.late > 0 && ' · '}
                      {p.late > 0 && (
                        <span className="text-amber-700">
                          {p.late} {p.late === 1 ? 'retardo' : 'retardos'} ({formatMinutes(p.lateMinutes)})
                        </span>
                      )}
                    </p>
                  </div>
                  <span className="text-xs font-bold tabular-nums text-slate-500">{p.rate ?? 0}%</span>
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card className="p-5">
          <SectionTitle icon={AlertTriangle} title="Alertas de hoy" subtitle="Lo que conviene revisar ahora." />
          {!data ? (
            <Skeleton className="h-40 w-full" />
          ) : data.alerts.length === 0 ? (
            <p className="rounded-xl bg-emerald-50 p-3 text-sm text-emerald-800 ring-1 ring-emerald-200">Sin alertas: nadie con turnos largos ni jornadas sin cerrar.</p>
          ) : (
            <ul className="space-y-2">
              {data.alerts.map((alert, i) => {
                const copy = alertCopy[alert.kind]
                const Icon = copy.icon
                return (
                  <li key={`${alert.employeeId}-${alert.kind}-${i}`} className="flex items-start gap-3 rounded-xl bg-slate-50 p-2.5 ring-1 ring-slate-200/70">
                    <span className={clsx('grid size-8 shrink-0 place-items-center rounded-lg', copy.tone)}>
                      <Icon className="size-4" aria-hidden="true" />
                    </span>
                    <div className="min-w-0">
                      <p className="truncate text-sm font-semibold text-slate-800">{alert.employeeName}</p>
                      <p className="text-xs text-slate-500">{alert.detail}</p>
                    </div>
                  </li>
                )
              })}
            </ul>
          )}
        </Card>
      </div>

      <div className="grid gap-6 lg:grid-cols-2">
        <Card className="p-5">
          <SectionTitle icon={Building2} title="Por departamento" subtitle="Puntualidad del mes por área." />
          {month.isPending ? (
            <Skeleton className="h-40 w-full" />
          ) : departments.length === 0 ? (
            <p className="text-sm text-slate-500">Aún no hay datos del mes.</p>
          ) : (
            <div className="space-y-3">
              {departments.slice(0, 8).map((d) => (
                <MeterRow
                  key={d.department}
                  label={d.department}
                  value={d.rate ?? 0}
                  total={100}
                  color={d.rate === null ? '#94a3b8' : d.rate >= 90 ? '#10b981' : d.rate >= 75 ? '#f59e0b' : '#ef4444'}
                  trailing={`${d.people} ${d.people === 1 ? 'persona' : 'personas'} · ${d.rate === null ? 's/d' : `${d.rate}%`}`}
                />
              ))}
            </div>
          )}
        </Card>

        <Card className="p-5">
          <SectionTitle icon={CalendarClock} title="Puntualidad por día de la semana" subtitle="Detecta qué días se complican más." />
          {month.isPending ? (
            <Skeleton className="h-40 w-full" />
          ) : (
            <div className="grid grid-cols-7 gap-2">
              {weekdays.map((w) => {
                const tone =
                  w.rate === null
                    ? 'bg-slate-100 text-slate-400 ring-slate-200'
                    : w.rate >= 90
                      ? 'bg-emerald-100 text-emerald-800 ring-emerald-200'
                      : w.rate >= 75
                        ? 'bg-amber-100 text-amber-800 ring-amber-200'
                        : 'bg-red-100 text-red-800 ring-red-200'
                return (
                  <div
                    key={w.index}
                    className={clsx('rounded-xl p-2 text-center ring-1', tone)}
                    title={`${w.label}: ${w.onTime} puntuales, ${w.late} retardos, ${w.absent} faltas`}
                  >
                    <p className="text-[11px] font-semibold uppercase">{w.label}</p>
                    <p className="mt-1 text-lg font-extrabold tabular-nums">{w.rate === null ? '—' : `${w.rate}%`}</p>
                    <p className="text-[10px] opacity-70">{w.onTime + w.late + w.absent} días</p>
                  </div>
                )
              })}
            </div>
          )}
        </Card>
      </div>

      <Card className="p-5">
        <SectionTitle
          icon={Radio}
          title="En turno ahora"
          subtitle={inside.length > 0 ? `${inside.length} ${inside.length === 1 ? 'persona' : 'personas'} con entrada y sin salida.` : undefined}
        />
        {month.isPending ? (
          <Skeleton className="h-12 w-full" />
        ) : inside.length === 0 ? (
          <p className="text-sm text-slate-500">Nadie está en turno en este momento.</p>
        ) : (
          <ul className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {inside.slice(0, 12).map((day) => (
              <InShiftCard key={day.employeeId} day={day} now={now} />
            ))}
          </ul>
        )}
        {inside.length > 12 && (
          <p className="mt-3 text-xs text-slate-500">
            y {inside.length - 12} más. Consulta todos en{' '}
            <Link to="/asistencia" className="font-semibold text-accent-700 underline">
              Asistencia
            </Link>
            .
          </p>
        )}
      </Card>
    </section>
  )
}

const activityText: Record<AccessKind, string> = {
  CheckIn: 'registró su entrada',
  MealStart: 'salió a comer',
  MealEnd: 'regresó de comer',
  CheckOut: 'registró su salida',
}

/** Accesos que llegan en vivo durante la sesión (canal en tiempo real). Solo aparece cuando hay actividad. */
function LiveFeed() {
  const { activity } = useRealtime()
  if (activity.length === 0) return null

  return (
    <Card className="overflow-hidden">
      <div className="flex items-center justify-between border-b border-slate-100 px-5 py-3">
        <h3 className="flex items-center gap-2 text-sm font-semibold text-brand-900">
          <Radio className="size-4 text-accent-600" aria-hidden="true" />
          Actividad en vivo
        </h3>
        <span className="text-xs text-slate-500">{activity.length} recientes</span>
      </div>
      <ul aria-live="polite" className="max-h-64 divide-y divide-slate-100 overflow-y-auto">
        {activity.map((item) => (
          <li key={`${item.employeeId}-${item.occurredAtUtc}-${item.kind}`} className="flex animate-fade-up items-center gap-3 px-5 py-2.5 text-sm">
            <span className="grid size-8 shrink-0 place-items-center rounded-full bg-gradient-to-br from-accent-500 to-violet-glow text-xs font-bold text-white" aria-hidden="true">
              {item.employeeName.slice(0, 1).toUpperCase()}
            </span>
            <p className="min-w-0 flex-1 truncate">
              <span className="font-semibold text-slate-900">{item.employeeName}</span> <span className="text-slate-600">{activityText[item.kind]}</span>
              {item.withinGeofence === false && <span className="ml-2 text-xs font-medium text-amber-700">fuera de la sede</span>}
            </p>
            <time dateTime={item.occurredAtUtc} className="shrink-0 tabular-nums text-xs text-slate-500">
              {formatTime(item.occurredAtUtc)}
            </time>
          </li>
        ))}
      </ul>
    </Card>
  )
}

function InShiftCard({ day, now }: { day: AttendanceDay; now: Date }) {
  const name = day.employeeName ?? 'Empleado'
  const minutes = day.firstCheckInUtc ? Math.max(0, Math.floor((now.getTime() - new Date(day.firstCheckInUtc).getTime()) / 60_000)) : 0
  return (
    <li className="flex items-center gap-3 rounded-xl bg-slate-50 p-3 ring-1 ring-slate-200/70">
      <span className="relative grid size-10 shrink-0 place-items-center rounded-full bg-gradient-to-br from-accent-500 to-violet-glow text-sm font-bold text-white">
        {name.slice(0, 1).toUpperCase()}
        <span className="absolute -bottom-0.5 -right-0.5 size-3 rounded-full bg-emerald-400 ring-2 ring-white" aria-hidden="true" />
      </span>
      <div className="min-w-0 flex-1">
        <p className="truncate text-sm font-medium text-slate-800">{name}</p>
        <p className="text-xs text-slate-500">
          Entró a las {formatTime(day.firstCheckInUtc)}
          {day.status === 'Late' && <span className="ml-1 font-medium text-amber-600">· retardo</span>}
        </p>
      </div>
      <span className="shrink-0 text-xs font-semibold tabular-nums text-slate-500">{formatMinutes(minutes)}</span>
    </li>
  )
}
