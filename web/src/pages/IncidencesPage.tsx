import clsx from 'clsx'
import {
  CalendarCheck,
  CalendarClock,
  Check,
  FilePlus2,
  Fingerprint,
  HeartPulse,
  Inbox,
  Palmtree,
  ShieldCheck,
  Timer,
  X,
  type LucideIcon,
} from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import {
  useApproveIncidence,
  useCancelIncidence,
  useCreateIncidence,
  useIncidences,
  usePendingIncidences,
  useRejectIncidence,
  useVacationBalance,
} from '../api/queries'
import type { AccessKind, Incidence, IncidenceStatus, IncidenceType } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { ProgressRing } from '../components/charts'
import { EmployeePicker, type PickedEmployee } from '../components/EmployeePicker'
import { Button, Card, ChoiceCards, EmptyState, ErrorState, Field, Modal, PageHeader, SelectField, Skeleton, useToast } from '../components/ui'
import {
  accessLabels,
  formatDate,
  formatDateRange,
  incidenceStatusLabels,
  incidenceTypeHints,
  incidenceTypeLabels,
  toIsoDate,
} from '../lib/format'

const typeIcon: Record<IncidenceType, LucideIcon> = {
  MissedPunch: Fingerprint,
  Permission: CalendarClock,
  Vacation: Palmtree,
  SickLeave: HeartPulse,
  AbsenceJustification: CalendarCheck,
  OvertimeAuthorization: Timer,
}

const typeTone: Record<IncidenceType, string> = {
  MissedPunch: 'bg-sky-100 text-sky-700',
  Permission: 'bg-violet-100 text-violet-700',
  Vacation: 'bg-emerald-100 text-emerald-700',
  SickLeave: 'bg-rose-100 text-rose-700',
  AbsenceJustification: 'bg-teal-100 text-teal-700',
  OvertimeAuthorization: 'bg-amber-100 text-amber-700',
}

const statusTone: Record<IncidenceStatus, string> = {
  Pending: 'bg-amber-100 text-amber-800 ring-amber-200',
  Approved: 'bg-emerald-100 text-emerald-800 ring-emerald-200',
  Rejected: 'bg-red-100 text-red-800 ring-red-200',
  Cancelled: 'bg-slate-100 text-slate-600 ring-slate-200',
}

type Tab = 'mine' | 'review' | 'team'

export function IncidencesPage() {
  const { user, hasRole } = useAuth()
  const isManager = hasRole('Admin', 'Supervisor')
  const [tab, setTab] = useState<Tab>(isManager ? 'review' : 'mine')
  const [status, setStatus] = useState<IncidenceStatus | ''>('')
  const [creating, setCreating] = useState(false)
  const [reviewing, setReviewing] = useState<{ incidence: Incidence; approve: boolean } | null>(null)
  const pending = usePendingIncidences(isManager)

  const list = useIncidences(
    tab === 'review'
      ? { toReview: true }
      : tab === 'mine'
        ? { employeeId: user?.employeeId ?? undefined, status: status || undefined }
        : { status: status || undefined },
    tab !== 'mine' || Boolean(user?.employeeId),
  )

  const tabs: { value: Tab; label: string; badge?: number }[] = [
    ...(isManager ? [{ value: 'review' as const, label: 'Por aprobar', badge: pending.data?.count ?? 0 }] : []),
    ...(user?.employeeId ? [{ value: 'mine' as const, label: 'Mis solicitudes' }] : []),
    ...(isManager ? [{ value: 'team' as const, label: hasRole('Admin') ? 'Toda la empresa' : 'Mi equipo' }] : []),
  ]

  return (
    <>
      <PageHeader
        title="Incidencias"
        description={
          isManager
            ? 'Permisos, vacaciones, incapacidades, justificantes, olvidos de checada y tiempo extra. Ningún registro se edita: todo queda con su aprobación.'
            : 'Pide permisos, vacaciones o corrige un olvido de checada. Tu supervisor recibe la solicitud y te avisamos por correo.'
        }
        actions={
          <Button onClick={() => setCreating(true)}>
            <FilePlus2 className="size-4" aria-hidden="true" />
            Nueva solicitud
          </Button>
        }
      />

      {user?.employeeId && <VacationCard />}

      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <div role="tablist" aria-label="Vista" className="flex rounded-xl bg-slate-100 p-1">
          {tabs.map((t) => (
            <button
              key={t.value}
              type="button"
              role="tab"
              aria-selected={tab === t.value}
              onClick={() => setTab(t.value)}
              className={clsx(
                'flex items-center gap-2 rounded-lg px-3.5 py-1.5 text-sm font-medium transition-all',
                tab === t.value ? 'bg-white text-brand-900 shadow-sm' : 'text-slate-500 hover:text-slate-800',
              )}
            >
              {t.label}
              {t.badge !== undefined && t.badge > 0 && (
                <span className="grid min-w-5 place-items-center rounded-full bg-red-500 px-1.5 text-[11px] font-bold text-white">{t.badge}</span>
              )}
            </button>
          ))}
        </div>
        {tab !== 'review' && (
          <SelectField label="Estatus" value={status} onChange={(e) => setStatus(e.target.value as IncidenceStatus | '')} className="w-48">
            <option value="">Todos</option>
            {(Object.keys(incidenceStatusLabels) as IncidenceStatus[]).map((s) => (
              <option key={s} value={s}>
                {incidenceStatusLabels[s]}
              </option>
            ))}
          </SelectField>
        )}
      </div>

      <Card className="overflow-hidden">
        {list.isPending && (
          <div className="space-y-3 p-5">
            {Array.from({ length: 4 }, (_, i) => (
              <Skeleton key={i} className="h-20 w-full rounded-2xl" />
            ))}
          </div>
        )}
        {list.isError && <ErrorState message="No se pudieron cargar las incidencias." onRetry={() => void list.refetch()} />}
        {list.data && list.data.items.length === 0 && (
          <EmptyState
            title={tab === 'review' ? 'Todo al día' : 'Sin solicitudes'}
            description={tab === 'review' ? 'No hay solicitudes pendientes de aprobar.' : 'Aquí aparecerán tus permisos, vacaciones y correcciones.'}
          />
        )}
        {list.data && list.data.items.length > 0 && (
          <ul className="divide-y divide-slate-100">
            {list.data.items.map((incidence) => (
              <IncidenceRow
                key={incidence.id}
                incidence={incidence}
                showEmployee={tab !== 'mine'}
                onReview={(approve) => setReviewing({ incidence, approve })}
              />
            ))}
          </ul>
        )}
      </Card>

      <NewIncidenceModal open={creating} onClose={() => setCreating(false)} />
      <ReviewModal state={reviewing} onClose={() => setReviewing(null)} />
    </>
  )
}

function VacationCard() {
  const balance = useVacationBalance()
  const data = balance.data
  if (balance.isError) {
    return (
      <Card className="mb-6">
        <ErrorState message="No se pudo cargar tu saldo de vacaciones." onRetry={() => void balance.refetch()} />
      </Card>
    )
  }
  const used = data ? data.used + data.pending : 0
  const pct = data && data.entitled > 0 ? Math.min(100, Math.round((used / data.entitled) * 100)) : 0

  return (
    <Card className="mb-6 overflow-hidden">
      {/* Tintes translúcidos: se ven bien en tema claro y oscuro (un degradado de tonos claros fijos no se remapea). */}
      <div className="relative flex flex-wrap items-center gap-6 overflow-hidden bg-gradient-to-br from-emerald-500/12 via-transparent to-sky-500/12 p-5">
        <div className="pointer-events-none absolute -right-16 -top-16 size-56 rounded-full bg-emerald-400/15 blur-3xl" aria-hidden="true" />
        <div className="relative shrink-0">
          <ProgressRing value={pct / 100} size={88} thickness={8} label="Vacaciones usadas o en trámite">
            <Palmtree className="size-7 text-emerald-600" aria-hidden="true" />
          </ProgressRing>
        </div>
        <div className="relative min-w-0 flex-1">
          <p className="text-sm font-semibold text-brand-900">Tus vacaciones</p>
          {data ? (
            <p className="text-xs text-slate-500">
              {data.entitled > 0
                ? `Año de servicio ${data.serviceYear} · del ${formatDate(data.periodStart)} al ${formatDate(data.periodEnd)}`
                : `Las vacaciones se generan al cumplir tu primer año (${formatDate(data.periodEnd)}).`}
            </p>
          ) : (
            <Skeleton className="mt-1 h-4 w-60" />
          )}
          <div className="mt-3 h-2 max-w-md overflow-hidden rounded-full bg-slate-200" aria-hidden="true">
            <div
              className="h-full rounded-full bg-gradient-to-r from-emerald-400 to-sky-400 shadow-[0_0_12px_-2px_rgb(52_211_153)] transition-[width] duration-700"
              style={{ width: `${pct}%` }}
            />
          </div>
        </div>
        <dl className="relative grid grid-cols-3 gap-3 text-center">
          {[
            ['Disponibles', data?.available, 'text-emerald-600'],
            ['Usados', data?.used, 'text-brand-900'],
            ['En trámite', data?.pending, 'text-amber-600'],
          ].map(([label, value, tone]) => (
            <div key={label as string} className="min-w-20 rounded-2xl bg-white/80 px-3 py-2 ring-1 ring-slate-200/70 backdrop-blur">
              <dt className="text-[11px] font-medium uppercase tracking-wide text-slate-500">{label}</dt>
              <dd className={clsx('text-2xl font-extrabold tabular-nums', tone as string)}>{value ?? '—'}</dd>
            </div>
          ))}
        </dl>
      </div>
      <p className="border-t border-slate-100 px-5 py-2 text-[11px] text-slate-500">
        Días según el artículo 76 de la Ley Federal del Trabajo; solo se descuentan días laborales de tu horario.
      </p>
    </Card>
  )
}

function IncidenceRow({ incidence, showEmployee, onReview }: { incidence: Incidence; showEmployee: boolean; onReview: (approve: boolean) => void }) {
  const Icon = typeIcon[incidence.type]
  const cancel = useCancelIncidence()
  const toast = useToast()

  return (
    <li className="flex flex-wrap items-start gap-4 px-5 py-4">
      <span className={clsx('grid size-11 shrink-0 place-items-center rounded-2xl', typeTone[incidence.type])} aria-hidden="true">
        <Icon className="size-5" />
      </span>
      <div className="min-w-0 flex-1">
        <p className="flex flex-wrap items-center gap-2">
          <span className="font-semibold text-brand-900">{incidenceTypeLabels[incidence.type]}</span>
          <span className={clsx('rounded-full px-2 py-0.5 text-[11px] font-semibold ring-1', statusTone[incidence.status])}>
            {incidenceStatusLabels[incidence.status]}
          </span>
          {showEmployee && <span className="text-sm text-slate-500">· {incidence.employeeName}</span>}
        </p>
        <p className="mt-0.5 text-sm capitalize text-slate-700">
          {formatDateRange(incidence.fromDate, incidence.toDate)}
          {incidence.punchKind && incidence.punchTime && (
            <span className="normal-case text-slate-500">
              {' '}
              · {accessLabels[incidence.punchKind]} a las {incidence.punchTime.slice(0, 5)}
            </span>
          )}
          {incidence.minutes !== null && (
            <span className="normal-case text-slate-500">
              {' '}
              · {Math.floor(incidence.minutes / 60)} h {String(incidence.minutes % 60).padStart(2, '0')} min por día
            </span>
          )}
        </p>
        <p className="mt-1 text-sm text-slate-500">“{incidence.reason}”</p>
        {incidence.reviewedByName && incidence.status !== 'Cancelled' && (
          <p className="mt-1 text-xs text-slate-500">
            {incidence.status === 'Approved' ? 'Aprobó' : 'Rechazó'} {incidence.reviewedByName}
            {incidence.reviewedAtUtc && ` el ${new Date(incidence.reviewedAtUtc).toLocaleString('es-MX', { dateStyle: 'medium', timeStyle: 'short' })}`}
            {incidence.reviewComment && <span className="block italic">“{incidence.reviewComment}”</span>}
          </p>
        )}
        <p className="mt-1 text-[11px] text-slate-400">
          Solicitada el {new Date(incidence.requestedAtUtc).toLocaleString('es-MX', { dateStyle: 'medium', timeStyle: 'short' })}
        </p>
      </div>
      <div className="flex shrink-0 gap-2">
        {incidence.canReview && (
          <>
            <Button variant="secondary" onClick={() => onReview(false)}>
              <X className="size-4" aria-hidden="true" />
              Rechazar
            </Button>
            <Button onClick={() => onReview(true)}>
              <Check className="size-4" aria-hidden="true" />
              Aprobar
            </Button>
          </>
        )}
        {incidence.canCancel && (
          <Button
            variant="ghost"
            loading={cancel.isPending}
            onClick={() =>
              void cancel
                .mutateAsync(incidence.id)
                .then(() => toast('success', 'Solicitud cancelada.'))
                .catch((err: unknown) => toast('error', err instanceof ApiError ? err.message : 'No se pudo cancelar.'))
            }
          >
            Cancelar solicitud
          </Button>
        )}
      </div>
    </li>
  )
}

function ReviewModal({ state, onClose }: { state: { incidence: Incidence; approve: boolean } | null; onClose: () => void }) {
  const approve = useApproveIncidence()
  const reject = useRejectIncidence()
  const toast = useToast()
  const [comment, setComment] = useState('')
  const [error, setError] = useState<string | null>(null)
  const busy = approve.isPending || reject.isPending

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!state) return
    setError(null)
    try {
      if (state.approve) {
        await approve.mutateAsync({ id: state.incidence.id, comment: comment.trim() || null })
        toast('success', 'Solicitud aprobada. Se avisó al empleado.')
      } else {
        await reject.mutateAsync({ id: state.incidence.id, comment: comment.trim() })
        toast('success', 'Solicitud rechazada. Se avisó al empleado.')
      }
      setComment('')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo completar la revisión.')
    }
  }

  return (
    <Modal open={state !== null} title={state?.approve ? 'Aprobar solicitud' : 'Rechazar solicitud'} onClose={onClose}>
      {state && (
        <form onSubmit={(e) => void submit(e)} className="space-y-4">
          <div className="rounded-2xl bg-slate-50 px-4 py-3 text-sm">
            <p className="font-semibold text-brand-900">
              {incidenceTypeLabels[state.incidence.type]} · {state.incidence.employeeName}
            </p>
            <p className="capitalize text-slate-600">{formatDateRange(state.incidence.fromDate, state.incidence.toDate)}</p>
            <p className="mt-1 text-slate-500">“{state.incidence.reason}”</p>
          </div>
          {state.approve && state.incidence.type === 'MissedPunch' && (
            <p className="rounded-xl bg-sky-50 px-3 py-2 text-xs text-sky-800 ring-1 ring-sky-200">
              Al aprobar se agrega el movimiento faltante como «corrección aprobada». Los registros existentes no se modifican.
            </p>
          )}
          <label className="block">
            <span className="mb-1.5 block text-sm font-medium text-slate-700">
              Comentario {state.approve ? '(opcional)' : '(obligatorio)'}
            </span>
            <textarea
              value={comment}
              onChange={(e) => setComment(e.target.value)}
              maxLength={500}
              rows={3}
              required={!state.approve}
              className="w-full rounded-xl border border-slate-300 bg-white px-3 py-2 text-sm shadow-sm focus:border-accent-600 focus:outline-none focus:ring-2 focus:ring-accent-600/30"
            />
          </label>
          {error && (
            <p role="alert" className="text-sm text-red-600">
              {error}
            </p>
          )}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={onClose}>
              Cancelar
            </Button>
            <Button type="submit" loading={busy} disabled={!state.approve && comment.trim() === ''}>
              {state.approve ? 'Aprobar' : 'Rechazar'}
            </Button>
          </div>
        </form>
      )}
    </Modal>
  )
}

function NewIncidenceModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { user, hasRole } = useAuth()
  const isManager = hasRole('Admin', 'Supervisor')
  const create = useCreateIncidence()
  const toast = useToast()
  const today = toIsoDate(new Date())

  const [type, setType] = useState<IncidenceType>('MissedPunch')
  // Buscador en el servidor: funciona igual con 20 o con 2 000 empleados.
  const [forEmployee, setForEmployee] = useState<PickedEmployee | null>(null)
  const employeeId = forEmployee && forEmployee.id !== user?.employeeId ? forEmployee.id : ''
  const [from, setFrom] = useState(today)
  const [to, setTo] = useState(today)
  const [punchKind, setPunchKind] = useState<AccessKind>('CheckOut')
  const [punchTime, setPunchTime] = useState('18:00')
  const [hours, setHours] = useState('1')
  const [reason, setReason] = useState('')
  const [error, setError] = useState<string | null>(null)

  const single = type === 'MissedPunch'

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await create.mutateAsync({
        employeeId: employeeId || null,
        type,
        fromDate: from,
        toDate: single ? from : to,
        reason: reason.trim(),
        punchKind: single ? punchKind : null,
        punchTime: single ? `${punchTime}:00` : null,
        minutes: type === 'OvertimeAuthorization' ? Math.round(Number(hours) * 60) : null,
      })
      toast('success', 'Solicitud enviada.')
      setReason('')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo enviar la solicitud.')
    }
  }

  return (
    <Modal open={open} title="Nueva solicitud" onClose={onClose} wide>
      <form onSubmit={(e) => void submit(e)} className="space-y-5">
        <ChoiceCards
          legend="Tipo de incidencia"
          value={type}
          onChange={setType}
          options={(Object.keys(incidenceTypeLabels) as IncidenceType[])
            .filter((t) => t !== 'OvertimeAuthorization' || isManager)
            .map((t) => ({ value: t, label: incidenceTypeLabels[t], hint: incidenceTypeHints[t] }))}
        />

        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {isManager && (
            <EmployeePicker
              label="Para"
              value={forEmployee}
              activeOnly
              allLabel={user?.employeeId ? 'Para mí' : 'Elige un empleado'}
              onChange={setForEmployee}
              className="sm:col-span-2"
            />
          )}
          <Field
            label={single ? 'Fecha' : 'Desde'}
            type="date"
            value={from}
            max={single ? today : undefined}
            onChange={(e) => {
              setFrom(e.target.value)
              if (e.target.value > to) setTo(e.target.value)
            }}
            required
          />
          {!single && <Field label="Hasta" type="date" value={to} min={from} onChange={(e) => setTo(e.target.value)} required />}
          {single && (
            <>
              <SelectField label="Movimiento olvidado" value={punchKind} onChange={(e) => setPunchKind(e.target.value as AccessKind)}>
                {(Object.keys(accessLabels) as AccessKind[]).map((k) => (
                  <option key={k} value={k}>
                    {accessLabels[k]}
                  </option>
                ))}
              </SelectField>
              <Field label="Hora real" type="time" value={punchTime} onChange={(e) => setPunchTime(e.target.value)} required />
            </>
          )}
          {type === 'OvertimeAuthorization' && (
            <Field label="Horas extra por día" type="number" min={0.25} max={12} step={0.25} value={hours} onChange={(e) => setHours(e.target.value)} required />
          )}
        </div>

        <label className="block">
          <span className="mb-1.5 block text-sm font-medium text-slate-700">Motivo</span>
          <textarea
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            maxLength={500}
            rows={3}
            required
            placeholder={single ? 'Por ejemplo: se me descargó el celular al salir.' : 'Explica brevemente el motivo.'}
            className="w-full rounded-xl border border-slate-300 bg-white px-3 py-2 text-sm shadow-sm focus:border-accent-600 focus:outline-none focus:ring-2 focus:ring-accent-600/30"
          />
          <span className="mt-1 block text-right text-[11px] text-slate-400">{reason.length}/500</span>
        </label>

        <p className="flex items-start gap-2 rounded-xl bg-slate-50 px-3 py-2 text-xs text-slate-600">
          <ShieldCheck className="mt-0.5 size-4 shrink-0 text-accent-600" aria-hidden="true" />
          Los registros de asistencia nunca se editan. La solicitud queda con tu motivo, quién la aprueba y cuándo, para que tu historial sea íntegro.
        </p>

        {error && (
          <p role="alert" className="rounded-xl bg-red-50 px-3 py-2 text-sm text-red-700">
            {error}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button type="submit" loading={create.isPending} disabled={reason.trim() === '' || (isManager && !user?.employeeId && !employeeId)}>
            <Inbox className="size-4" aria-hidden="true" />
            Enviar solicitud
          </Button>
        </div>
      </form>
    </Modal>
  )
}
