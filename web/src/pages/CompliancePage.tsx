import clsx from 'clsx'
import {
  AlertTriangle,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  FileArchive,
  FileSpreadsheet,
  Fingerprint,
  Gavel,
  Scale,
  ShieldAlert,
  ShieldCheck,
  Timer,
  Users,
} from 'lucide-react'
import { Fragment, useState } from 'react'
import { downloadFile } from '../api/client'
import { useIntegrity, useWeeklyCompliance } from '../api/queries'
import type { ComplianceLevel, ComplianceRow, IntegrityStatus } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Button, Card, EmptyState, ErrorState, Field, Kpi, Modal, PageHeader, Skeleton, useToast } from '../components/ui'
import { formatDate, formatMinutes, toIsoDate } from '../lib/format'

const levelCopy: Record<ComplianceLevel, { label: string; tone: string }> = {
  Ok: { label: 'Cumple', tone: 'bg-emerald-100 text-emerald-800 ring-emerald-200' },
  Warning: { label: 'Atención', tone: 'bg-amber-100 text-amber-800 ring-amber-200' },
  Violation: { label: 'Infracción', tone: 'bg-red-100 text-red-800 ring-red-200' },
}

const integrityCopy: Record<IntegrityStatus, { title: string; detail: string; tone: string; icon: typeof ShieldCheck }> = {
  Verified: {
    title: 'Registro íntegro',
    detail: 'Todas las firmas y sellos coinciden: ningún registro fue alterado, borrado ni insertado con fecha pasada.',
    tone: 'from-emerald-600 to-teal-600',
    icon: ShieldCheck,
  },
  Partial: {
    title: 'Íntegro, con días por sellar',
    detail: 'No hay alteraciones. Los días más recientes se sellan automáticamente dos días después; los registros anteriores a las firmas se cubren con su sello.',
    tone: 'from-sky-600 to-indigo-600',
    icon: ShieldCheck,
  },
  Tampered: {
    title: 'Se detectaron alteraciones',
    detail: 'Hay registros cuyo contenido no coincide con su firma o sello. Revisa el detalle y conserva este reporte.',
    tone: 'from-red-600 to-rose-600',
    icon: ShieldAlert,
  },
}

function addDays(iso: string, days: number): string {
  const [y, m, d] = iso.split('-').map(Number)
  return toIsoDate(new Date(y ?? 2026, (m ?? 1) - 1, (d ?? 1) + days))
}

const hours = (minutes: number) => (minutes === 0 ? '—' : formatMinutes(minutes))

export function CompliancePage() {
  const { hasRole } = useAuth()
  const isAdmin = hasRole('Admin')
  const [date, setDate] = useState(() => toIsoDate(new Date()))
  const [expanded, setExpanded] = useState<string | null>(null)
  const [dossierFor, setDossierFor] = useState<ComplianceRow | null>(null)
  const [payrollOpen, setPayrollOpen] = useState(false)
  const week = useWeeklyCompliance(date)
  const data = week.data
  const year = data ? Number(data.weekStart.slice(0, 4)) : new Date().getFullYear()

  return (
    <>
      <PageHeader
        title="Cumplimiento LFT"
        description="Jornada semanal, horas extra dobles y triples y alertas de la reforma laboral, con evidencia íntegra para cualquier inspección."
        actions={
          <Button variant="secondary" onClick={() => setPayrollOpen(true)}>
            <FileSpreadsheet className="size-4" aria-hidden="true" />
            Prenómina
          </Button>
        }
      />

      <Card className="mb-6 overflow-hidden">
        <div className="relative overflow-hidden bg-gradient-to-br from-brand-900 via-brand-800 to-brand-700 px-6 py-5 text-white">
          <div className="absolute -right-16 -top-16 size-56 rounded-full bg-accent-500/25 blur-3xl" aria-hidden="true" />
          <div className="relative flex flex-wrap items-center justify-between gap-4">
            <div className="flex items-center gap-3">
              <span className="grid size-11 place-items-center rounded-2xl bg-white/10">
                <Scale className="size-6 text-accent-300" aria-hidden="true" />
              </span>
              <div>
                <p className="text-xs uppercase tracking-wide text-white/70">Reforma de las 40 horas · {year}</p>
                <p className="text-lg font-bold">
                  Jornada máxima {data?.legalWeeklyHours ?? '—'} h · extra doble hasta {data?.overtimeCapHours ?? '—'} h por semana
                </p>
                <p className="text-xs text-white/70">Máximo 4 h extra por día, 4 días por semana y 12 h de jornada total diaria. Lo que exceda se paga al triple.</p>
              </div>
            </div>
            <div className="flex items-center gap-2">
              <button
                type="button"
                aria-label="Semana anterior"
                onClick={() => setDate((d) => addDays(d, -7))}
                className="grid size-9 place-items-center rounded-xl bg-white/10 hover:bg-white/20"
              >
                <ChevronLeft className="size-5" aria-hidden="true" />
              </button>
              <p className="min-w-44 text-center text-sm font-semibold" aria-live="polite">
                {data ? `${formatDate(data.weekStart, { day: 'numeric', month: 'short' })} – ${formatDate(data.weekEnd, { day: 'numeric', month: 'short', year: 'numeric' })}` : '…'}
              </p>
              <button
                type="button"
                aria-label="Semana siguiente"
                onClick={() => setDate((d) => addDays(d, 7))}
                className="grid size-9 place-items-center rounded-xl bg-white/10 hover:bg-white/20"
              >
                <ChevronRight className="size-5" aria-hidden="true" />
              </button>
              <button type="button" onClick={() => setDate(toIsoDate(new Date()))} className="rounded-xl bg-white/10 px-3 py-2 text-xs font-semibold hover:bg-white/20">
                Esta semana
              </button>
            </div>
          </div>
        </div>
      </Card>

      {week.isError && (
        <Card className="mb-6">
          <ErrorState message="No se pudo calcular el cumplimiento de la semana." onRetry={() => void week.refetch()} />
        </Card>
      )}

      <div className="mb-6 grid grid-cols-2 gap-4 lg:grid-cols-4">
        <Kpi label="Personas evaluadas" value={data?.summary.people ?? '—'} icon={<Users className="size-5" />} tone="brand" />
        <Kpi
          label="Con infracciones"
          value={data?.summary.withViolations ?? '—'}
          hint={data ? `${data.summary.withWarnings} con alertas preventivas` : undefined}
          icon={<Gavel className="size-5" />}
          tone={data && data.summary.withViolations > 0 ? 'bad' : 'good'}
        />
        <Kpi
          label="Extra doble"
          value={data ? hours(data.summary.doubleMinutes) : '—'}
          hint={data ? `Triple: ${hours(data.summary.tripleMinutes)}` : undefined}
          icon={<Timer className="size-5" />}
          tone={data && data.summary.tripleMinutes > 0 ? 'bad' : 'warn'}
        />
        <Kpi
          label="Extra sin autorizar"
          value={data ? hours(data.summary.unauthorizedMinutes) : '—'}
          hint={data ? `Descanso o festivo trabajado: ${hours(data.summary.restDayMinutes)}` : undefined}
          icon={<AlertTriangle className="size-5" />}
          tone={data && data.summary.unauthorizedMinutes > 0 ? 'warn' : 'good'}
        />
      </div>

      {isAdmin && <IntegrityCard />}

      <Card className="overflow-hidden">
        <div className="border-b border-slate-100 px-5 py-3">
          <h2 className="font-semibold text-brand-900">Jornada por persona</h2>
          <p className="text-xs text-slate-500">Primero las infracciones. Abre una fila para ver cada día y los hallazgos.</p>
        </div>
        {week.isPending && (
          <div className="space-y-2 p-5">
            {Array.from({ length: 5 }, (_, i) => (
              <Skeleton key={i} className="h-12 w-full rounded-xl" />
            ))}
          </div>
        )}
        {data && data.rows.length === 0 && <EmptyState title="Sin personal" description="No hay empleados activos en tu alcance." />}
        {data && data.rows.length > 0 && (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[60rem] text-left text-sm">
              <caption className="sr-only">Cumplimiento de jornada por persona en la semana</caption>
              <thead className="border-b border-slate-200 text-xs uppercase tracking-wide text-slate-500">
                <tr>
                  <th scope="col" className="px-4 py-3 font-semibold">Persona</th>
                  <th scope="col" className="px-3 py-3 font-semibold">Semana</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">Trabajado</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">Ordinario</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">Doble</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">Triple</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">Sin autorizar</th>
                  <th scope="col" className="px-3 py-3 font-semibold">Estado</th>
                  <th scope="col" className="px-3 py-3"><span className="sr-only">Acciones</span></th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {data.rows.map((row) => {
                  const open = expanded === row.employeeId
                  const legal = row.week.legalWeeklyMinutes
                  const pct = legal === 0 ? 0 : Math.min(100, Math.round((row.week.ordinaryMinutes / legal) * 100))
                  return (
                    <Fragment key={row.employeeId}>
                      <tr className={clsx('hover:bg-slate-50', open && 'bg-slate-50')}>
                        <td className="px-4 py-3">
                          <button
                            type="button"
                            onClick={() => setExpanded(open ? null : row.employeeId)}
                            aria-expanded={open}
                            className="flex items-center gap-2 text-left"
                          >
                            <ChevronDown className={clsx('size-4 text-slate-400 transition-transform', open && 'rotate-180')} aria-hidden="true" />
                            <span>
                              <span className="block font-medium text-slate-900">{row.employeeName}</span>
                              <span className="text-xs text-slate-500">
                                {row.employeeNumber}
                                {row.department && ` · ${row.department}`}
                                {row.isMinor && <span className="ml-1 font-semibold text-red-700">· menor de edad</span>}
                              </span>
                            </span>
                          </button>
                        </td>
                        <td className="px-3 py-3">
                          <WeekBars row={row} />
                        </td>
                        <td className="px-3 py-3 text-right tabular-nums">{hours(row.week.workedMinutes)}</td>
                        <td className="px-3 py-3 text-right tabular-nums">
                          {hours(row.week.ordinaryMinutes)}
                          <span className="block h-1 overflow-hidden rounded-full bg-slate-100">
                            <span className={clsx('block h-full rounded-full', pct >= 90 ? 'bg-amber-500' : 'bg-emerald-500')} style={{ width: `${pct}%` }} />
                          </span>
                        </td>
                        <td className="px-3 py-3 text-right tabular-nums">{hours(row.week.doubleMinutes)}</td>
                        <td className={clsx('px-3 py-3 text-right tabular-nums', row.week.tripleMinutes > 0 && 'font-bold text-red-700')}>
                          {hours(row.week.tripleMinutes)}
                        </td>
                        <td className={clsx('px-3 py-3 text-right tabular-nums', row.week.unauthorizedOvertimeMinutes > 0 && 'text-amber-700')}>
                          {hours(row.week.unauthorizedOvertimeMinutes)}
                        </td>
                        <td className="px-3 py-3">
                          <span className={clsx('rounded-full px-2.5 py-0.5 text-xs font-semibold ring-1', levelCopy[row.week.level].tone)}>
                            {levelCopy[row.week.level].label}
                          </span>
                        </td>
                        <td className="px-3 py-3 text-right">
                          <Button variant="ghost" className="h-8 px-2 text-xs" onClick={() => setDossierFor(row)}>
                            <FileArchive className="size-4" aria-hidden="true" />
                            Expediente
                          </Button>
                        </td>
                      </tr>
                      {open && (
                        <tr className="bg-slate-50/70">
                          <td colSpan={9} className="px-6 pb-5 pt-1">
                            <RowDetail row={row} />
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <DossierModal row={dossierFor} onClose={() => setDossierFor(null)} />
      <PayrollModal open={payrollOpen} onClose={() => setPayrollOpen(false)} />
    </>
  )
}

/** Siete barras: ordinario (verde), extra (ámbar) y descanso trabajado (violeta). */
function WeekBars({ row }: { row: ComplianceRow }) {
  const max = Math.max(12 * 60, ...row.days.map((d) => d.workedMinutes))
  return (
    <div className="flex h-9 items-end gap-1" role="img" aria-label={`Horas por día de ${row.employeeName}`}>
      {row.days.map((day) => {
        const ordinary = day.isWorkday ? Math.min(day.workedMinutes, day.scheduledMinutes) : 0
        const extra = day.isWorkday ? day.extraMinutes : 0
        const rest = day.isWorkday ? 0 : day.workedMinutes
        return (
          <div key={day.date} className="flex h-full w-3 flex-col-reverse overflow-hidden rounded-sm bg-slate-100" title={`${formatDate(day.date, { weekday: 'short', day: 'numeric' })}: ${formatMinutes(day.workedMinutes)}`}>
            <span className="block bg-emerald-500" style={{ height: `${(ordinary / max) * 100}%` }} />
            <span className="block bg-amber-500" style={{ height: `${(extra / max) * 100}%` }} />
            <span className="block bg-violet-500" style={{ height: `${(rest / max) * 100}%` }} />
          </div>
        )
      })}
    </div>
  )
}

function RowDetail({ row }: { row: ComplianceRow }) {
  return (
    <div className="grid gap-4 lg:grid-cols-[1fr_1fr]">
      <ol className="grid grid-cols-7 gap-1.5">
        {row.days.map((day) => (
          <li key={day.date} className={clsx('rounded-xl px-2 py-2 text-center ring-1', day.isWorkday ? 'bg-white ring-slate-200' : 'bg-violet-50 ring-violet-100')}>
            <p className="text-[11px] font-semibold capitalize text-slate-500">{formatDate(day.date, { weekday: 'short', day: 'numeric' })}</p>
            <p className="text-sm font-bold tabular-nums text-brand-900">{day.workedMinutes ? formatMinutes(day.workedMinutes).replace(' min', '′') : '—'}</p>
            {day.extraMinutes > 0 && <p className="text-[11px] font-semibold text-amber-700">+{formatMinutes(day.extraMinutes)}</p>}
            {day.isHoliday && <p className="text-[10px] text-sky-700">Festivo</p>}
            {!day.isWorkday && !day.isHoliday && <p className="text-[10px] text-violet-700">Descanso</p>}
          </li>
        ))}
      </ol>
      <div>
        {row.week.findings.length === 0 ? (
          <p className="flex items-center gap-2 rounded-xl bg-emerald-50 px-3 py-2 text-sm text-emerald-800">
            <ShieldCheck className="size-4" aria-hidden="true" />
            Sin hallazgos esta semana.
          </p>
        ) : (
          <ul className="space-y-1.5">
            {row.week.findings.map((f, i) => (
              <li
                key={`${f.code}-${i}`}
                className={clsx(
                  'flex items-start gap-2 rounded-xl px-3 py-2 text-sm ring-1',
                  f.level === 'Violation' ? 'bg-red-50 text-red-900 ring-red-200' : 'bg-amber-50 text-amber-900 ring-amber-200',
                )}
              >
                <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                {f.message}
              </li>
            ))}
          </ul>
        )}
        <p className="mt-2 text-xs text-slate-500">
          Tiempo extra autorizado: {hours(row.week.authorizedOvertimeMinutes)} · días con extra: {row.week.daysWithOvertime}
        </p>
      </div>
    </div>
  )
}

function IntegrityCard() {
  const to = toIsoDate(new Date())
  const [from] = useState(() => addDays(to, -89))
  const [run, setRun] = useState(false)
  const report = useIntegrity(from, to, run)
  const data = report.data
  const copy = data ? integrityCopy[data.status] : null
  const Icon = copy?.icon ?? Fingerprint

  return (
    <Card className="mb-6 overflow-hidden">
      <div className={clsx('flex flex-wrap items-center gap-4 px-5 py-4 text-white bg-gradient-to-r', copy?.tone ?? 'from-slate-700 to-slate-800')}>
        <span className="grid size-11 place-items-center rounded-2xl bg-white/15">
          <Icon className="size-6" aria-hidden="true" />
        </span>
        <div className="min-w-0 flex-1">
          <p className="font-bold">{copy?.title ?? 'Integridad del registro de jornada'}</p>
          <p className="text-xs text-white/85">
            {copy?.detail ??
              'Cada registro lleva una firma HMAC y cada día se sella con una huella encadenada. Verifica los últimos 90 días contra la base.'}
          </p>
        </div>
        <Button variant="secondary" loading={report.isFetching} onClick={() => (run ? void report.refetch() : setRun(true))}>
          <Fingerprint className="size-4" aria-hidden="true" />
          {data ? 'Verificar de nuevo' : 'Verificar ahora'}
        </Button>
      </div>
      {report.isError && <p className="px-5 py-3 text-sm text-red-600">No se pudo verificar la integridad.</p>}
      {data && (
        <div className="grid gap-4 px-5 py-4 sm:grid-cols-[1fr_1.3fr]">
          <dl className="grid grid-cols-3 gap-3 text-center">
            {[
              ['Registros', data.eventsChecked],
              ['Días sellados', data.sealedDays],
              ['Firmas inválidas', data.signatureFailures],
              ['Sellos rotos', data.brokenSeals],
              ['Correcciones', data.addedAfterSeal],
              ['Sin sellar', data.unsealedDays],
            ].map(([label, value]) => (
              <div key={label as string} className="rounded-xl bg-slate-50 px-2 py-2">
                <dt className="text-[11px] text-slate-500">{label}</dt>
                <dd className="text-lg font-extrabold tabular-nums text-brand-900">{value}</dd>
              </div>
            ))}
          </dl>
          <div className="text-sm">
            <p className="text-slate-600">
              Cadena de sellos: <strong className={data.chainIntact ? 'text-emerald-700' : 'text-red-700'}>{data.chainIntact ? 'íntegra' : 'rota'}</strong>
            </p>
            {data.lastDigest && (
              <p className="mt-1 break-all font-mono text-[11px] text-slate-500" title="Huella del último sello del periodo">
                {data.lastDigest}
              </p>
            )}
            {data.issues.length > 0 && (
              <ul className="mt-2 max-h-36 space-y-1 overflow-y-auto">
                {data.issues.map((issue, i) => (
                  <li key={i} className="rounded-lg bg-red-50 px-2 py-1 text-xs text-red-800">
                    {issue.date && <strong className="mr-1">{formatDate(issue.date)}:</strong>}
                    {issue.message}
                  </li>
                ))}
              </ul>
            )}
          </div>
        </div>
      )}
    </Card>
  )
}

function DossierModal({ row, onClose }: { row: ComplianceRow | null; onClose: () => void }) {
  const today = toIsoDate(new Date())
  const [from, setFrom] = useState(() => addDays(today, -364))
  const [to, setTo] = useState(today)
  const [busy, setBusy] = useState(false)
  const toast = useToast()

  async function download() {
    if (!row) return
    setBusy(true)
    try {
      await downloadFile(`/api/compliance/dossier.zip?employeeId=${row.employeeId}&from=${from}&to=${to}`, `expediente_${row.employeeNumber}.zip`)
      onClose()
    } catch (error) {
      toast('error', error instanceof Error ? error.message : 'No se pudo generar el expediente.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal open={row !== null} title="Expediente de jornada" onClose={onClose}>
      {row && (
        <div className="space-y-4">
          <p className="text-sm text-slate-600">
            Paquete listo para una inspección de la STPS o un juicio laboral de <strong>{row.employeeName}</strong>: asistencia en PDF y Excel, bitácora de
            accesos, jornada semanal con horas extra, incidencias, verificación de integridad y un manifiesto con la huella SHA-256 de cada archivo.
          </p>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Desde" type="date" value={from} max={to} onChange={(e) => setFrom(e.target.value)} />
            <Field label="Hasta" type="date" value={to} min={from} max={today} onChange={(e) => setTo(e.target.value)} />
          </div>
          <p className="text-xs text-slate-500">La LFT pide conservar el último año de la relación laboral y uno más después de terminarla.</p>
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={onClose}>
              Cancelar
            </Button>
            <Button loading={busy} disabled={!from || !to || from > to} onClick={() => void download()}>
              <FileArchive className="size-4" aria-hidden="true" />
              Descargar expediente
            </Button>
          </div>
        </div>
      )}
    </Modal>
  )
}

function PayrollModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const now = new Date()
  const y = now.getFullYear()
  const m = now.getMonth()
  const presets = [
    { label: 'Quincena actual', from: toIsoDate(new Date(y, m, now.getDate() <= 15 ? 1 : 16)), to: toIsoDate(now.getDate() <= 15 ? new Date(y, m, 15) : new Date(y, m + 1, 0)) },
    { label: 'Quincena anterior', from: toIsoDate(now.getDate() <= 15 ? new Date(y, m - 1, 16) : new Date(y, m, 1)), to: toIsoDate(now.getDate() <= 15 ? new Date(y, m, 0) : new Date(y, m, 15)) },
    { label: 'Mes anterior', from: toIsoDate(new Date(y, m - 1, 1)), to: toIsoDate(new Date(y, m, 0)) },
  ]
  const [from, setFrom] = useState(presets[1]?.from ?? '')
  const [to, setTo] = useState(presets[1]?.to ?? '')
  const [busy, setBusy] = useState(false)
  const toast = useToast()

  async function download() {
    setBusy(true)
    try {
      await downloadFile(`/api/compliance/payroll.xlsx?from=${from}&to=${to}`, `prenomina_${from}_${to}.xlsx`)
      onClose()
    } catch (error) {
      toast('error', error instanceof Error ? error.message : 'No se pudo generar la prenómina.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal open={open} title="Prenómina" onClose={onClose}>
      <div className="space-y-4">
        <p className="text-sm text-slate-600">
          Excel por empleado con días laborados, retardos, faltas, incidencias (vacaciones, incapacidades, permisos) y horas extra dobles y triples, listo para
          capturar o importar en tu sistema de nómina.
        </p>
        <div className="flex flex-wrap gap-2">
          {presets.map((p) => (
            <button
              key={p.label}
              type="button"
              onClick={() => {
                setFrom(p.from)
                setTo(p.to)
              }}
              className={clsx(
                'rounded-full px-3 py-1.5 text-sm font-medium ring-1',
                from === p.from && to === p.to ? 'bg-brand-900 text-white ring-brand-900' : 'bg-white text-slate-600 ring-slate-200 hover:bg-slate-50',
              )}
            >
              {p.label}
            </button>
          ))}
        </div>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Desde" type="date" value={from} max={to} onChange={(e) => setFrom(e.target.value)} />
          <Field label="Hasta" type="date" value={to} min={from} onChange={(e) => setTo(e.target.value)} />
        </div>
        <p className="text-xs text-slate-500">Las horas extra se calculan por semana (lunes a domingo) y se asignan al periodo en que cierra cada semana.</p>
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button loading={busy} disabled={!from || !to || from > to} onClick={() => void download()}>
            <FileSpreadsheet className="size-4" aria-hidden="true" />
            Descargar Excel
          </Button>
        </div>
      </div>
    </Modal>
  )
}
