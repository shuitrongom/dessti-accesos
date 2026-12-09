import clsx from 'clsx'
import {
  CalendarDays,
  ChevronLeft,
  ChevronRight,
  Clock3,
  FileArchive,
  FileSpreadsheet,
  FileText,
  Flame,
  List,
  Percent,
  Sunrise,
  Timer,
  TrendingUp,
} from 'lucide-react'
import { useMemo, useState } from 'react'
import { downloadFile } from '../api/client'
import { useAccessHistory, useAttendance } from '../api/queries'
import { EmployeePicker, type PickedEmployee } from '../components/EmployeePicker'
import type { AccessMovement, AttendanceDay, AttendanceStatus } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { MovementDetailModal, MovementRow } from '../components/AccessMovements'
import { Donut } from '../components/charts'
import { RangePicker } from '../components/RangePicker'
import { Button, Card, EmptyState, ErrorState, Kpi, Modal, PageHeader, SelectField, Skeleton, Spinner, StatusBadge } from '../components/ui'
import { formatDate, formatMinutes, formatTime, statusLabels } from '../lib/format'
import { minutesToClock, monthGrid, personalStats, presetRange, type DateRange, type RangePreset } from '../lib/history'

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

/** Fondo suave por estatus para las celdas del calendario. */
const statusCell: Record<AttendanceStatus, string> = {
  NoSchedule: 'bg-orange-50 ring-orange-200 text-orange-900',
  Pending: 'bg-slate-50 ring-slate-200 text-slate-700',
  OnTime: 'bg-emerald-50 ring-emerald-200 text-emerald-900',
  Late: 'bg-amber-50 ring-amber-200 text-amber-900',
  Absent: 'bg-red-50 ring-red-200 text-red-900',
  Holiday: 'bg-sky-50 ring-sky-200 text-sky-900',
  RestDay: 'bg-violet-50 ring-violet-200 text-violet-900',
  Justified: 'bg-teal-50 ring-teal-200 text-teal-900',
}

const LIST_PAGE_SIZE = 25
const weekHeader = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom']

export function AttendancePage() {
  const { user, hasRole } = useAuth()
  const isManager = hasRole('Admin', 'Supervisor')

  const [preset, setPreset] = useState<RangePreset>('month')
  const [range, setRange] = useState<DateRange>(() => presetRange('month'))
  const [picked, setPicked] = useState<PickedEmployee | null>(null)
  const employeeId = picked?.id ?? ''
  const [statusFilter, setStatusFilter] = useState<'' | AttendanceStatus | 'attempts'>('')
  const [view, setView] = useState<'calendar' | 'list'>('calendar')
  const [listPage, setListPage] = useState(1)
  const [openDay, setOpenDay] = useState<AttendanceDay | null>(null)

  // Una sola persona: el empleado, o el supervisor/administrador con un empleado elegido.
  const singlePerson = !isManager || employeeId !== ''
  const { from, to } = range
  const rangeValid = from !== '' && to !== '' && from <= to

  const report = useAttendance({ employeeId: employeeId || undefined, from, to }, rangeValid)

  // El nombre viene en cada día desde el servidor: sirve para equipos de cualquier tamaño.
  const names = useMemo(() => new Map((report.data?.days ?? []).map((d) => [d.employeeId, d.employeeName ?? null])), [report.data])
  const nameOf = (id: string) =>
    names.get(id) ?? (id === picked?.id ? picked.name : id === user?.employeeId ? (user?.fullName ?? 'Empleado') : 'Empleado')

  const [exporting, setExporting] = useState<'pdf' | 'xlsx' | 'zip' | null>(null)

  /** Expediente de jornada (ZIP) de la persona del periodo: lo puede pedir el propio empleado. */
  async function exportDossier() {
    const target = employeeId || user?.employeeId
    if (!target) return
    setExporting('zip')
    setExportError(null)
    try {
      await downloadFile(`/api/compliance/dossier.zip?employeeId=${target}&from=${from}&to=${to}`, `expediente_${from}_${to}.zip`)
    } catch (error) {
      setExportError(error instanceof Error ? error.message : 'No se pudo generar el expediente.')
    } finally {
      setExporting(null)
    }
  }
  const [exportError, setExportError] = useState<string | null>(null)

  /** El servidor genera el documento con los mismos filtros de la consulta. */
  async function exportReport(format: 'pdf' | 'xlsx') {
    setExporting(format)
    setExportError(null)
    try {
      const query = new URLSearchParams({ from, to })
      if (employeeId) query.set('employeeId', employeeId)
      await downloadFile(`/api/attendance/report.${format}?${query.toString()}`, `asistencia_${from}_${to}.${format}`)
    } catch (error) {
      setExportError(error instanceof Error ? error.message : 'No se pudo generar el documento.')
    } finally {
      setExporting(null)
    }
  }

  const allDays = useMemo(() => [...(report.data?.days ?? [])].sort((a, b) => b.date.localeCompare(a.date)), [report.data])
  const days =
    statusFilter === ''
      ? allDays
      : statusFilter === 'attempts'
        ? allDays.filter((d) => d.rejectedAttempts > 0)
        : allDays.filter((d) => d.status === statusFilter)
  const stats = useMemo(() => personalStats(allDays), [allDays])
  const summary = report.data?.summary

  const totalListPages = Math.max(1, Math.ceil(days.length / LIST_PAGE_SIZE))
  const pageDays = days.slice((listPage - 1) * LIST_PAGE_SIZE, listPage * LIST_PAGE_SIZE)

  return (
    <>
      <PageHeader
        title={isManager ? 'Asistencia' : 'Historial de asistencia'}
        description={isManager ? 'Puntualidad, faltas y horas de tu equipo, día por día.' : 'Tu puntualidad, tus horas y cada día de tu historial.'}
        actions={
          <>
            <Button variant="secondary" loading={exporting === 'xlsx'} disabled={allDays.length === 0 || exporting !== null} onClick={() => void exportReport('xlsx')}>
              <FileSpreadsheet className="size-4" aria-hidden="true" />
              Excel
            </Button>
            <Button loading={exporting === 'pdf'} disabled={allDays.length === 0 || exporting !== null} onClick={() => void exportReport('pdf')}>
              <FileText className="size-4" aria-hidden="true" />
              PDF
            </Button>
            {user?.employeeId && singlePerson && (
              <Button
                variant="secondary"
                loading={exporting === 'zip'}
                disabled={exporting !== null}
                title="Asistencia, bitácora, jornada semanal, incidencias e integridad, con huella SHA-256 de cada archivo"
                onClick={() => void exportDossier()}
              >
                <FileArchive className="size-4" aria-hidden="true" />
                Expediente
              </Button>
            )}
          </>
        }
      />
      {exportError && (
        <p role="alert" className="mb-4 text-sm text-red-600">
          {exportError}
        </p>
      )}

      <Card className="mb-6 space-y-4 p-4 sm:p-5">
        <RangePicker
          preset={preset}
          range={range}
          // El historial completo es por persona; para todo el equipo el servidor admite hasta un año.
          presets={singlePerson ? undefined : ['today', 'week', 'month', 'lastMonth', 'quarter', 'year']}
          onChange={(nextPreset, nextRange) => {
            setPreset(nextPreset)
            setRange(nextRange)
            setListPage(1)
          }}
        />
        <div className={clsx('grid gap-4 sm:grid-cols-2', isManager ? 'lg:grid-cols-3' : 'lg:max-w-xl')}>
          <SelectField
            label="Tipo de registro"
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value as typeof statusFilter)
              setListPage(1)
            }}
          >
            <option value="">Todos</option>
            <option value="OnTime">Puntual</option>
            <option value="Late">Retardo</option>
            <option value="Absent">Falta</option>
            <option value="Justified">Justificado</option>
            <option value="Pending">En curso</option>
            <option value="Holiday">Festivo</option>
            <option value="RestDay">Descanso</option>
            <option value="NoSchedule">Sin horario</option>
            <option value="attempts">Con intentos rechazados</option>
          </SelectField>
          {isManager && (
            <EmployeePicker
              label="Empleado"
              value={picked}
              allLabel="Todos los empleados"
              onChange={(next) => {
                setPicked(next)
                setListPage(1)
                // Al volver a "todos", el historial completo excede el límite de un año.
                if (next === null && preset === 'all') {
                  setPreset('year')
                  setRange(presetRange('year'))
                }
              }}
            />
          )}
        </div>
      </Card>

      {report.isError && (
        <Card className="mb-6">
          <ErrorState message={report.error instanceof Error ? report.error.message : 'No se pudo cargar la asistencia.'} onRetry={() => void report.refetch()} />
        </Card>
      )}

      {/* Indicadores del periodo */}
      {report.isPending && rangeValid ? (
        <div className="mb-6 grid grid-cols-2 gap-4 lg:grid-cols-4">
          {Array.from({ length: 4 }, (_, i) => (
            <Skeleton key={i} className="h-32 rounded-card" />
          ))}
        </div>
      ) : (
        report.data && (
          <section aria-label="Indicadores del periodo" className="mb-6 grid gap-4 lg:grid-cols-[1fr_17rem]">
            <div className="grid grid-cols-2 gap-4 xl:grid-cols-3">
              <Kpi
                label="Puntualidad"
                value={`${Math.round(stats.punctuality * 100)}%`}
                hint={`${stats.onTime} de ${stats.workdays} días laborales`}
                icon={<Percent className="size-5" />}
                tone={stats.punctuality >= 0.9 ? 'good' : stats.punctuality >= 0.75 ? 'warn' : 'bad'}
              />
              <Kpi
                label="Asistencia"
                value={`${Math.round(stats.attendance * 100)}%`}
                hint={`${stats.absent} ${stats.absent === 1 ? 'falta' : 'faltas'} · ${stats.late} ${stats.late === 1 ? 'retardo' : 'retardos'}`}
                icon={<TrendingUp className="size-5" />}
                tone={stats.absent === 0 ? 'good' : 'warn'}
              />
              <Kpi
                label="Horas trabajadas"
                value={formatMinutes(summary?.totalWorkedMinutes ?? 0)}
                hint={stats.averageWorkedMinutes > 0 ? `Promedio ${formatMinutes(stats.averageWorkedMinutes)} por día` : undefined}
                icon={<Clock3 className="size-5" />}
                tone="brand"
              />
              {singlePerson ? (
                <>
                  <Kpi
                    label="Racha puntual"
                    value={`${stats.currentStreak} ${stats.currentStreak === 1 ? 'día' : 'días'}`}
                    hint={`Mejor racha del periodo: ${stats.bestStreak}`}
                    icon={<Flame className="size-5" />}
                    tone="violet"
                  />
                  <Kpi
                    label="Entrada promedio"
                    value={stats.averageCheckInMinutes === null ? '—' : minutesToClock(stats.averageCheckInMinutes)}
                    hint="Hora habitual de llegada"
                    icon={<Sunrise className="size-5" />}
                    tone="brand"
                  />
                  <Kpi
                    label="Retardo acumulado"
                    value={formatMinutes(stats.lateMinutes)}
                    hint={
                      stats.earlyLeaveMinutes > 0 || stats.mealOverMinutes > 0
                        ? `Salidas anticipadas ${formatMinutes(stats.earlyLeaveMinutes)} · exceso de comida ${formatMinutes(stats.mealOverMinutes)}`
                        : 'Sin salidas anticipadas ni exceso de comida'
                    }
                    icon={<Timer className="size-5" />}
                    tone={stats.lateMinutes === 0 ? 'good' : 'warn'}
                  />
                </>
              ) : (
                <>
                  <Kpi label="Retardos" value={summary?.late ?? 0} hint={`${formatMinutes(stats.lateMinutes)} acumulados`} icon={<Timer className="size-5" />} tone="warn" />
                  <Kpi label="Faltas" value={summary?.absent ?? 0} icon={<CalendarDays className="size-5" />} tone={(summary?.absent ?? 0) > 0 ? 'bad' : 'good'} />
                  <Kpi
                    label="Sin salida registrada"
                    value={stats.missingCheckOuts}
                    hint={stats.rejectedAttempts > 0 ? `${stats.rejectedAttempts} intentos rechazados` : undefined}
                    icon={<Clock3 className="size-5" />}
                    tone={stats.missingCheckOuts > 0 ? 'warn' : 'good'}
                  />
                </>
              )}
            </div>

            <Card className="flex flex-col items-center justify-center p-5">
              <h2 className="self-start text-sm font-semibold text-brand-900">Distribución</h2>
              <div className="my-3">
                <Donut
                  size={150}
                  caption="Distribución de días laborales"
                  segments={[
                    { label: 'Puntuales', value: stats.onTime, color: statusColor.OnTime },
                    { label: 'Retardos', value: stats.late, color: statusColor.Late },
                    { label: 'Faltas', value: stats.absent, color: statusColor.Absent },
                  ]}
                  center={
                    <div>
                      <p className="text-2xl font-extrabold tabular-nums text-brand-900">{stats.workdays}</p>
                      <p className="text-[11px] text-slate-500">días laborales</p>
                    </div>
                  }
                />
              </div>
              <ul className="flex flex-wrap justify-center gap-3 text-xs text-slate-600">
                {(['OnTime', 'Late', 'Absent'] as const).map((s) => (
                  <li key={s} className="flex items-center gap-1.5">
                    <span className="size-2.5 rounded-full" style={{ backgroundColor: statusColor[s] }} aria-hidden="true" />
                    {statusLabels[s]}
                  </li>
                ))}
              </ul>
            </Card>
          </section>
        )
      )}

      {/* Vista: calendario (una persona) o lista */}
      {report.data && (
        <Card className="overflow-hidden">
          <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 px-5 py-3">
            <h2 className="font-semibold text-brand-900">
              {singlePerson ? (employeeId ? nameOf(employeeId) : 'Día por día') : 'Detalle por día'}
            </h2>
            {singlePerson && (
              <div role="radiogroup" aria-label="Vista" className="flex rounded-xl bg-slate-100 p-1">
                {(
                  [
                    ['calendar', 'Calendario', CalendarDays],
                    ['list', 'Lista', List],
                  ] as const
                ).map(([value, label, Icon]) => (
                  <button
                    key={value}
                    type="button"
                    role="radio"
                    aria-checked={view === value}
                    onClick={() => setView(value)}
                    className={clsx(
                      'flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-sm font-medium transition-all',
                      view === value ? 'bg-white text-brand-900 shadow-sm' : 'text-slate-500 hover:text-slate-800',
                    )}
                  >
                    <Icon className="size-4" aria-hidden="true" />
                    {label}
                  </button>
                ))}
              </div>
            )}
          </div>

          {allDays.length === 0 ? (
            <EmptyState title="Sin registros" description="No hay información de asistencia para el periodo seleccionado." />
          ) : singlePerson && view === 'calendar' ? (
            <AttendanceCalendar days={days} range={range} onOpen={setOpenDay} />
          ) : days.length === 0 ? (
            <EmptyState title="Sin coincidencias" description="Ningún día coincide con el tipo de registro elegido." />
          ) : (
            <>
              <div className="overflow-x-auto">
                <table className="w-full min-w-[56rem] text-left text-sm">
                  <caption className="sr-only">Detalle de asistencia por día, con entrada, comida y salida</caption>
                  <thead className="border-b border-slate-200 text-xs uppercase tracking-wide text-slate-500">
                    <tr>
                      <th scope="col" className="px-4 py-3 font-semibold">Fecha</th>
                      {!singlePerson && <th scope="col" className="px-4 py-3 font-semibold">Empleado</th>}
                      <th scope="col" className="px-4 py-3 font-semibold">Estatus</th>
                      <th scope="col" className="px-3 py-3 font-semibold">Entrada</th>
                      <th scope="col" className="px-3 py-3 font-semibold">Salida a comer</th>
                      <th scope="col" className="px-3 py-3 font-semibold">Regreso</th>
                      <th scope="col" className="px-3 py-3 font-semibold">Salida</th>
                      <th scope="col" className="px-4 py-3 text-right font-semibold">Tiempo trabajado</th>
                      <th scope="col" className="px-4 py-3 text-right font-semibold">Intentos</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {pageDays.map((day) => (
                      <tr
                        key={`${day.employeeId}-${day.date}`}
                        className="cursor-pointer hover:bg-slate-50"
                        onClick={() => setOpenDay(day)}
                      >
                        <td className="whitespace-nowrap px-4 py-3 font-medium">
                          <button type="button" className="text-left capitalize hover:underline" onClick={() => setOpenDay(day)}>
                            {formatDate(day.date, { weekday: 'short', day: '2-digit', month: 'short', year: 'numeric' })}
                          </button>
                        </td>
                        {!singlePerson && <td className="px-4 py-3">{nameOf(day.employeeId)}</td>}
                        <td className="px-4 py-3">
                          <StatusBadge status={day.status} />
                          {day.lateMinutes > 0 && <span className="ml-2 text-xs text-slate-500">+{day.lateMinutes} min</span>}
                        </td>
                        <td className="px-3 py-3 tabular-nums">{formatTime(day.firstCheckInUtc)}</td>
                        <td className="px-3 py-3 tabular-nums">{formatTime(day.mealStartUtc)}</td>
                        <td className="px-3 py-3 tabular-nums">
                          {formatTime(day.mealEndUtc)}
                          {day.mealOverMinutes > 0 && (
                            <span className="ml-1.5 whitespace-nowrap text-xs font-medium text-amber-700">+{day.mealOverMinutes} min</span>
                          )}
                        </td>
                        <td className="px-3 py-3 tabular-nums">
                          {formatTime(day.lastCheckOutUtc)}
                          {day.missingCheckOut && <span className="ml-2 text-xs font-medium text-amber-700">Sin salida</span>}
                        </td>
                        <td className="px-4 py-3 text-right tabular-nums">{formatMinutes(day.workedMinutes)}</td>
                        <td className="px-4 py-3 text-right">
                          {day.rejectedAttempts > 0 ? (
                            <span
                              className="rounded-full bg-red-100 px-2 py-0.5 text-xs font-semibold text-red-800"
                              title="Intentos rechazados: fuera de la geocerca, sin ubicación o fuera de orden"
                            >
                              {day.rejectedAttempts}
                            </span>
                          ) : (
                            <span className="text-xs text-slate-400">0</span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {totalListPages > 1 && (
                <nav aria-label="Paginación" className="flex items-center justify-between gap-3 border-t border-slate-100 px-5 py-3 text-sm">
                  <p className="text-slate-500">
                    {(listPage - 1) * LIST_PAGE_SIZE + 1}–{Math.min(days.length, listPage * LIST_PAGE_SIZE)} de {days.length} días
                  </p>
                  <div className="flex items-center gap-2">
                    <Button variant="secondary" disabled={listPage <= 1} onClick={() => setListPage((p) => p - 1)}>
                      <ChevronLeft className="size-4" aria-hidden="true" />
                      Anterior
                    </Button>
                    <span className="tabular-nums text-slate-500">
                      {listPage} / {totalListPages}
                    </span>
                    <Button variant="secondary" disabled={listPage >= totalListPages} onClick={() => setListPage((p) => p + 1)}>
                      Siguiente
                      <ChevronRight className="size-4" aria-hidden="true" />
                    </Button>
                  </div>
                </nav>
              )}
            </>
          )}
        </Card>
      )}

      <DayDetailModal day={openDay} employeeName={openDay ? nameOf(openDay.employeeId) : ''} onClose={() => setOpenDay(null)} />
    </>
  )
}

/* ───────────── Calendario mensual (heatmap por estatus) ───────────── */

function AttendanceCalendar({ days, range, onOpen }: { days: AttendanceDay[]; range: DateRange; onOpen: (day: AttendanceDay) => void }) {
  const byDate = useMemo(() => new Map(days.map((d) => [d.date, d])), [days])
  const [toYear, toMonth] = range.to.split('-').map(Number)
  const [fromYear, fromMonth] = range.from.split('-').map(Number)
  const last = { year: toYear ?? 2026, month: (toMonth ?? 1) - 1 }
  const first = { year: fromYear ?? 2026, month: (fromMonth ?? 1) - 1 }
  const [cursor, setCursor] = useState(last)

  // Si cambia el periodo, el calendario salta al último mes del rango.
  const [rangeKey, setRangeKey] = useState(`${range.from}|${range.to}`)
  if (rangeKey !== `${range.from}|${range.to}`) {
    setRangeKey(`${range.from}|${range.to}`)
    setCursor(last)
  }

  const index = (c: { year: number; month: number }) => c.year * 12 + c.month
  const canPrev = index(cursor) > index(first)
  const canNext = index(cursor) < index(last)
  const move = (delta: number) => {
    const total = index(cursor) + delta
    setCursor({ year: Math.floor(total / 12), month: total % 12 })
  }

  const cells = monthGrid(cursor.year, cursor.month)
  const title = new Intl.DateTimeFormat('es-MX', { month: 'long', year: 'numeric' }).format(new Date(cursor.year, cursor.month, 1))
  const monthDays = days.filter((d) => {
    const [y, m] = d.date.split('-').map(Number)
    return y === cursor.year && (m ?? 0) - 1 === cursor.month
  })
  const monthStats = personalStats(monthDays)

  return (
    <div className="p-4 sm:p-6">
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={() => move(-1)}
            disabled={!canPrev}
            aria-label="Mes anterior"
            className="grid size-9 place-items-center rounded-xl ring-1 ring-slate-200 transition-colors hover:bg-slate-50 disabled:opacity-40"
          >
            <ChevronLeft className="size-5" aria-hidden="true" />
          </button>
          <h3 className="min-w-40 text-center text-lg font-bold capitalize text-brand-900" aria-live="polite">
            {title}
          </h3>
          <button
            type="button"
            onClick={() => move(1)}
            disabled={!canNext}
            aria-label="Mes siguiente"
            className="grid size-9 place-items-center rounded-xl ring-1 ring-slate-200 transition-colors hover:bg-slate-50 disabled:opacity-40"
          >
            <ChevronRight className="size-5" aria-hidden="true" />
          </button>
        </div>
        <p className="text-sm text-slate-500">
          <span className="font-semibold text-brand-900">{Math.round(monthStats.punctuality * 100)}%</span> puntualidad ·{' '}
          {formatMinutes(monthStats.workedMinutes)} trabajadas
        </p>
      </div>

      <div className="grid grid-cols-7 gap-1.5 sm:gap-2" role="grid" aria-label={`Asistencia de ${title}`}>
        {weekHeader.map((label) => (
          <div key={label} role="columnheader" className="pb-1 text-center text-[11px] font-semibold uppercase tracking-wide text-slate-400">
            {label}
          </div>
        ))}
        {cells.map((cell) => {
          const day = byDate.get(cell.date)
          const dayNumber = Number(cell.date.slice(8))
          const content = (
            <>
              <span className="flex items-start justify-between">
                <span className={clsx('text-xs font-bold sm:text-sm', cell.isToday && 'grid size-6 place-items-center rounded-full bg-brand-900 text-white')}>
                  {dayNumber}
                </span>
                {day && day.rejectedAttempts > 0 && (
                  <span className="size-2 rounded-full bg-red-500" title={`${day.rejectedAttempts} intentos rechazados`} aria-hidden="true" />
                )}
              </span>
              {day && (
                <span className="mt-auto hidden text-left sm:block">
                  <span className="block truncate text-[11px] font-semibold">{statusLabels[day.status]}</span>
                  {day.firstCheckInUtc && <span className="block text-[11px] tabular-nums opacity-80">{formatTime(day.firstCheckInUtc)}</span>}
                </span>
              )}
              {day && <span className="mt-auto block h-1.5 w-full rounded-full sm:hidden" style={{ backgroundColor: statusColor[day.status] }} aria-hidden="true" />}
            </>
          )
          const base = 'flex aspect-square flex-col rounded-xl p-1.5 ring-1 transition-all sm:aspect-[4/3] sm:p-2'
          return (
            <div key={cell.date} role="gridcell" className={clsx(!cell.inMonth && 'opacity-35')}>
              {day ? (
                <button
                  type="button"
                  onClick={() => onOpen(day)}
                  aria-label={`${formatDate(cell.date, { weekday: 'long', day: 'numeric', month: 'long' })}: ${statusLabels[day.status]}`}
                  className={clsx(base, statusCell[day.status], 'w-full hover:-translate-y-0.5 hover:shadow-md')}
                >
                  {content}
                </button>
              ) : (
                <div className={clsx(base, cell.isFuture ? 'bg-white ring-slate-100 text-slate-300' : 'bg-slate-50/60 ring-slate-100 text-slate-400')}>
                  {content}
                </div>
              )}
            </div>
          )
        })}
      </div>

      <ul className="mt-5 flex flex-wrap gap-x-4 gap-y-2 text-xs text-slate-600">
        {(['OnTime', 'Late', 'Absent', 'Justified', 'Holiday', 'RestDay', 'Pending', 'NoSchedule'] as const).map((s) => (
          <li key={s} className="flex items-center gap-1.5">
            <span className="size-2.5 rounded-full" style={{ backgroundColor: statusColor[s] }} aria-hidden="true" />
            {statusLabels[s]}
          </li>
        ))}
        <li className="flex items-center gap-1.5">
          <span className="size-2 rounded-full bg-red-500" aria-hidden="true" />
          Con intentos rechazados
        </li>
      </ul>
    </div>
  )
}

/* ───────────── Detalle de un día ───────────── */

function DayDetailModal({ day, employeeName, onClose }: { day: AttendanceDay | null; employeeName: string; onClose: () => void }) {
  const movements = useAccessHistory(
    { employeeId: day?.employeeId, from: day?.date ?? '', to: day?.date ?? '', page: 1, pageSize: 100 },
    day !== null,
  )
  const [selected, setSelected] = useState<AccessMovement | null>(null)
  const timeZone = movements.data?.timeZoneId ?? Intl.DateTimeFormat().resolvedOptions().timeZone
  // La bitácora llega del más reciente al más antiguo; en el detalle del día se lee en orden cronológico.
  const items = [...(movements.data?.items ?? [])].reverse()

  return (
    <>
      <Modal
        // Se mantiene abierto debajo del detalle del movimiento: al cerrar este, se vuelve al día (un <dialog> cerrado
        // por código dispara su onClose y cerraría todo).
        open={day !== null}
        title={day ? formatDate(day.date, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }) : ''}
        onClose={onClose}
      >
        {day && (
          <div className="space-y-5">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <p className="text-sm text-slate-500">{employeeName}</p>
                <div className="mt-1 flex items-center gap-2">
                  <StatusBadge status={day.status} />
                  {day.lateMinutes > 0 && <span className="text-xs font-medium text-amber-700">Retardo de {day.lateMinutes} min</span>}
                </div>
              </div>
              <div className="text-right">
                <p className="text-xs text-slate-500">Tiempo trabajado</p>
                <p className="text-2xl font-extrabold tabular-nums text-brand-900">{formatMinutes(day.workedMinutes)}</p>
              </div>
            </div>

            <ol className="grid grid-cols-2 gap-2 sm:grid-cols-4">
              {(
                [
                  ['Entrada', day.firstCheckInUtc],
                  ['Salida a comer', day.mealStartUtc],
                  ['Regreso', day.mealEndUtc],
                  ['Salida', day.lastCheckOutUtc],
                ] as const
              ).map(([label, value]) => (
                <li key={label} className={clsx('rounded-2xl px-3 py-2.5 ring-1', value ? 'bg-white ring-slate-200' : 'bg-slate-50 ring-slate-100')}>
                  <p className="text-[11px] font-medium uppercase tracking-wide text-slate-500">{label}</p>
                  <p className={clsx('text-lg font-bold tabular-nums', value ? 'text-brand-900' : 'text-slate-300')}>{formatTime(value)}</p>
                </li>
              ))}
            </ol>

            {(day.earlyLeaveMinutes > 0 || day.mealOverMinutes > 0 || day.missingCheckOut) && (
              <ul className="space-y-1.5 rounded-2xl bg-amber-50 px-4 py-3 text-sm text-amber-900 ring-1 ring-amber-200">
                {day.earlyLeaveMinutes > 0 && <li>Salida anticipada de {formatMinutes(day.earlyLeaveMinutes)}.</li>}
                {day.mealOverMinutes > 0 && <li>La comida excedió {formatMinutes(day.mealOverMinutes)} lo permitido.</li>}
                {day.missingCheckOut && <li>No se registró la salida.</li>}
              </ul>
            )}

            <div>
              <h3 className="mb-2 text-sm font-semibold text-brand-900">Movimientos del día</h3>
              {movements.isPending ? (
                <Spinner />
              ) : movements.isError ? (
                <p className="text-sm text-red-600">No se pudieron cargar los movimientos.</p>
              ) : items.length === 0 ? (
                <p className="rounded-2xl bg-slate-50 px-4 py-3 text-sm text-slate-500">No hubo movimientos este día.</p>
              ) : (
                <ol className="space-y-1">
                  {items.map((movement) => (
                    <MovementRow key={`${movement.outcome}-${movement.id}`} movement={movement} timeZone={timeZone} showEmployee={false} onOpen={setSelected} />
                  ))}
                </ol>
              )}
            </div>
          </div>
        )}
      </Modal>
      <MovementDetailModal movement={selected} timeZone={timeZone} onClose={() => setSelected(null)} />
    </>
  )
}
