import clsx from 'clsx'
import {
  Ban,
  ChevronLeft,
  ChevronRight,
  CircleCheck,
  Clock3,
  Coffee,
  FileSpreadsheet,
  FileUp,
  Globe,
  History,
  LayoutList,
  MapPinOff,
  ShieldAlert,
  ShieldCheck,
  Smartphone,
  Table2,
  Timer,
  UserCheck,
} from 'lucide-react'
import { Fragment, useState } from 'react'
import { downloadFile } from '../api/client'
import { accessHistorySearch, useAccessHistory, useAccessSheet } from '../api/queries'
import type { AccessKind, AccessMovement, AccessSheetRow, MovementOutcome } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { MovementDetailModal, MovementRow } from '../components/AccessMovements'
import { EmployeePicker, type PickedEmployee } from '../components/EmployeePicker'
import { RangePicker } from '../components/RangePicker'
import { Button, Card, EmptyState, ErrorState, PageHeader, SelectField, Skeleton } from '../components/ui'
import { accessLabels, formatDate, formatMinutes } from '../lib/format'
import { groupByDay, presetRange, timeIn, type DateRange, type RangePreset } from '../lib/history'

const PAGE_SIZE = 50

type View = 'sheet' | 'log'

export function AccessHistoryPage() {
  const { hasRole } = useAuth()
  const isManager = hasRole('Admin', 'Supervisor')

  const [view, setView] = useState<View>('sheet')
  const [preset, setPreset] = useState<RangePreset>('week')
  const [range, setRange] = useState<DateRange>(() => presetRange('week'))
  const [kind, setKind] = useState<AccessKind | ''>('')
  const [outcome, setOutcome] = useState<MovementOutcome | ''>('')
  const [employee, setEmployee] = useState<PickedEmployee | null>(null)
  const [onlyIssues, setOnlyIssues] = useState(false)
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<AccessMovement | null>(null)

  const valid = range.from !== '' && range.to !== '' && range.from <= range.to
  const base = { from: range.from, to: range.to, employeeId: employee?.id }
  const logParams = { ...base, kind: kind || undefined, outcome: outcome || undefined, page, pageSize: PAGE_SIZE }
  const sheetParams = { ...base, onlyIssues, page, pageSize: PAGE_SIZE }

  // La bitácora siempre aporta los totales; en la vista de hoja basta con una fila por página.
  const history = useAccessHistory(view === 'log' ? logParams : { ...base, page: 1, pageSize: 1 }, valid)
  const sheet = useAccessSheet(sheetParams, valid && view === 'sheet')

  const reset = () => setPage(1)

  const [exporting, setExporting] = useState(false)
  const [exportError, setExportError] = useState<string | null>(null)
  async function exportExcel() {
    setExporting(true)
    setExportError(null)
    try {
      await downloadFile(`/api/access/history.xlsx?${accessHistorySearch(logParams, false)}`, `accesos_${range.from}_${range.to}.xlsx`)
    } catch (error) {
      setExportError(error instanceof Error ? error.message : 'No se pudo generar el archivo.')
    } finally {
      setExporting(false)
    }
  }

  /** Desde la hoja: abre la bitácora de esa persona en ese día. */
  function openDay(row: AccessSheetRow) {
    setEmployee({ id: row.employeeId, name: row.employeeName })
    setPreset('custom')
    setRange({ from: row.localDate, to: row.localDate })
    setKind('')
    setOutcome('')
    setView('log')
    setPage(1)
  }

  const summary = history.data?.summary
  const active = view === 'sheet' ? sheet : history
  const total = active.data?.total ?? 0
  const pageSize = active.data?.pageSize ?? PAGE_SIZE
  const totalPages = Math.max(1, Math.ceil(total / pageSize))
  const timeZone = sheet.data?.timeZoneId ?? history.data?.timeZoneId ?? Intl.DateTimeFormat().resolvedOptions().timeZone

  return (
    <>
      <PageHeader
        title="Historial de accesos"
        eyebrow={isManager ? 'Bitácora del personal' : 'Mis registros'}
        description={
          isManager
            ? 'Cada entrada, comida y salida del personal, con los intentos rechazados y desde dónde se hicieron.'
            : 'Cada entrada, comida y salida que registraste, y los intentos que no procedieron.'
        }
        actions={
          <Button variant="secondary" loading={exporting} disabled={!valid || !summary || summary.total === 0 || exporting} onClick={() => void exportExcel()}>
            <FileSpreadsheet className="size-4" aria-hidden="true" />
            Excel
          </Button>
        }
      />
      {exportError && (
        <p role="alert" className="mb-4 text-sm text-red-600">
          {exportError}
        </p>
      )}

      <Card className="relative z-20 mb-6 space-y-4 p-4 sm:p-5">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <RangePicker
            preset={preset}
            range={range}
            onChange={(nextPreset, nextRange) => {
              setPreset(nextPreset)
              setRange(nextRange)
              reset()
            }}
          />
          <div role="radiogroup" aria-label="Vista" className="inline-flex rounded-xl bg-slate-100 p-1">
            {[
              { value: 'sheet' as const, label: 'Por persona y día', icon: Table2 },
              { value: 'log' as const, label: 'Bitácora', icon: LayoutList },
            ].map(({ value, label, icon: Icon }) => (
              <button
                key={value}
                type="button"
                role="radio"
                aria-checked={view === value}
                onClick={() => {
                  setView(value)
                  reset()
                }}
                className={clsx(
                  'flex items-center gap-2 rounded-lg px-3 py-1.5 text-sm font-medium transition-all',
                  view === value ? 'bg-white text-slate-900 shadow-sm' : 'text-slate-500 hover:text-slate-900',
                )}
              >
                <Icon className="size-4" aria-hidden="true" />
                {label}
              </button>
            ))}
          </div>
        </div>

        <div className={clsx('grid gap-4 sm:grid-cols-2', isManager ? 'lg:grid-cols-3' : 'lg:max-w-xl')}>
          {isManager && (
            <EmployeePicker
              label="Empleado"
              value={employee}
              onChange={(next) => {
                setEmployee(next)
                reset()
              }}
            />
          )}
          {view === 'log' ? (
            <>
              <SelectField label="Movimiento" value={kind} onChange={(e) => (setKind(e.target.value as AccessKind | ''), reset())}>
                <option value="">Todos</option>
                {(Object.keys(accessLabels) as AccessKind[]).map((k) => (
                  <option key={k} value={k}>
                    {accessLabels[k]}
                  </option>
                ))}
              </SelectField>
              <SelectField label="Resultado" value={outcome} onChange={(e) => (setOutcome(e.target.value as MovementOutcome | ''), reset())}>
                <option value="">Aceptados y rechazados</option>
                <option value="Accepted">Solo aceptados</option>
                <option value="Rejected">Solo rechazados</option>
              </SelectField>
            </>
          ) : (
            <div className="flex items-end">
              <label className="flex h-10 cursor-pointer items-center gap-3 rounded-lg px-3 text-sm font-medium text-slate-700 ring-1 ring-slate-200 transition-colors hover:bg-slate-50">
                <input
                  type="checkbox"
                  checked={onlyIssues}
                  onChange={(e) => {
                    setOnlyIssues(e.target.checked)
                    reset()
                  }}
                  className="size-4 accent-[var(--color-accent-600)]"
                />
                <ShieldAlert className="size-4 text-amber-600" aria-hidden="true" />
                Solo días con rechazos o fuera de zona
              </label>
            </div>
          )}
        </div>
      </Card>

      <div className="mb-6 grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-6">
        <SummaryTile label="Movimientos" value={summary?.total} icon={History} tone="text-brand-700 bg-brand-50" />
        <SummaryTile label="Aceptados" value={summary?.accepted} icon={ShieldCheck} tone="text-emerald-700 bg-emerald-100" />
        <SummaryTile label="Rechazados" value={summary?.rejected} icon={Ban} tone="text-red-700 bg-red-100" />
        <SummaryTile label="Fuera de zona" value={summary?.outsideGeofence} icon={MapPinOff} tone="text-amber-700 bg-amber-100" />
        <SummaryTile label="Web" value={summary?.web} icon={Globe} tone="text-sky-700 bg-sky-100" />
        <SummaryTile
          label="App / carga"
          value={summary ? summary.mobile + summary.imported : undefined}
          hint={summary ? `${summary.mobile} app · ${summary.imported} carga` : undefined}
          icon={summary && summary.imported > summary.mobile ? FileUp : Smartphone}
          tone="text-violet-700 bg-violet-100"
        />
      </div>

      <Card className="overflow-hidden">
        {active.isPending && valid && (
          <div className="space-y-3 p-5">
            {Array.from({ length: 8 }, (_, i) => (
              <Skeleton key={i} className="h-12 w-full rounded-xl" />
            ))}
          </div>
        )}
        {active.isError && <ErrorState message="No se pudo cargar el historial de accesos." onRetry={() => void active.refetch()} />}
        {active.data && total === 0 && (
          <EmptyState
            title={onlyIssues && view === 'sheet' ? 'Sin incidencias en el periodo' : 'Sin movimientos'}
            description={
              onlyIssues && view === 'sheet'
                ? 'Nadie tuvo intentos rechazados ni registros fuera de zona con estos filtros.'
                : 'No hay registros con esos filtros. Prueba con otro periodo o con «Historial completo».'
            }
          />
        )}

        {view === 'sheet' && sheet.data && sheet.data.items.length > 0 && (
          <SheetTable rows={sheet.data.items} timeZone={timeZone} showEmployee={isManager} fetching={sheet.isFetching} onOpen={openDay} />
        )}

        {view === 'log' && history.data && history.data.items.length > 0 && (
          <LogList items={history.data.items} timeZone={timeZone} showEmployee={isManager && !employee} fetching={history.isFetching} onOpen={setSelected} />
        )}

        {active.data && total > 0 && (
          <Pager page={page} totalPages={totalPages} total={total} pageSize={pageSize} fetching={active.isFetching} unit={view === 'sheet' ? 'días-persona' : 'movimientos'} onPage={setPage} />
        )}
      </Card>

      <MovementDetailModal movement={selected} timeZone={timeZone} onClose={() => setSelected(null)} />
    </>
  )
}

/* ───────────── Hoja por persona y día ───────────── */

const slots: { key: 'checkInUtc' | 'mealStartUtc' | 'mealEndUtc' | 'checkOutUtc'; label: string; icon: typeof Clock3; tone: string }[] = [
  { key: 'checkInUtc', label: 'Entrada', icon: UserCheck, tone: 'text-emerald-600' },
  { key: 'mealStartUtc', label: 'Comida', icon: Coffee, tone: 'text-amber-600' },
  { key: 'mealEndUtc', label: 'Regreso', icon: Timer, tone: 'text-sky-600' },
  { key: 'checkOutUtc', label: 'Salida', icon: CircleCheck, tone: 'text-violet-600' },
]

function SheetTable({
  rows,
  timeZone,
  showEmployee,
  fetching,
  onOpen,
}: {
  rows: AccessSheetRow[]
  timeZone: string
  showEmployee: boolean
  fetching: boolean
  onOpen: (row: AccessSheetRow) => void
}) {
  return (
    <div className={clsx('scroll-slim overflow-x-auto transition-opacity', fetching && 'opacity-60')}>
      <table className="w-full min-w-[52rem] text-sm">
        <caption className="sr-only">Accesos por persona y día. Cada fila abre el detalle de los movimientos de ese día.</caption>
        <thead className="sticky top-0 z-10 bg-slate-50/95 text-left text-[11px] uppercase tracking-wider text-slate-500 backdrop-blur">
          <tr>
            <th scope="col" className="px-5 py-3 font-semibold">
              {showEmployee ? 'Empleado' : 'Día'}
            </th>
            {slots.map((s) => (
              <th key={s.key} scope="col" className="px-3 py-3 text-center font-semibold">
                <span className="inline-flex items-center gap-1">
                  <s.icon className={clsx('size-3.5', s.tone)} aria-hidden="true" />
                  {s.label}
                </span>
              </th>
            ))}
            <th scope="col" className="px-3 py-3 text-right font-semibold">
              Tiempo
            </th>
            <th scope="col" className="px-5 py-3 font-semibold">
              Estado
            </th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => {
            const newDay = showEmployee && (index === 0 || rows[index - 1]?.localDate !== row.localDate)
            const issues = row.rejected > 0 || row.outsideGeofence > 0
            return (
              <Fragment key={`${row.employeeId}-${row.localDate}`}>
                {newDay && (
                  <tr className="bg-slate-50/60">
                    <th colSpan={7} scope="rowgroup" className="px-5 py-2 text-left text-xs font-bold capitalize text-brand-900">
                      {formatDate(row.localDate, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })}
                    </th>
                  </tr>
                )}
                <tr
                  tabIndex={0}
                  onClick={() => onOpen(row)}
                  onKeyDown={(e) => (e.key === 'Enter' || e.key === ' ') && (e.preventDefault(), onOpen(row))}
                  className={clsx(
                    'cursor-pointer border-t border-slate-100 transition-colors hover:bg-slate-50 focus-visible:bg-slate-50 focus-visible:outline-none',
                    issues && 'bg-red-50/40',
                  )}
                  aria-label={`${row.employeeName}, ${formatDate(row.localDate)}: ver movimientos`}
                >
                  <td className="px-5 py-2.5">
                    {showEmployee ? (
                      <div className="flex min-w-0 items-center gap-3">
                        <span className="grid size-9 shrink-0 place-items-center rounded-full bg-gradient-to-br from-accent-500 to-violet-glow text-xs font-bold text-white" aria-hidden="true">
                          {initialsOf(row.employeeName)}
                        </span>
                        <div className="min-w-0">
                          <p className="truncate font-semibold text-slate-800">{row.employeeName}</p>
                          <p className="truncate text-xs text-slate-500">
                            {row.employeeNumber}
                            {row.department && ` · ${row.department}`}
                          </p>
                        </div>
                      </div>
                    ) : (
                      <p className="font-semibold capitalize text-slate-800">{formatDate(row.localDate, { weekday: 'short', day: 'numeric', month: 'short' })}</p>
                    )}
                  </td>
                  {slots.map((s) => {
                    const value = row[s.key]
                    return (
                      <td key={s.key} className="px-3 py-2.5 text-center">
                        {value ? (
                          <span className="font-mono text-sm font-semibold tabular-nums text-slate-800">{timeIn(value, timeZone, false)}</span>
                        ) : (
                          <span className="text-slate-300" aria-label="sin registro">
                            —
                          </span>
                        )}
                      </td>
                    )
                  })}
                  <td className="px-3 py-2.5 text-right font-medium tabular-nums text-slate-700">{row.workedMinutes !== null ? formatMinutes(row.workedMinutes) : '—'}</td>
                  <td className="px-5 py-2.5">
                    <div className="flex flex-wrap gap-1">
                      {row.rejected > 0 && (
                        <span className="inline-flex items-center gap-1 rounded-full bg-red-100 px-2 py-0.5 text-[11px] font-semibold text-red-700">
                          <Ban className="size-3" aria-hidden="true" />
                          {row.rejected} rechazado{row.rejected === 1 ? '' : 's'}
                        </span>
                      )}
                      {row.outsideGeofence > 0 && (
                        <span className="inline-flex items-center gap-1 rounded-full bg-amber-100 px-2 py-0.5 text-[11px] font-semibold text-amber-700">
                          <MapPinOff className="size-3" aria-hidden="true" />
                          {row.outsideGeofence} fuera de zona
                        </span>
                      )}
                      {!issues && (
                        <span className="inline-flex items-center gap-1 rounded-full bg-emerald-100 px-2 py-0.5 text-[11px] font-semibold text-emerald-700">
                          <ShieldCheck className="size-3" aria-hidden="true" />
                          {row.accepted} {row.accepted === 1 ? 'registro' : 'registros'}
                        </span>
                      )}
                    </div>
                  </td>
                </tr>
              </Fragment>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}

function initialsOf(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  return ((parts[0]?.[0] ?? '?') + (parts[1]?.[0] ?? '')).toUpperCase()
}

/* ───────────── Bitácora cronológica ───────────── */

function LogList({
  items,
  timeZone,
  showEmployee,
  fetching,
  onOpen,
}: {
  items: AccessMovement[]
  timeZone: string
  showEmployee: boolean
  fetching: boolean
  onOpen: (movement: AccessMovement) => void
}) {
  const groups = groupByDay(items)
  return (
    <div className={clsx('divide-y divide-slate-100 transition-opacity', fetching && 'opacity-60')}>
      {groups.map((group) => {
        const accepted = group.items.filter((i) => i.outcome === 'Accepted').length
        const rejected = group.items.length - accepted
        return (
          <section key={group.date} aria-labelledby={`dia-${group.date}`} className="px-2 py-3 sm:px-4">
            <header className="sticky top-14 z-10 -mx-2 mb-1 flex items-center justify-between bg-white/90 px-4 py-2 backdrop-blur lg:top-0">
              <h2 id={`dia-${group.date}`} className="text-sm font-bold capitalize text-brand-900">
                {formatDate(group.date, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })}
              </h2>
              <p className="text-xs text-slate-500">
                {accepted} {accepted === 1 ? 'registro' : 'registros'}
                {rejected > 0 && <span className="ml-1 font-semibold text-red-700">· {rejected} rechazado{rejected === 1 ? '' : 's'}</span>}
              </p>
            </header>
            <ol className="space-y-1">
              {group.items.map((movement) => (
                <MovementRow key={`${movement.outcome}-${movement.id}`} movement={movement} timeZone={timeZone} showEmployee={showEmployee} onOpen={onOpen} />
              ))}
            </ol>
          </section>
        )
      })}
    </div>
  )
}

/* ───────────── Apoyo ───────────── */

function Pager({
  page,
  totalPages,
  total,
  pageSize,
  fetching,
  unit,
  onPage,
}: {
  page: number
  totalPages: number
  total: number
  pageSize: number
  fetching: boolean
  unit: string
  onPage: (page: number) => void
}) {
  const first = (page - 1) * pageSize + 1
  const last = Math.min(total, page * pageSize)
  return (
    <nav aria-label="Paginación" className="flex flex-wrap items-center justify-between gap-3 border-t border-slate-100 px-5 py-3 text-sm">
      <p className="text-slate-500">
        <span className="font-semibold tabular-nums text-slate-800">
          {first.toLocaleString('es-MX')}–{last.toLocaleString('es-MX')}
        </span>{' '}
        de <span className="tabular-nums">{total.toLocaleString('es-MX')}</span> {unit}
      </p>
      <div className="flex items-center gap-2">
        <Button variant="secondary" disabled={page <= 1 || fetching} onClick={() => onPage(Math.max(1, page - 1))}>
          <ChevronLeft className="size-4" aria-hidden="true" />
          Anterior
        </Button>
        <span className="tabular-nums text-slate-500">
          {page} / {totalPages}
        </span>
        <Button variant="secondary" disabled={page >= totalPages || fetching} onClick={() => onPage(page + 1)}>
          Siguiente
          <ChevronRight className="size-4" aria-hidden="true" />
        </Button>
      </div>
    </nav>
  )
}

function SummaryTile({
  label,
  value,
  hint,
  icon: Icon,
  tone,
}: {
  label: string
  value: number | undefined
  hint?: string | undefined
  icon: typeof History
  tone: string
}) {
  return (
    <Card className="p-4">
      <div className="flex items-center justify-between gap-2">
        <p className="text-xs font-medium text-slate-500">{label}</p>
        <span className={clsx('grid size-7 place-items-center rounded-lg', tone)}>
          <Icon className="size-4" aria-hidden="true" />
        </span>
      </div>
      <p className="mt-2 text-2xl font-extrabold tabular-nums text-brand-900">{value === undefined ? '—' : value.toLocaleString('es-MX')}</p>
      {hint && <p className="text-[11px] text-slate-500">{hint}</p>}
    </Card>
  )
}
