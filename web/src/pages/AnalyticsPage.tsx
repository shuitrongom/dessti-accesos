import clsx from 'clsx'
import { ArrowDownWideNarrow, BarChart3, Building, FileSpreadsheet, TrendingUp, UserRound, UsersRound } from 'lucide-react'
import { useMemo, useState } from 'react'
import { downloadFile } from '../api/client'
import { useAnalytics, type AnalyticsGroupBy, type AnalyticsRow } from '../api/queries'
import { Donut, StackedBars } from '../components/charts'
import { Button, Card, EmptyState, ErrorState, Field, Kpi, PageHeader, Skeleton } from '../components/ui'
import { useCountUp } from '../lib/hooks'
import { formatDate, formatMinutes, monthStart, toIsoDate } from '../lib/format'

/** Colores fijos por concepto, iguales en todas las gráficas. */
const palette = {
  onTime: '#10b981',
  late: '#f59e0b',
  entryWithAbsence: '#f97316',
  noRecord: '#ef4444',
  earlyLeave: '#8b5cf6',
  missingCheckOut: '#64748b',
}

const groupOptions: { value: AnalyticsGroupBy; label: string; icon: typeof UserRound }[] = [
  { value: 'Employee', label: 'Por empleado', icon: UserRound },
  { value: 'Department', label: 'Por departamento', icon: Building },
  { value: 'Supervisor', label: 'Por equipo', icon: UsersRound },
]

type SortKey = 'label' | 'punctuality' | 'late' | 'noRecord'

const pct = (value: number) => `${(value * 100).toFixed(1)}%`
const rate = (row: AnalyticsRow, count: number) => (row.workdays === 0 ? 0 : count / row.workdays)

/** Indicadores: porcentajes por empleado, departamento o equipo, con fila general y gráficas. */
export function AnalyticsPage() {
  const [from, setFrom] = useState(monthStart())
  const [to, setTo] = useState(toIsoDate(new Date()))
  const [groupBy, setGroupBy] = useState<AnalyticsGroupBy>('Employee')
  const [sort, setSort] = useState<SortKey>('punctuality')
  const [selected, setSelected] = useState<string | null>(null)

  const valid = from !== '' && to !== '' && from <= to
  const query = useAnalytics({ from, to, groupBy }, valid)
  const data = query.data

  const rows = useMemo(() => {
    const list = [...(data?.rows ?? [])]
    list.sort((a, b) =>
      sort === 'label'
        ? a.label.localeCompare(b.label, 'es')
        : sort === 'punctuality'
          ? b.punctuality - a.punctuality
          : sort === 'late'
            ? rate(b, b.late) - rate(a, a.late)
            : rate(b, b.noRecord) - rate(a, a.noRecord),
    )
    return list
  }, [data, sort])

  const focus = (selected && rows.find((r) => r.key === selected)) || data?.general
  const punctuality = useCountUp(Math.round((data?.general.punctuality ?? 0) * 100))

  return (
    <>
      <PageHeader
        title="Indicadores"
        description="Puntualidad, retardos y faltas por empleado, departamento o equipo."
        actions={
          <Button
            variant="secondary"
            disabled={!valid}
            onClick={() => void downloadFile(`/api/attendance/report.xlsx?from=${from}&to=${to}`, `asistencia_${from}_${to}.xlsx`)}
          >
            <FileSpreadsheet className="size-4" aria-hidden="true" />
            Excel
          </Button>
        }
      />

      <Card className="mb-6 flex flex-wrap items-end gap-4 p-4">
        <Field label="Desde" type="date" value={from} max={to || undefined} onChange={(e) => setFrom(e.target.value)} />
        <Field label="Hasta" type="date" value={to} min={from || undefined} onChange={(e) => setTo(e.target.value)} />
        <div role="tablist" aria-label="Agrupar" className="ml-auto inline-flex rounded-2xl bg-slate-100 p-1">
          {groupOptions.map(({ value, label, icon: Icon }) => (
            <button
              key={value}
              type="button"
              role="tab"
              aria-selected={groupBy === value}
              onClick={() => {
                setGroupBy(value)
                setSelected(null)
              }}
              className={clsx(
                'flex items-center gap-2 rounded-xl px-3 py-2 text-sm font-semibold transition-all',
                groupBy === value ? 'bg-white text-brand-900 shadow-sm' : 'text-slate-600 hover:text-slate-900',
              )}
            >
              <Icon className="size-4" aria-hidden="true" />
              {label}
            </button>
          ))}
        </div>
        {!valid && <p className="w-full text-sm text-red-600">La fecha final no puede ser anterior a la inicial.</p>}
      </Card>

      {query.isPending && valid && (
        <div className="grid gap-4 lg:grid-cols-4">
          {[0, 1, 2, 3].map((i) => (
            <Skeleton key={i} className="h-28 w-full" />
          ))}
        </div>
      )}
      {query.isError && (
        <Card>
          <ErrorState message="No se pudieron calcular los indicadores." onRetry={() => void query.refetch()} />
        </Card>
      )}
      {data && data.general.workdays === 0 && (
        <Card>
          <EmptyState title="Sin datos en el periodo" description="No hay días laborales registrados entre esas fechas." />
        </Card>
      )}

      {data && data.general.workdays > 0 && focus && (
        <div className="space-y-6">
          <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
            <Kpi label="Puntualidad general" value={`${Math.round(punctuality)}%`} hint={`${data.general.workdays} días laborales`} icon={<TrendingUp className="size-5" />} tone="good" />
            <Kpi label="Asistencia" value={pct(data.general.attendance)} hint="Se presentó (a tiempo o con retardo)" icon={<BarChart3 className="size-5" />} tone="brand" />
            <Kpi
              label="Retardos"
              value={pct(rate(data.general, data.general.late))}
              hint={`${formatMinutes(data.general.lateMinutes)} acumulados`}
              icon={<ArrowDownWideNarrow className="size-5" />}
              tone="violet"
            />
            <Kpi
              label="Sin registro"
              value={pct(rate(data.general, data.general.noRecord))}
              hint={`${data.general.noRecord} días`}
              icon={<UserRound className="size-5" />}
              tone={data.general.noRecord > 0 ? 'bad' : 'good'}
            />
          </div>

          <div className="grid gap-6 lg:grid-cols-[22rem_1fr]">
            <Card className="flex flex-col items-center p-5">
              <h2 className="self-start font-semibold text-brand-900">Distribución de asistencias</h2>
              <p className="self-start text-sm text-slate-500">{focus === data.general ? 'General' : focus.label}</p>
              <div className="my-4">
                <Donut
                  caption={`Distribución de asistencias de ${focus.label}`}
                  segments={[
                    { label: 'Asistencia', value: focus.onTime, color: palette.onTime },
                    { label: 'Entrada con retardo', value: focus.late, color: palette.late },
                    { label: 'Entrada con falta', value: focus.entryWithAbsence, color: palette.entryWithAbsence },
                    { label: 'Sin registro', value: focus.noRecord, color: palette.noRecord },
                  ]}
                  center={
                    <div>
                      <p className="text-3xl font-extrabold tabular-nums text-brand-900">{Math.round(focus.punctuality * 100)}%</p>
                      <p className="text-xs text-slate-500">puntualidad</p>
                    </div>
                  }
                />
              </div>
              <ul className="grid w-full grid-cols-2 gap-2 text-xs">
                {[
                  ['Asistencia', focus.onTime, palette.onTime],
                  ['Entrada con retardo', focus.late, palette.late],
                  ['Entrada con falta', focus.entryWithAbsence, palette.entryWithAbsence],
                  ['Sin registro', focus.noRecord, palette.noRecord],
                ].map(([label, value, color]) => (
                  <li key={label as string} className="flex items-center gap-1.5 text-slate-600">
                    <span className="size-2.5 shrink-0 rounded-full" style={{ backgroundColor: color as string }} aria-hidden="true" />
                    {label} <span className="ml-auto font-semibold tabular-nums text-slate-800">{value as number}</span>
                  </li>
                ))}
              </ul>
              {selected && (
                <button type="button" onClick={() => setSelected(null)} className="mt-3 text-xs font-semibold text-accent-700 hover:underline">
                  Ver general
                </button>
              )}
            </Card>

            <Card className="p-5">
              <h2 className="font-semibold text-brand-900">Comparativo</h2>
              <p className="mb-4 text-sm text-slate-500">Proporción de cada concepto sobre los días laborales. Toca una fila para ver su distribución.</p>
              <ul className="space-y-2.5">
                {rows.slice(0, 15).map((row) => (
                  <li key={row.key}>
                    <button
                      type="button"
                      onClick={() => setSelected(row.key)}
                      aria-pressed={selected === row.key}
                      className={clsx('w-full rounded-xl p-2 text-left transition-colors', selected === row.key ? 'bg-accent-50 ring-1 ring-accent-500' : 'hover:bg-slate-50')}
                    >
                      <div className="mb-1 flex items-center justify-between gap-2 text-sm">
                        <span className="truncate font-medium text-slate-800">{row.label}</span>
                        <span className="shrink-0 tabular-nums text-xs font-semibold text-slate-600">{pct(row.punctuality)}</span>
                      </div>
                      <div className="flex h-2.5 overflow-hidden rounded-full bg-slate-100" aria-hidden="true">
                        {(
                          [
                            [row.onTime, palette.onTime],
                            [row.late, palette.late],
                            [row.entryWithAbsence, palette.entryWithAbsence],
                            [row.noRecord, palette.noRecord],
                          ] as const
                        ).map(([value, color], index) =>
                          value > 0 ? <span key={index} style={{ width: `${rate(row, value) * 100}%`, backgroundColor: color }} /> : null,
                        )}
                      </div>
                    </button>
                  </li>
                ))}
              </ul>
              {rows.length > 15 && <p className="mt-2 text-xs text-slate-500">Mostrando 15 de {rows.length}; la tabla de abajo los incluye todos.</p>}
            </Card>
          </div>

          {data.trend.length > 1 && (
            <Card className="p-5">
              <h2 className="font-semibold text-brand-900">Tendencia diaria</h2>
              <p className="mb-4 text-sm text-slate-500">Puntuales, retardos y faltas por día.</p>
              <StackedBars
                caption="Tendencia diaria de asistencia"
                data={data.trend.slice(-31).map((t) => ({
                  label: formatDate(t.date, { day: 'numeric' }),
                  title: `${formatDate(t.date)} · Puntuales ${t.onTime}, retardos ${t.late}, faltas ${t.absent}`,
                  parts: [
                    { value: t.onTime, color: palette.onTime },
                    { value: t.late, color: palette.late },
                    { value: t.absent, color: palette.noRecord },
                  ],
                }))}
              />
            </Card>
          )}

          <Card>
            <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 px-5 py-3">
              <h2 className="font-semibold text-brand-900">Detalle</h2>
              <label className="flex items-center gap-2 text-sm text-slate-600">
                Ordenar por
                <select value={sort} onChange={(e) => setSort(e.target.value as SortKey)} className="min-h-9 rounded-lg border border-slate-300 bg-white px-2 text-sm">
                  <option value="punctuality">Puntualidad</option>
                  <option value="late">Retardos</option>
                  <option value="noRecord">Sin registro</option>
                  <option value="label">Nombre</option>
                </select>
              </label>
            </div>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[56rem] text-left text-sm">
                <caption className="sr-only">Porcentajes por {groupOptions.find((g) => g.value === groupBy)?.label.toLowerCase()}</caption>
                <thead className="border-b border-slate-200 text-xs uppercase tracking-wide text-slate-500">
                  <tr>
                    <th scope="col" className="px-4 py-3 font-semibold">{groupBy === 'Employee' ? 'Empleado' : groupBy === 'Department' ? 'Departamento' : 'Equipo'}</th>
                    <th scope="col" className="px-3 py-3 text-right font-semibold">Días</th>
                    <th scope="col" className="px-3 py-3 text-right font-semibold">Asistencia</th>
                    <th scope="col" className="px-3 py-3 text-right font-semibold">Entrada retardo</th>
                    <th scope="col" className="px-3 py-3 text-right font-semibold">Entrada con falta</th>
                    <th scope="col" className="px-3 py-3 text-right font-semibold">Salida temprana</th>
                    <th scope="col" className="px-3 py-3 text-right font-semibold">Sin salida</th>
                    <th scope="col" className="px-3 py-3 text-right font-semibold">Sin registro</th>
                    <th scope="col" className="px-4 py-3 text-right font-semibold">Horas</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {rows.map((row) => (
                    <DetailRow key={row.key} row={row} selected={selected === row.key} onSelect={() => setSelected(row.key)} />
                  ))}
                  <DetailRow row={data.general} general />
                </tbody>
              </table>
            </div>
          </Card>
        </div>
      )}
    </>
  )
}

function DetailRow({ row, general = false, selected = false, onSelect }: { row: AnalyticsRow; general?: boolean; selected?: boolean; onSelect?: () => void }) {
  const cell = (count: number, tone?: string) => (
    <td className={clsx('px-3 py-3 text-right tabular-nums', count > 0 && tone)}>
      {pct(rate(row, count))}
      <span className="ml-1 text-[11px] text-slate-400">({count})</span>
    </td>
  )
  return (
    <tr
      onClick={onSelect}
      className={clsx(general ? 'bg-slate-50 font-semibold text-slate-900' : 'cursor-pointer hover:bg-slate-50', selected && 'bg-accent-50')}
    >
      <th scope="row" className="px-4 py-3 text-left font-medium">
        {row.label}
        {row.people > 1 && <span className="ml-2 text-xs font-normal text-slate-500">{row.people} personas</span>}
      </th>
      <td className="px-3 py-3 text-right tabular-nums">{row.workdays}</td>
      {cell(row.onTime, 'text-emerald-700')}
      {cell(row.late, 'text-amber-700')}
      {cell(row.entryWithAbsence, 'text-orange-700')}
      {cell(row.earlyLeave, 'text-violet-700')}
      {cell(row.missingCheckOut)}
      {cell(row.noRecord, 'text-red-700')}
      <td className="px-4 py-3 text-right tabular-nums">{formatMinutes(row.workedMinutes)}</td>
    </tr>
  )
}
