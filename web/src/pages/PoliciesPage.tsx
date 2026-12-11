import clsx from 'clsx'
import { Copy, Hourglass, Moon, Pencil, Plus, Utensils } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useCreatePolicy, usePolicies, useUpdatePolicy } from '../api/queries'
import type { Policy, PolicyDay } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { AssignOvertimeModal, OvertimeExplainer } from '../components/OvertimeHelp'
import { Button, Card, EmptyState, ErrorState, Field, Modal, PageHeader, SelectField, Skeleton, useToast } from '../components/ui'
import { shortTime, toApiTime, weekdayLabel, weekdays } from '../lib/format'

interface DayDraft {
  day: PolicyDay['day']
  isWorkday: boolean
  start: string
  end: string
  /** Turno nocturno: la salida es a la mañana del día siguiente (por ejemplo, de 21:00 a 06:00). */
  overnight: boolean
  meal: string
  late: string
  absence: string
}

const defaultDays = (): DayDraft[] =>
  weekdays.map(({ value }) => ({
    day: value,
    isWorkday: value !== 'Saturday' && value !== 'Sunday',
    start: '09:00',
    end: '18:00',
    overnight: false,
    meal: '60',
    late: '10',
    absence: '30',
  }))

/** Un turno termina al día siguiente cuando su salida es igual o anterior a su entrada. */
const endsNextDay = (start: string, end: string) => end.slice(0, 5) <= start.slice(0, 5)

const OVERNIGHT_LATEST_END = 12 * 60
const AFTER_OVERNIGHT_EARLIEST_START = 14 * 60

function minutesOf(time: string): number {
  const [h, m] = time.split(':').map(Number)
  return (h ?? 0) * 60 + (m ?? 0)
}

function formatHours(minutes: number): string {
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  return m === 0 ? `${h} h` : `${h} h ${m} min`
}

function timeAfter(time: string, minutes: number): string {
  const total = minutesOf(time) + minutes
  return `${String(Math.floor(total / 60) % 24).padStart(2, '0')}:${String(total % 60).padStart(2, '0')}`
}

/** Duración de la jornada en minutos; en un turno nocturno cruza la medianoche. */
function shiftMinutes(day: DayDraft): number {
  const start = minutesOf(day.start)
  const end = minutesOf(day.end)
  return day.overnight ? 24 * 60 - start + end : end - start
}

/** Problema del día, o null si está bien. <c>next</c> es el día siguiente de la semana (para validar tras un turno nocturno). */
function dayProblem(day: DayDraft, next?: DayDraft): string | null {
  if (!day.isWorkday) return null
  if (!day.start || !day.end) return 'Indica la hora de entrada y de salida.'
  const start = minutesOf(day.start)
  const end = minutesOf(day.end)
  if (day.overnight) {
    if (end >= start) return 'En un turno nocturno la salida es al día siguiente, así que debe ser una hora menor que la entrada (por ejemplo, de 21:00 a 06:00).'
    if (end > OVERNIGHT_LATEST_END) return 'Un turno nocturno debe terminar a más tardar a las 12:00 del día siguiente.'
    if (next?.isWorkday && minutesOf(next.start) < AFTER_OVERNIGHT_EARLIEST_START) {
      return `Después de un turno nocturno, ${weekdayLabel(next.day)} debe iniciar a partir de las 14:00 o ser día de descanso.`
    }
  } else if (end <= start) {
    return 'La salida debe ser posterior a la entrada. Si el turno termina al día siguiente, marca «Turno nocturno».'
  }
  const late = Number(day.late)
  const absence = Number(day.absence)
  const meal = Number(day.meal)
  if (![late, absence, meal].every((n) => Number.isInteger(n) && n >= 0)) return 'Los minutos deben ser números enteros, 0 o más.'
  if (absence < late) return 'La falta debe llegar después de la tolerancia (o al mismo tiempo).'
  if (meal > 240 || meal >= shiftMinutes(day)) return 'La comida debe ser menor que la jornada y de máximo 240 minutos.'
  return null
}

export function PoliciesPage() {
  const { hasRole } = useAuth()
  const isAdmin = hasRole('Admin')
  const policies = usePolicies()
  const [creating, setCreating] = useState(false)
  const [editing, setEditing] = useState<Policy | null>(null)
  const [assigning, setAssigning] = useState(false)

  return (
    <>
      <PageHeader
        title="Políticas de asistencia"
        description="Horarios y tolerancias que definen puntualidad, retardos y faltas."
        actions={
          isAdmin && (
            <div className="flex flex-wrap gap-2">
              <Button variant="secondary" onClick={() => setAssigning(true)}>
                <Hourglass className="size-4" aria-hidden="true" />
                Asignar horas extra
              </Button>
              <Button onClick={() => setCreating(true)}>
                <Plus className="size-4" aria-hidden="true" />
                Nueva política
              </Button>
            </div>
          )
        }
      />
      {isAdmin && (
        <Card className="mb-4 p-4">
          <OvertimeExplainer />
        </Card>
      )}
      <AssignOvertimeModal open={assigning} onClose={() => setAssigning(false)} />

      {policies.isPending && <Skeleton className="h-40 w-full" />}
      {policies.isError && <Card><ErrorState message="No se pudieron cargar las políticas." onRetry={() => void policies.refetch()} /></Card>}
      {policies.data && policies.data.length === 0 && (
        <Card>
          <EmptyState
            title="Aún no hay políticas"
            description="Crea una política y asígnala a tus empleados. Sin ella, su asistencia aparece como «Sin horario»."
            action={isAdmin ? <Button onClick={() => setCreating(true)}>Nueva política</Button> : undefined}
          />
        </Card>
      )}

      <div className="grid gap-4 lg:grid-cols-2">
        {policies.data?.map((policy) => (
          <Card key={policy.id} className="animate-fade-up p-5">
            <div className="flex items-start justify-between gap-3">
              <h2 className="text-lg font-bold text-brand-900">{policy.name}</h2>
              {isAdmin && (
                <Button variant="ghost" className="h-8 px-2 text-sm" onClick={() => setEditing(policy)} aria-label={`Editar ${policy.name}`}>
                  <Pencil className="size-4" aria-hidden="true" />
                  Editar
                </Button>
              )}
            </div>
            <table className="mt-3 w-full text-sm">
              <caption className="sr-only">Horario de {policy.name}</caption>
              <thead className="text-xs uppercase text-slate-500">
                <tr>
                  <th scope="col" className="py-1 text-left font-semibold">Día</th>
                  <th scope="col" className="py-1 text-left font-semibold">Horario</th>
                  <th scope="col" className="py-1 text-right font-semibold">Comida</th>
                  <th scope="col" className="py-1 text-right font-semibold">Retardo / Falta</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {policy.days.map((day) => (
                  <tr key={day.day} className={day.isWorkday ? '' : 'text-slate-400'}>
                    <td className="py-1.5">{weekdayLabel(day.day)}</td>
                    <td className="py-1.5 tabular-nums">
                      {day.isWorkday ? (
                        <>
                          {shortTime(day.start)} – {shortTime(day.end)}
                          {endsNextDay(day.start, day.end) && (
                            <span className="ml-1.5 inline-flex items-center gap-0.5 rounded-full bg-indigo-100 px-1.5 py-0.5 text-[10px] font-semibold text-indigo-800">
                              <Moon className="size-2.5" aria-hidden="true" />
                              +1 día
                            </span>
                          )}
                        </>
                      ) : (
                        'Descanso'
                      )}
                    </td>
                    <td className="py-1.5 text-right tabular-nums">{day.isWorkday && day.mealMinutes > 0 ? `${day.mealMinutes} min` : '—'}</td>
                    <td className="py-1.5 text-right tabular-nums">
                      {day.isWorkday ? `${day.lateToleranceMinutes} / ${day.absenceThresholdMinutes} min` : '—'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            {policy.overtime && (
              <p className="mt-3 flex flex-wrap items-center gap-x-2 gap-y-1 rounded-lg bg-slate-50 px-3 py-2 text-xs text-slate-600">
                <Hourglass className="size-3.5 text-accent-600" aria-hidden="true" />
                <span className="font-medium text-slate-700">Horas extra:</span>
                <span>{policy.overtime.requireAuthorization ? 'requieren autorización' : 'se cuentan todas'}</span>
                {policy.overtime.thresholdMinutes > 0 && <span>· mínimo {policy.overtime.thresholdMinutes} min</span>}
                {policy.overtime.roundingMinutes > 0 && <span>· bloques de {policy.overtime.roundingMinutes} min</span>}
              </p>
            )}
          </Card>
        ))}
      </div>

      <Modal open={creating} title="Nueva política" onClose={() => setCreating(false)} wide>
        {creating && <PolicyForm onClose={() => setCreating(false)} />}
      </Modal>
      <Modal open={editing !== null} title="Editar política" onClose={() => setEditing(null)} wide>
        {editing && <PolicyForm key={editing.id} policy={editing} onClose={() => setEditing(null)} />}
      </Modal>
    </>
  )
}

/** Convierte la política guardada en borradores editables, completando los días que no vengan. */
function draftsOf(policy: Policy): DayDraft[] {
  return defaultDays().map((fallback) => {
    const saved = policy.days.find((d) => d.day === fallback.day)
    if (!saved) return { ...fallback, isWorkday: false }
    return {
      day: saved.day,
      isWorkday: saved.isWorkday,
      start: shortTime(saved.start),
      end: shortTime(saved.end),
      overnight: saved.isWorkday && endsNextDay(saved.start, saved.end),
      meal: String(saved.mealMinutes),
      late: String(saved.lateToleranceMinutes),
      absence: String(saved.absenceThresholdMinutes),
    }
  })
}

function PolicyForm({ policy, onClose }: { policy?: Policy; onClose: () => void }) {
  const create = useCreatePolicy()
  const edit = useUpdatePolicy()
  const saving = create.isPending || edit.isPending
  const toast = useToast()
  const [name, setName] = useState(policy?.name ?? '')
  const [days, setDays] = useState<DayDraft[]>(() => (policy ? draftsOf(policy) : defaultDays()))
  const [error, setError] = useState<string | null>(null)
  const [requireAuth, setRequireAuth] = useState(policy?.overtime?.requireAuthorization ?? false)
  const [threshold, setThreshold] = useState(String(policy?.overtime?.thresholdMinutes ?? 0))
  const [rounding, setRounding] = useState(String(policy?.overtime?.roundingMinutes ?? 0))
  const thresholdValid = Number.isInteger(Number(threshold)) && Number(threshold) >= 0 && Number(threshold) <= 120

  const update = (index: number, patch: Partial<DayDraft>) =>
    setDays((current) => current.map((day, i) => (i === index ? { ...day, ...patch } : day)))

  const firstWorkday = days.find((d) => d.isWorkday)
  const hasProblem = days.some((d, i) => dayProblem(d, days[(i + 1) % days.length]) !== null)
  const anyWorkday = days.some((d) => d.isWorkday)

  function copyToAll() {
    if (!firstWorkday) return
    setDays((current) =>
      current.map((day) =>
        day.isWorkday
          ? {
            ...day,
            start: firstWorkday.start,
            end: firstWorkday.end,
            overnight: firstWorkday.overnight,
            meal: firstWorkday.meal,
            late: firstWorkday.late,
            absence: firstWorkday.absence,
          }
          : day,
      ),
    )
    toast('success', `Se copió el horario de ${weekdayLabel(firstWorkday.day)} a los demás días laborales.`)
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    const payload: PolicyDay[] = days.map((d) => ({
      day: d.day,
      isWorkday: d.isWorkday,
      start: toApiTime(d.start || '09:00'),
      end: toApiTime(d.end || '18:00'),
      lateToleranceMinutes: d.isWorkday ? Number(d.late) : 0,
      absenceThresholdMinutes: d.isWorkday ? Number(d.absence) : 0,
      mealMinutes: d.isWorkday ? Number(d.meal) : 0,
    }))
    try {
      const input = {
        name: name.trim(),
        days: payload,
        overtime: { requireAuthorization: requireAuth, thresholdMinutes: Number(threshold), roundingMinutes: Number(rounding) },
      }
      if (policy) {
        await edit.mutateAsync({ id: policy.id, input })
        toast('success', 'Política actualizada. Los cambios aplican a los días que aún no se cierran.')
      } else {
        await create.mutateAsync(input)
        toast('success', 'Política creada.')
      }
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar la política.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-5" noValidate>
      <Field label="Nombre de la política" required value={name} onChange={(e) => setName(e.target.value)} placeholder="Ej. Horario general de oficina" />

      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-sm font-semibold text-brand-900">Horario semanal</h3>
        <Button variant="secondary" className="h-9" onClick={copyToAll} disabled={!firstWorkday}>
          <Copy className="size-4" aria-hidden="true" />
          Copiar el primer día a todos los laborales
        </Button>
      </div>

      <ul className="space-y-3">
        {days.map((day, index) => {
          const problem = dayProblem(day, days[(index + 1) % days.length])
          const label = weekdayLabel(day.day)
          return (
            <li key={day.day} className={clsx('rounded-2xl border p-4 transition-colors', day.isWorkday ? 'border-slate-200 bg-white' : 'border-slate-100 bg-slate-50')}>
              <div className="flex items-center justify-between gap-3">
                <label className="flex cursor-pointer items-center gap-3 font-semibold text-brand-900">
                  <input
                    type="checkbox"
                    checked={day.isWorkday}
                    onChange={(e) => update(index, { isWorkday: e.target.checked })}
                    className="size-5 accent-accent-600"
                  />
                  {label}
                </label>
                {!day.isWorkday && <span className="text-sm text-slate-400">Día de descanso</span>}
              </div>

              {day.isWorkday && (
                <>
                  <label
                    className={clsx(
                      'mt-3 flex cursor-pointer items-start gap-3 rounded-xl px-3 py-2 ring-1 transition-colors',
                      day.overnight ? 'bg-indigo-50 ring-indigo-200' : 'bg-white ring-slate-200 hover:bg-slate-50',
                    )}
                  >
                    <input
                      type="checkbox"
                      checked={day.overnight}
                      onChange={(e) =>
                        // Al activarlo se propone un horario nocturno típico si la salida aún es de la tarde.
                        update(index, e.target.checked ? { overnight: true, end: minutesOf(day.end) >= minutesOf(day.start) ? '06:00' : day.end } : { overnight: false })
                      }
                      className="mt-0.5 size-5 accent-accent-600"
                    />
                    <span>
                      <span className="flex items-center gap-1.5 text-sm font-semibold text-brand-900">
                        <Moon className="size-4 text-indigo-600" aria-hidden="true" />
                        Turno nocturno
                      </span>
                      <span className="block text-xs text-slate-500">La salida es a la mañana del día siguiente (por ejemplo, de 21:00 a 06:00).</span>
                    </span>
                  </label>
                  <div className="mt-4 grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-5">
                    <Field label="Hora de entrada" type="time" value={day.start} onChange={(e) => update(index, { start: e.target.value })} />
                    <Field
                      label={day.overnight ? 'Hora de salida (día siguiente)' : 'Hora de salida'}
                      type="time"
                      value={day.end}
                      onChange={(e) => update(index, { end: e.target.value })}
                    />
                    <Field
                      label="Comida (minutos)"
                      type="number"
                      min={0}
                      max={240}
                      inputMode="numeric"
                      value={day.meal}
                      onChange={(e) => update(index, { meal: e.target.value })}
                    />
                    <Field
                      label="Tolerancia (minutos)"
                      type="number"
                      min={0}
                      inputMode="numeric"
                      value={day.late}
                      onChange={(e) => update(index, { late: e.target.value })}
                    />
                    <Field
                      label="Falta después de (minutos)"
                      type="number"
                      min={0}
                      inputMode="numeric"
                      value={day.absence}
                      onChange={(e) => update(index, { absence: e.target.value })}
                    />
                  </div>

                  {problem ? (
                    <p role="alert" className="mt-3 rounded-lg bg-red-50 px-3 py-2 text-xs text-red-700">
                      {label}: {problem}
                    </p>
                  ) : (
                    <p className="mt-3 flex flex-wrap items-center gap-x-2 gap-y-1 rounded-lg bg-slate-50 px-3 py-2 text-xs text-slate-600">
                      {day.overnight && (
                        <>
                          <span className="font-medium text-indigo-700">
                            Entra a las {day.start} y sale a las {day.end} del día siguiente ({formatHours(shiftMinutes(day))})
                          </span>
                          <span aria-hidden="true">·</span>
                        </>
                      )}
                      <span>
                        Puntual hasta las <strong className="text-emerald-700">{timeAfter(day.start, Number(day.late))}</strong>
                      </span>
                      <span aria-hidden="true">·</span>
                      <span>
                        retardo hasta las <strong className="text-amber-700">{timeAfter(day.start, Math.max(Number(day.absence) - 1, Number(day.late)))}</strong>
                      </span>
                      <span aria-hidden="true">·</span>
                      <span>
                        falta desde las <strong className="text-red-700">{timeAfter(day.start, Number(day.absence))}</strong>
                      </span>
                      {Number(day.meal) > 0 && (
                        <>
                          <span aria-hidden="true">·</span>
                          <span className="inline-flex items-center gap-1">
                            <Utensils className="size-3" aria-hidden="true" /> comida de {day.meal} min
                          </span>
                        </>
                      )}
                    </p>
                  )}
                </>
              )}
            </li>
          )
        })}
      </ul>

      <section className="rounded-2xl border border-slate-200 bg-white p-4" aria-labelledby="horas-extra">
        <h3 id="horas-extra" className="flex items-center gap-2 text-sm font-semibold text-brand-900">
          <Hourglass className="size-4 text-accent-600" aria-hidden="true" />
          Horas extra
        </h3>
        <p className="mt-1 text-xs text-slate-500">
          Aplican a todos los empleados con esta política. Se suman a los topes de la Ley Federal del Trabajo (4 h por día, 4 días y el máximo semanal del año);
          nunca los relajan. Doble y triple se calculan como siempre.
        </p>
        <OvertimeExplainer />

        <label
          className={clsx(
            'mt-3 flex cursor-pointer items-start gap-3 rounded-xl px-3 py-2 ring-1 transition-colors',
            requireAuth ? 'bg-amber-50 ring-amber-200' : 'bg-white ring-slate-200 hover:bg-slate-50',
          )}
        >
          <input type="checkbox" checked={requireAuth} onChange={(e) => setRequireAuth(e.target.checked)} className="mt-0.5 size-5 accent-accent-600" />
          <span>
            <span className="block text-sm font-semibold text-brand-900">Exigir autorización previa</span>
            <span className="block text-xs text-slate-500">
              Solo cuenta como tiempo extra pagable lo que tenga una incidencia de “Autorización de tiempo extra” aprobada. El resto se reporta como “extra no
              autorizado” y no entra en la prenómina.
            </span>
          </span>
        </label>

        <div className="mt-3 grid gap-3 sm:grid-cols-2">
          <Field
            label="Mínimo para contar (minutos)"
            type="number"
            min={0}
            max={120}
            inputMode="numeric"
            value={threshold}
            onChange={(e) => setThreshold(e.target.value)}
            hint="Si el excedente del día es menor, no cuenta como extra."
          />
          <SelectField label="Redondeo hacia abajo" value={rounding} onChange={(e) => setRounding(e.target.value)}>
            <option value="0">Sin redondeo</option>
            <option value="5">Bloques de 5 min</option>
            <option value="10">Bloques de 10 min</option>
            <option value="15">Bloques de 15 min</option>
            <option value="30">Bloques de 30 min</option>
            <option value="60">Bloques de 1 hora</option>
          </SelectField>
        </div>
        {!thresholdValid && <p className="mt-2 text-xs text-red-700">El mínimo debe ser un número entre 0 y 120.</p>}
      </section>

      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      {!anyWorkday && <p className="text-sm text-amber-700">Marca al menos un día laboral.</p>}

      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={saving} disabled={!name.trim() || hasProblem || !anyWorkday || !thresholdValid}>
          {policy ? 'Guardar cambios' : 'Guardar política'}
        </Button>
      </div>
    </form>
  )
}
