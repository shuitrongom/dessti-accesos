import clsx from 'clsx'
import { CalendarRange, ChevronLeft, ChevronRight, Infinity as InfinityIcon, Moon, Wand2 } from 'lucide-react'
import { useMemo, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { usePolicies, useRoster, useSetShifts } from '../api/queries'
import type { Policy, ShiftMode, Weekday } from '../api/types'
import { Button, Card, ChoiceCards, EmptyState, ErrorState, Field, PageHeader, SelectField, Skeleton, useToast } from '../components/ui'
import { formatDate, toIsoDate, weekdays } from '../lib/format'

const DAYS = 14

function mondayOf(date: Date): Date {
  const d = new Date(date.getFullYear(), date.getMonth(), date.getDate())
  d.setDate(d.getDate() - ((d.getDay() + 6) % 7))
  return d
}

const jsDayToWeekday: Weekday[] = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']

/** Política nocturna: alguno de sus días laborales termina al día siguiente. */
const isNight = (policy: Policy | undefined) =>
  policy?.days.some((d) => d.isWorkday && d.end.slice(0, 5) <= d.start.slice(0, 5)) ?? false

export function ShiftsPage() {
  const [start, setStart] = useState(() => mondayOf(new Date()))
  const from = toIsoDate(start)
  const to = toIsoDate(new Date(start.getFullYear(), start.getMonth(), start.getDate() + DAYS - 1))
  const roster = useRoster(from, to)
  const policies = usePolicies()
  const policyById = useMemo(() => new Map((policies.data ?? []).map((p) => [p.id, p])), [policies.data])
  const dates = useMemo(
    () => Array.from({ length: DAYS }, (_, i) => toIsoDate(new Date(start.getFullYear(), start.getMonth(), start.getDate() + i))),
    [start],
  )
  const [selected, setSelected] = useState<Set<string>>(new Set())

  const rows = roster.data?.rows ?? []
  const allSelected = rows.length > 0 && rows.every((r) => selected.has(r.employeeId))
  const toggle = (id: string) =>
    setSelected((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })

  const move = (weeks: number) => setStart((s) => new Date(s.getFullYear(), s.getMonth(), s.getDate() + weeks * 7))

  return (
    <>
      <PageHeader
        title="Rol de turnos"
        description="Asigna por fecha otra política (por ejemplo, la semana de turno nocturno) o un descanso. Tiene prioridad sobre la política habitual de cada persona."
      />

      <AssignPanel selected={[...selected]} policies={policies.data ?? []} defaultFrom={from} onDone={() => setSelected(new Set())} />

      <Card className="overflow-hidden">
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 px-5 py-3">
          <div className="flex items-center gap-2">
            <button type="button" aria-label="Semana anterior" onClick={() => move(-1)} className="grid size-9 place-items-center rounded-xl ring-1 ring-slate-200 hover:bg-slate-50">
              <ChevronLeft className="size-5" aria-hidden="true" />
            </button>
            <p className="min-w-52 text-center text-sm font-semibold text-brand-900" aria-live="polite">
              {formatDate(from, { day: 'numeric', month: 'short' })} – {formatDate(to, { day: 'numeric', month: 'short', year: 'numeric' })}
            </p>
            <button type="button" aria-label="Semana siguiente" onClick={() => move(1)} className="grid size-9 place-items-center rounded-xl ring-1 ring-slate-200 hover:bg-slate-50">
              <ChevronRight className="size-5" aria-hidden="true" />
            </button>
          </div>
          <ul className="flex flex-wrap gap-3 text-xs text-slate-600">
            <li className="flex items-center gap-1.5"><span className="size-3 rounded bg-slate-100 ring-1 ring-slate-200" /> Política habitual</li>
            <li className="flex items-center gap-1.5"><span className="size-3 rounded bg-accent-100 ring-1 ring-accent-300" /> Turno asignado</li>
            <li className="flex items-center gap-1.5"><span className="size-3 rounded bg-indigo-200" /> Nocturno</li>
            <li className="flex items-center gap-1.5"><span className="size-3 rounded bg-violet-100 ring-1 ring-violet-300" /> Descanso</li>
            <li className="flex items-center gap-1.5"><InfinityIcon className="size-3.5 text-accent-700" aria-hidden="true" /> Permanente</li>
          </ul>
        </div>

        {roster.isPending && <Skeleton className="m-5 h-64" />}
        {roster.isError && <ErrorState message={roster.error instanceof Error ? roster.error.message : 'No se pudo cargar el rol.'} onRetry={() => void roster.refetch()} />}
        {roster.data && rows.length === 0 && <EmptyState title="Sin personal activo" />}
        {rows.length > 0 && (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[64rem] border-separate border-spacing-0 text-xs">
              <caption className="sr-only">Rol de turnos de dos semanas</caption>
              <thead>
                <tr>
                  <th scope="col" className="sticky left-0 z-10 bg-white px-3 py-2 text-left">
                    <label className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-slate-500">
                      <input
                        type="checkbox"
                        checked={allSelected}
                        onChange={() => setSelected(allSelected ? new Set() : new Set(rows.map((r) => r.employeeId)))}
                        className="size-4 rounded border-slate-300"
                      />
                      Persona
                    </label>
                  </th>
                  {dates.map((date) => {
                    const weekend = [0, 6].includes(new Date(`${date}T12:00:00`).getDay())
                    return (
                      <th key={date} scope="col" className={clsx('px-1 py-2 text-center font-semibold capitalize', weekend ? 'text-slate-400' : 'text-slate-600')}>
                        {formatDate(date, { weekday: 'short' }).replace('.', '')}
                        <span className="block text-sm tabular-nums text-brand-900">{date.slice(8)}</span>
                      </th>
                    )
                  })}
                </tr>
              </thead>
              <tbody>
                {rows.map((row) => {
                  const assigned = new Map(row.assignments.map((a) => [a.date, a]))
                  const base = row.basePolicyId ? policyById.get(row.basePolicyId) : undefined
                  return (
                    <tr key={row.employeeId} className={clsx(selected.has(row.employeeId) && 'bg-accent-50/50')}>
                      <th scope="row" className="sticky left-0 z-10 border-t border-slate-100 bg-white px-3 py-2 text-left font-normal">
                        <label className="flex items-center gap-2">
                          <input type="checkbox" checked={selected.has(row.employeeId)} onChange={() => toggle(row.employeeId)} className="size-4 rounded border-slate-300" />
                          <span>
                            <span className="block text-sm font-medium text-slate-900">{row.employeeName}</span>
                            <span className="text-[11px] text-slate-500">{base?.name ?? 'Sin política'}</span>
                          </span>
                        </label>
                      </th>
                      {dates.map((date) => {
                        const cell = assigned.get(date)
                        const policy = cell?.policyId ? policyById.get(cell.policyId) : base
                        const weekday = jsDayToWeekday[new Date(`${date}T12:00:00`).getDay()]
                        const day = policy?.days.find((d) => d.day === weekday)
                        const rest = cell ? cell.isRest : !day?.isWorkday
                        const night = !rest && day && day.end.slice(0, 5) <= day.start.slice(0, 5)
                        return (
                          <td key={date} className="border-t border-slate-100 p-0.5">
                            <div
                              title={[cell?.permanent ? 'Asignación permanente (sin fecha de fin)' : null, cell?.note].filter(Boolean).join(' · ') || undefined}
                              className={clsx(
                                'relative grid h-11 place-items-center rounded-lg px-0.5 text-center leading-tight',
                                cell
                                  ? rest
                                    ? 'bg-violet-100 text-violet-800 ring-1 ring-violet-300'
                                    : night
                                      ? 'bg-indigo-200 text-indigo-900'
                                      : 'bg-accent-100 text-accent-900 ring-1 ring-accent-300'
                                  : rest
                                    ? 'text-slate-300'
                                    : 'bg-slate-50 text-slate-600',
                              )}
                            >
                              {rest ? (
                                <span className="text-[10px] font-semibold">{cell ? 'Desc.' : '·'}</span>
                              ) : day ? (
                                <span className="text-[10px] font-semibold tabular-nums">
                                  {night && <Moon className="mx-auto size-3" aria-hidden="true" />}
                                  {day.start.slice(0, 5)}
                                  <br />
                                  {day.end.slice(0, 5)}
                                </span>
                              ) : (
                                <span className="text-[10px]">—</span>
                              )}
                              {cell?.permanent && <InfinityIcon className="absolute right-0.5 top-0.5 size-2.5 opacity-70" aria-hidden="true" />}
                            </div>
                          </td>
                        )
                      })}
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </>
  )
}

function AssignPanel({ selected, policies, defaultFrom, onDone }: { selected: string[]; policies: Policy[]; defaultFrom: string; onDone: () => void }) {
  const setShifts = useSetShifts()
  const toast = useToast()
  const active = policies.filter((p) => p.isActive)
  const [mode, setMode] = useState<ShiftMode>('Policy')
  const [policyId, setPolicyId] = useState('')
  const [from, setFrom] = useState(defaultFrom)
  const [to, setTo] = useState(defaultFrom)
  const [days, setDays] = useState<Set<Weekday>>(new Set())
  const [note, setNote] = useState('')
  const [validity, setValidity] = useState<'period' | 'permanent'>('period')
  const permanent = validity === 'permanent'
  // Quitar una asignación permanente corta todo desde la fecha: no distingue días de la semana.
  const showWeekdays = !(permanent && mode === 'Clear')

  async function submit(event: FormEvent) {
    event.preventDefault()
    try {
      const result = await setShifts.mutateAsync({
        employeeIds: selected,
        from,
        to: permanent ? from : to,
        mode,
        policyId: mode === 'Policy' ? policyId || null : null,
        weekdays: showWeekdays && days.size > 0 ? [...days] : null,
        note: note.trim() || null,
        permanent,
      })
      const recalculated = result.recalculated ? ` y se recalcularon ${result.recalculated} días` : ''
      toast(
        'success',
        mode === 'Clear'
          ? permanent
            ? `Se quitó lo asignado desde esa fecha en adelante (${result.cleared} cambios)${recalculated}.`
            : `Se quitaron ${result.cleared} asignaciones.`
          : permanent
            ? `Asignación permanente aplicada a ${result.assigned} ${result.assigned === 1 ? 'persona' : 'personas'}${recalculated}.`
            : `Se asignaron ${result.assigned} turnos${recalculated}.`,
      )
      onDone()
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo asignar el turno.')
    }
  }

  return (
    <Card className="mb-6 p-5">
      <form onSubmit={(e) => void submit(e)} className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="flex items-center gap-2 font-semibold text-brand-900">
            <Wand2 className="size-5 text-accent-600" aria-hidden="true" />
            Asignar a {selected.length === 0 ? 'las personas marcadas' : `${selected.length} ${selected.length === 1 ? 'persona' : 'personas'}`}
          </h2>
          <p className="text-xs text-slate-500">1) Marca personas en la tabla · 2) Elige qué y por cuánto tiempo · 3) Aplica.</p>
        </div>
        <ChoiceCards
          legend="1. Qué asignar"
          value={mode}
          onChange={setMode}
          options={[
            { value: 'Policy', label: 'Otra política', hint: 'Por ejemplo, turno nocturno' },
            { value: 'Rest', label: 'Descanso', hint: 'Día libre' },
            { value: 'Clear', label: 'Quitar asignación', hint: 'Vuelve a su política habitual' },
          ]}
        />
        <ChoiceCards
          legend="2. Vigencia"
          value={validity}
          onChange={setValidity}
          options={[
            { value: 'period', label: 'Por periodo', hint: 'Con fecha de inicio y de fin' },
            { value: 'permanent', label: 'Permanente', hint: 'Desde una fecha, sin fecha de fin' },
          ]}
        />
        {permanent && (
          <p className="flex items-start gap-2 rounded-xl bg-accent-50 px-3 py-2 text-xs text-accent-900 ring-1 ring-accent-200">
            <InfinityIcon className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
            <span>
              {mode === 'Clear'
                ? 'Quita todo lo asignado a esas personas desde la fecha elegida en adelante, incluidas las asignaciones permanentes (las termina un día antes).'
                : 'Aplica desde la fecha elegida en adelante, sin fecha de fin, hasta que la quites con «Quitar asignación» y vigencia permanente. Reemplaza lo asignado por fecha de ahí en adelante.'}
            </span>
          </p>
        )}
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <Field
            label={permanent ? 'A partir del' : 'Desde'}
            type="date"
            value={from}
            onChange={(e) => {
              setFrom(e.target.value)
              if (to < e.target.value) setTo(e.target.value)
            }}
            required
          />
          {!permanent && <Field label="Hasta" type="date" value={to} min={from} onChange={(e) => setTo(e.target.value)} required />}
          {mode === 'Policy' && (
            <SelectField label="Política" value={policyId} onChange={(e) => setPolicyId(e.target.value)} required>
              <option value="">Elige una política</option>
              {active.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                  {isNight(p) ? ' · nocturna' : ''}
                </option>
              ))}
            </SelectField>
          )}
          {mode !== 'Clear' && <Field label="Nota (opcional)" value={note} maxLength={200} onChange={(e) => setNote(e.target.value)} />}
        </div>
        {showWeekdays && (
          <fieldset>
            <legend className="mb-2 text-sm font-medium text-slate-700">Solo estos días de la semana (opcional)</legend>
            <div className="flex flex-wrap gap-2">
              {weekdays.map((d) => (
                <button
                  key={d.value}
                  type="button"
                  aria-pressed={days.has(d.value)}
                  onClick={() =>
                    setDays((current) => {
                      const next = new Set(current)
                      if (next.has(d.value)) next.delete(d.value)
                      else next.add(d.value)
                      return next
                    })
                  }
                  className={clsx(
                    'rounded-full px-3 py-1 text-xs font-medium ring-1',
                    days.has(d.value) ? 'bg-brand-900 text-white ring-brand-900' : 'bg-white text-slate-600 ring-slate-200 hover:bg-slate-50',
                  )}
                >
                  {d.label}
                </button>
              ))}
            </div>
          </fieldset>
        )}
        <div className="flex justify-end">
          <Button
            type="submit"
            loading={setShifts.isPending}
            disabled={selected.length === 0 || !from || (!permanent && (!to || from > to)) || (mode === 'Policy' && !policyId)}
          >
            <CalendarRange className="size-4" aria-hidden="true" />
            Aplicar al rol
          </Button>
        </div>
      </form>
    </Card>
  )
}
