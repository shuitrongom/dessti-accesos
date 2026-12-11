import clsx from 'clsx'
import { Ban, CalendarClock, Copy, FilePlus2, Gauge, Infinity as InfinityIcon, KeyRound, Plus, Receipt, Unlock } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import {
  useRecordCharge,
  useRecordPayment,
  useResetAdminPassword,
  useSetCompanyLimit,
  useSetPlan,
  useSetSubscription,
  useTenantAdmins,
  useTenantStatement,
  useUnlockAdmin,
  useVoidCharge,
  useVoidPayment,
} from '../api/queries'
import type { ExtraCharge, Payment, PaymentMethod, SubscriptionState, TenantAdmin, TenantRow } from '../api/types'
import { billingCycleLabels, formatDate, formatMoney, toIsoDate } from '../lib/format'
import { paymentMethodLabels } from '../lib/platform'
import { Button, Field, Modal, MoneyField, SelectField, Skeleton, useToast } from './ui'

const methods = Object.keys(paymentMethodLabels) as PaymentMethod[]

/** Saldo con su color: rojo si debe, verde si está al corriente o tiene saldo a favor. */
export function BalanceChip({ balance, currency, className }: { balance: number; currency: string; className?: string }) {
  const owes = balance > 0
  return (
    <span
      className={clsx(
        'inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 text-xs font-semibold tabular-nums',
        owes ? 'bg-red-100 text-red-700' : 'bg-emerald-100 text-emerald-700',
        className,
      )}
    >
      {owes ? `Debe ${formatMoney(balance, currency)}` : balance < 0 ? `A favor ${formatMoney(-balance, currency)}` : 'Al corriente'}
    </span>
  )
}

/* ───────────── Pagos y estado de cuenta ───────────── */

export function PaymentsModal({ tenant, currency, onClose }: { tenant: TenantRow | null; currency: string; onClose: () => void }) {
  return (
    <Modal open={tenant !== null} title={tenant ? `Pagos de ${tenant.name}` : 'Pagos'} onClose={onClose} wide>
      {tenant && <PaymentsPanel key={tenant.id} tenant={tenant} currency={currency} />}
    </Modal>
  )
}

function PaymentsPanel({ tenant, currency }: { tenant: TenantRow; currency: string }) {
  const statement = useTenantStatement(tenant.id)
  const record = useRecordPayment()
  const toast = useToast()
  const [adding, setAdding] = useState(false)
  const [voiding, setVoiding] = useState<Payment | null>(null)
  const recordCharge = useRecordCharge()
  const [addingCharge, setAddingCharge] = useState(false)
  const [voidingCharge, setVoidingCharge] = useState<ExtraCharge | null>(null)
  const data = statement.data

  return (
    <div className="space-y-6">
      {!data ? (
        <Skeleton className="h-28 w-full" />
      ) : (
        <div className="grid gap-3 sm:grid-cols-3">
          {[
            { label: 'Correspondía cobrar', value: data.expected, tone: 'from-brand-900 to-brand-700' },
            { label: 'Pagado', value: data.paid, tone: 'from-emerald-600 to-teal-500' },
            {
              label: data.balance > 0 ? 'Saldo pendiente' : data.balance < 0 ? 'Saldo a favor' : 'Al corriente',
              value: Math.abs(data.balance),
              tone: data.balance > 0 ? 'from-red-600 to-rose-500' : 'from-sky-600 to-indigo-500',
            },
          ].map((item, i) => (
            <div key={item.label} className={clsx('animate-fade-up rounded-2xl bg-gradient-to-br p-4 text-white shadow-lift', item.tone)} style={{ animationDelay: `${i * 70}ms` }}>
              <p className="text-xs text-white/75">{item.label}</p>
              <p className="mt-1 text-2xl font-extrabold tabular-nums">{formatMoney(item.value, currency)}</p>
            </div>
          ))}
        </div>
      )}

      {data?.nextChargeDate && (
        <p className="text-sm text-slate-500">
          Próximo cobro: <strong className="text-slate-800">{formatDate(data.nextChargeDate, { weekday: 'long', day: 'numeric', month: 'long' })}</strong> ·{' '}
          {tenant.isGroup
            ? `${formatMoney(tenant.periodAmount ?? 0, currency)} hoy (${tenant.billableCompanies ?? 0} empresas × ${formatMoney(tenant.billingAmount, currency)}; se cuentan las activas el día del corte)`
            : formatMoney(tenant.billingAmount, currency)}{' '}
          ({billingCycleLabels[tenant.billingCycle].toLowerCase()})
        </p>
      )}

      {addingCharge && (
        <RecordChargeForm
          currency={currency}
          loading={recordCharge.isPending}
          onCancel={() => setAddingCharge(false)}
          onSubmit={async (input) => {
            await recordCharge.mutateAsync({ id: tenant.id, input })
            toast('success', `Cargo «${input.concept}» de ${formatMoney(input.amount, currency)} registrado.`)
            setAddingCharge(false)
          }}
        />
      )}

      {adding ? (
        <RecordPaymentForm
          currency={currency}
          suggested={data && data.balance > 0 ? data.balance : tenant.isGroup ? (tenant.periodAmount ?? 0) : tenant.billingAmount}
          loading={record.isPending}
          onCancel={() => setAdding(false)}
          onSubmit={async (input) => {
            await record.mutateAsync({ id: tenant.id, input })
            toast('success', `Pago de ${formatMoney(input.amount, currency)} registrado.`)
            setAdding(false)
          }}
        />
      ) : (
        <div className="flex flex-wrap gap-2">
          <Button onClick={() => setAdding(true)}>
            <Plus className="size-4" aria-hidden="true" />
            Registrar pago
          </Button>
          {!addingCharge && (
            <Button variant="secondary" onClick={() => setAddingCharge(true)}>
              <FilePlus2 className="size-4" aria-hidden="true" />
              Registrar cargo adicional
            </Button>
          )}
        </div>
      )}

      {data && data.extraCharges.length > 0 && (
        <section aria-labelledby="cargos-adicionales">
          <h3 id="cargos-adicionales" className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
            <FilePlus2 className="size-4 text-accent-600" aria-hidden="true" />
            Cargos adicionales
          </h3>
          <ul className="space-y-2">
            {data.extraCharges.map((c) => (
              <li key={c.id} className={clsx('flex items-start justify-between gap-3 rounded-xl p-3 ring-1 ring-slate-200', c.isVoided ? 'bg-slate-50 opacity-70' : 'bg-white')}>
                <div className="min-w-0">
                  <p className={clsx('font-semibold text-slate-800', c.isVoided && 'line-through')}>
                    {c.concept} · <span className="tabular-nums">{formatMoney(c.amount, currency)}</span>
                  </p>
                  <p className="text-xs text-slate-500">
                    {formatDate(c.chargedOn, { day: 'numeric', month: 'short', year: 'numeric' })}
                    {c.recordedBy && ` · ${c.recordedBy}`}
                  </p>
                  {c.isVoided && <p className="mt-1 text-xs font-medium text-red-700">Anulado: {c.voidReason}</p>}
                </div>
                {!c.isVoided && (
                  <Button variant="ghost" className="min-h-8 px-2 text-xs" onClick={() => setVoidingCharge(c)} aria-label={`Anular cargo ${c.concept}`}>
                    <Ban className="size-3.5" aria-hidden="true" />
                    Anular
                  </Button>
                )}
              </li>
            ))}
          </ul>
        </section>
      )}

      <div className="grid gap-6 lg:grid-cols-2">
        <section aria-labelledby="pagos-recibidos">
          <h3 id="pagos-recibidos" className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
            <Receipt className="size-4 text-accent-600" aria-hidden="true" />
            Pagos recibidos
          </h3>
          {statement.isPending && <Skeleton className="h-24 w-full" />}
          {data && data.payments.length === 0 && <p className="text-sm text-slate-500">Aún no hay pagos registrados.</p>}
          <ul className="space-y-2">
            {data?.payments.map((p) => (
              <li key={p.id} className={clsx('rounded-xl p-3 ring-1', p.isVoided ? 'bg-slate-50 ring-slate-200 opacity-70' : 'bg-white ring-slate-200')}>
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <p className={clsx('font-semibold tabular-nums text-slate-800', p.isVoided && 'line-through')}>{formatMoney(p.amount, currency)}</p>
                    <p className="text-xs text-slate-500">
                      {formatDate(p.paidOn, { day: 'numeric', month: 'short', year: 'numeric' })} · {paymentMethodLabels[p.method]}
                      {p.reference && ` · ref. ${p.reference}`}
                    </p>
                    {p.notes && <p className="mt-1 text-xs text-slate-600">{p.notes}</p>}
                    {p.isVoided && <p className="mt-1 text-xs font-medium text-red-700">Anulado: {p.voidReason}</p>}
                  </div>
                  {!p.isVoided && (
                    <Button variant="ghost" className="min-h-8 px-2 text-xs" onClick={() => setVoiding(p)} aria-label={`Anular pago de ${formatMoney(p.amount, currency)}`}>
                      <Ban className="size-3.5" aria-hidden="true" />
                      Anular
                    </Button>
                  )}
                </div>
              </li>
            ))}
          </ul>
        </section>

        <section aria-labelledby="cobros-esperados">
          <h3 id="cobros-esperados" className="mb-3 text-sm font-semibold text-brand-900">
            Cobros que correspondían
          </h3>
          {data && data.charges.length === 0 && <p className="text-sm text-slate-500">Todavía no le toca ningún cobro.</p>}
          <ul className="scroll-slim max-h-72 divide-y divide-slate-100 overflow-y-auto rounded-xl ring-1 ring-slate-200">
            {data?.charges.map((c) => (
              <li key={`${c.date}-${c.amount}`} className="flex items-center justify-between gap-3 px-3 py-2 text-sm">
                <span className="text-slate-600">
                  {formatDate(c.date, { day: 'numeric', month: 'short', year: 'numeric' })} · {billingCycleLabels[c.cycle]}
                  {tenant.isGroup && c.units !== undefined && (
                    <span className="ml-1 text-xs text-slate-500">
                      ({c.units} {c.units === 1 ? 'empresa' : 'empresas'} × {formatMoney(c.unitPrice ?? 0, currency)})
                    </span>
                  )}
                </span>
                <span className="font-semibold tabular-nums text-slate-800">{formatMoney(c.amount, currency)}</span>
              </li>
            ))}
          </ul>
          <p className="mt-2 text-xs text-slate-500">Se calculan con el esquema que regía en cada fecha. Mientras una empresa está suspendida no se le generan cobros.</p>
        </section>
      </div>

      <VoidPaymentDialog payment={voiding} currency={currency} onClose={() => setVoiding(null)} />
      <VoidChargeDialog charge={voidingCharge} currency={currency} onClose={() => setVoidingCharge(null)} />
    </div>
  )
}

function RecordChargeForm({
  currency,
  loading,
  onCancel,
  onSubmit,
}: {
  currency: string
  loading: boolean
  onCancel: () => void
  onSubmit: (input: { concept: string; amount: number; chargedOn: string }) => Promise<void>
}) {
  const [concept, setConcept] = useState('')
  const [amount, setAmount] = useState('')
  const [chargedOn, setChargedOn] = useState(toIsoDate(new Date()))
  const [error, setError] = useState<string | null>(null)
  const numeric = Number(amount)
  const valid = concept.trim() !== '' && amount !== '' && Number.isFinite(numeric) && numeric > 0 && Math.round(numeric * 100) === numeric * 100

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await onSubmit({ concept: concept.trim(), amount: numeric, chargedOn })
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo registrar el cargo.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="animate-fade-up space-y-4 rounded-2xl bg-amber-50 p-4 ring-1 ring-amber-200" noValidate>
      <p className="text-sm text-slate-600">
        Un cargo fuera de la suscripción (venta del sistema, implementación, capacitación…). Se suma a lo que la cuenta debe desde su fecha.
      </p>
      <div className="grid gap-4 sm:grid-cols-3">
        <Field label="Concepto" required maxLength={150} value={concept} onChange={(e) => setConcept(e.target.value)} placeholder="Ej. Venta del sistema" autoFocus />
        <MoneyField label="Monto" currency={currency} required value={amount} onChange={(e) => setAmount(e.target.value)} />
        <Field label="Fecha del cargo" type="date" required value={chargedOn} onChange={(e) => setChargedOn(e.target.value)} />
      </div>
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onCancel}>
          Cancelar
        </Button>
        <Button type="submit" loading={loading} disabled={!valid || !chargedOn}>
          Guardar cargo
        </Button>
      </div>
    </form>
  )
}

function VoidChargeDialog({ charge, currency, onClose }: { charge: ExtraCharge | null; currency: string; onClose: () => void }) {
  const voidCharge = useVoidCharge()
  const toast = useToast()
  const [reason, setReason] = useState('')
  const [error, setError] = useState<string | null>(null)

  function close() {
    setReason('')
    setError(null)
    onClose()
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!charge) return
    setError(null)
    try {
      await voidCharge.mutateAsync({ chargeId: charge.id, reason: reason.trim() })
      toast('success', 'Cargo anulado. Queda en el historial con su motivo.')
      close()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo anular el cargo.')
    }
  }

  return (
    <Modal open={charge !== null} title="Anular cargo" onClose={close}>
      {charge && (
        <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
          <p className="text-sm text-slate-600">
            El cargo <strong>{charge.concept}</strong> de <strong>{formatMoney(charge.amount, currency)}</strong> dejará de contar en el saldo. No se borra.
          </p>
          <Field label="Motivo" required maxLength={300} value={reason} onChange={(e) => setReason(e.target.value)} autoFocus />
          {error && (
            <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
              {error}
            </p>
          )}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={close}>
              Cancelar
            </Button>
            <Button type="submit" variant="danger" loading={voidCharge.isPending} disabled={!reason.trim()}>
              Anular cargo
            </Button>
          </div>
        </form>
      )}
    </Modal>
  )
}

/* ───────────── Administradores (soporte) ───────────── */

export function AdminsModal({ tenant, onClose }: { tenant: TenantRow | null; onClose: () => void }) {
  return (
    <Modal open={tenant !== null} title={tenant ? `Administradores de ${tenant.name}` : 'Administradores'} onClose={onClose} wide>
      {tenant && <AdminsPanel key={tenant.id} tenant={tenant} />}
    </Modal>
  )
}

function AdminsPanel({ tenant }: { tenant: TenantRow }) {
  const admins = useTenantAdmins(tenant.id)
  const unlock = useUnlockAdmin()
  const reset = useResetAdminPassword()
  const toast = useToast()
  const [issued, setIssued] = useState<{ email: string; password: string } | null>(null)
  const [confirming, setConfirming] = useState<TenantAdmin | null>(null)
  const [error, setError] = useState<string | null>(null)

  async function doUnlock(admin: TenantAdmin) {
    setError(null)
    try {
      await unlock.mutateAsync({ tenantId: tenant.id, userId: admin.userId })
      toast('success', `${admin.email} desbloqueado.`)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo desbloquear.')
    }
  }

  async function doReset(admin: TenantAdmin) {
    setError(null)
    try {
      const result = (await reset.mutateAsync({ tenantId: tenant.id, userId: admin.userId })) as { email: string; password: string }
      setIssued(result)
      setConfirming(null)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo asignar la contraseña.')
    }
  }

  return (
    <div className="space-y-4">
      <p className="text-sm text-slate-600">
        Soporte para cuando un administrador olvida su contraseña o se bloquea por intentos fallidos. La contraseña temporal se muestra una sola vez y se pide
        cambiarla al entrar. Todo queda en la bitácora.
      </p>
      {issued && (
        <div className="animate-fade-up space-y-2 rounded-2xl bg-emerald-50 p-4 ring-1 ring-emerald-200">
          <p className="text-sm text-emerald-800">
            Contraseña temporal de <strong>{issued.email}</strong>. Cópiala y entrégala por un medio seguro; no se volverá a mostrar.
          </p>
          <div className="flex flex-wrap items-center gap-2">
            <code className="rounded-lg bg-white px-3 py-2 font-mono text-base tracking-wider text-slate-900 ring-1 ring-emerald-200">{issued.password}</code>
            <Button
              variant="secondary"
              onClick={() => {
                void navigator.clipboard?.writeText(issued.password)
                toast('success', 'Copiada al portapapeles.')
              }}
            >
              <Copy className="size-4" aria-hidden="true" />
              Copiar
            </Button>
            <Button variant="ghost" onClick={() => setIssued(null)}>
              Listo
            </Button>
          </div>
        </div>
      )}
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      {admins.isPending && <Skeleton className="h-24 w-full" />}
      {admins.data && admins.data.length === 0 && <p className="text-sm text-slate-500">Esta cuenta no tiene administradores.</p>}
      <ul className="space-y-2">
        {admins.data?.map((a) => (
          <li key={a.userId} className="flex flex-wrap items-center justify-between gap-3 rounded-xl bg-white p-3 ring-1 ring-slate-200">
            <div className="min-w-0">
              <p className="truncate font-semibold text-slate-800">{a.email}</p>
              <p className="flex flex-wrap items-center gap-1.5 text-xs text-slate-500">
                <span>{a.tenantName}</span>
                {a.isGroupAdmin && <span className="rounded-full bg-violet-100 px-2 py-0.5 font-semibold text-violet-700">Admin del grupo</span>}
                {a.isLockedOut && (
                  <span className="rounded-full bg-red-100 px-2 py-0.5 font-semibold text-red-700">
                    Bloqueado{a.lockedUntilUtc ? ` hasta ${new Date(a.lockedUntilUtc).toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit' })}` : ''}
                  </span>
                )}
                {!a.isLockedOut && a.failedAttempts > 0 && <span className="rounded-full bg-amber-100 px-2 py-0.5 font-semibold text-amber-800">{a.failedAttempts} intentos fallidos</span>}
                {a.mustChangePassword && <span className="rounded-full bg-sky-100 px-2 py-0.5 font-semibold text-sky-700">Contraseña temporal</span>}
                {!a.isActive && <span className="rounded-full bg-slate-200 px-2 py-0.5 font-semibold text-slate-600">Inactivo</span>}
              </p>
            </div>
            <div className="flex gap-2">
              {(a.isLockedOut || a.failedAttempts > 0) && (
                <Button variant="secondary" className="min-h-9 px-3 text-xs" loading={unlock.isPending && unlock.variables?.userId === a.userId} onClick={() => void doUnlock(a)}>
                  <Unlock className="size-3.5" aria-hidden="true" />
                  Desbloquear
                </Button>
              )}
              <Button variant="secondary" className="min-h-9 px-3 text-xs" onClick={() => setConfirming(a)}>
                <KeyRound className="size-3.5" aria-hidden="true" />
                Contraseña temporal
              </Button>
            </div>
          </li>
        ))}
      </ul>

      <Modal open={confirming !== null} title="Asignar contraseña temporal" onClose={() => setConfirming(null)}>
        {confirming && (
          <div className="space-y-4">
            <p className="text-sm text-slate-600">
              Se reemplaza la contraseña de <strong>{confirming.email}</strong>, se desbloquea la cuenta y se cierran sus sesiones abiertas. Deberá crear una nueva
              al entrar.
            </p>
            <div className="flex justify-end gap-2">
              <Button variant="secondary" onClick={() => setConfirming(null)}>
                Cancelar
              </Button>
              <Button loading={reset.isPending} onClick={() => void doReset(confirming)}>
                Asignar
              </Button>
            </div>
          </div>
        )}
      </Modal>
    </div>
  )
}

function RecordPaymentForm({
  currency,
  suggested,
  loading,
  onCancel,
  onSubmit,
}: {
  currency: string
  suggested: number
  loading: boolean
  onCancel: () => void
  onSubmit: (input: { amount: number; paidOn: string; method: PaymentMethod; reference: string | null; notes: string | null }) => Promise<void>
}) {
  const [amount, setAmount] = useState(suggested > 0 ? String(suggested) : '')
  const [paidOn, setPaidOn] = useState(toIsoDate(new Date()))
  const [method, setMethod] = useState<PaymentMethod>('Transfer')
  const [reference, setReference] = useState('')
  const [notes, setNotes] = useState('')
  const [error, setError] = useState<string | null>(null)
  const numeric = Number(amount)
  const valid = amount !== '' && Number.isFinite(numeric) && numeric > 0 && Math.round(numeric * 100) === numeric * 100

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await onSubmit({ amount: numeric, paidOn, method, reference: reference.trim() || null, notes: notes.trim() || null })
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo registrar el pago.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="animate-fade-up space-y-4 rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200" noValidate>
      <div className="grid gap-4 sm:grid-cols-3">
        <MoneyField label="Monto recibido" currency={currency} required value={amount} onChange={(e) => setAmount(e.target.value)} />
        <Field label="Fecha del pago" type="date" required value={paidOn} max={toIsoDate(new Date())} onChange={(e) => setPaidOn(e.target.value)} />
        <SelectField label="Forma de pago" value={method} onChange={(e) => setMethod(e.target.value as PaymentMethod)}>
          {methods.map((m) => (
            <option key={m} value={m}>
              {paymentMethodLabels[m]}
            </option>
          ))}
        </SelectField>
      </div>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Referencia (opcional)" maxLength={100} value={reference} onChange={(e) => setReference(e.target.value)} placeholder="Folio SPEI, número de recibo…" />
        <Field label="Concepto / notas (opcional)" maxLength={300} value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Ej. Venta del sistema, mensualidad de enero" />
      </div>
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onCancel}>
          Cancelar
        </Button>
        <Button type="submit" loading={loading} disabled={!valid || !paidOn}>
          Guardar pago
        </Button>
      </div>
    </form>
  )
}

function VoidPaymentDialog({ payment, currency, onClose }: { payment: Payment | null; currency: string; onClose: () => void }) {
  const voidPayment = useVoidPayment()
  const toast = useToast()
  const [reason, setReason] = useState('')
  const [error, setError] = useState<string | null>(null)

  function close() {
    setReason('')
    setError(null)
    onClose()
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!payment) return
    setError(null)
    try {
      await voidPayment.mutateAsync({ paymentId: payment.id, reason: reason.trim() })
      toast('success', 'Pago anulado. Queda en el historial con su motivo.')
      close()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo anular el pago.')
    }
  }

  return (
    <Modal open={payment !== null} title="Anular pago" onClose={close}>
      {payment && (
        <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
          <p className="text-sm text-slate-600">
            El pago de <strong>{formatMoney(payment.amount, currency)}</strong> del {formatDate(payment.paidOn)} dejará de contar en el saldo. No se borra: queda
            en el historial con el motivo.
          </p>
          <Field label="Motivo" required maxLength={300} value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Ej. Se capturó dos veces" autoFocus />
          {error && (
            <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
              {error}
            </p>
          )}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={close}>
              Cancelar
            </Button>
            <Button type="submit" variant="danger" loading={voidPayment.isPending} disabled={!reason.trim()}>
              Anular pago
            </Button>
          </div>
        </form>
      )}
    </Modal>
  )
}

/* ───────────── Suscripción (vigencia) ───────────── */

const subscriptionLook: Record<SubscriptionState, { label: string; chip: string }> = {
  Unlimited: { label: 'Sin vencimiento', chip: 'bg-slate-100 text-slate-600' },
  Active: { label: 'Vigente', chip: 'bg-emerald-100 text-emerald-700' },
  Grace: { label: 'Vencida · en tolerancia', chip: 'bg-amber-100 text-amber-800' },
  Expired: { label: 'Vencida · bloqueada', chip: 'bg-red-100 text-red-700' },
}

/** Etiqueta con la situación de la suscripción y los días que faltan. */
export function SubscriptionChip({ tenant }: { tenant: TenantRow }) {
  const look = subscriptionLook[tenant.subscriptionState]
  const days = tenant.subscriptionDaysLeft
  const detail =
    tenant.subscriptionEndsOn === null
      ? ''
      : tenant.subscriptionState === 'Active'
        ? ` · vence ${formatDate(tenant.subscriptionEndsOn, { day: 'numeric', month: 'short', year: 'numeric' })}${days !== null && days <= 7 ? ` (${days === 0 ? 'hoy' : `en ${days} d`})` : ''}`
        : ` · desde ${formatDate(tenant.subscriptionEndsOn, { day: 'numeric', month: 'short' })}`
  return (
    <span className={clsx('inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 text-xs font-semibold', look.chip)}>
      <CalendarClock className="size-3" aria-hidden="true" />
      {look.label}
      {detail}
    </span>
  )
}

const renewals = [
  { months: 1, label: '1 mes', hint: 'Mensual' },
  { months: 3, label: '3 meses', hint: 'Trimestral' },
  { months: 6, label: '6 meses', hint: 'Semestral' },
  { months: 12, label: '12 meses', hint: 'Anual' },
]

export function SubscriptionModal({ tenant, onClose }: { tenant: TenantRow | null; onClose: () => void }) {
  return (
    <Modal open={tenant !== null} title={tenant ? `Suscripción de ${tenant.name}` : 'Suscripción'} onClose={onClose}>
      {tenant && <SubscriptionForm key={tenant.id} tenant={tenant} onClose={onClose} />}
    </Modal>
  )
}

function SubscriptionForm({ tenant, onClose }: { tenant: TenantRow; onClose: () => void }) {
  const setSubscription = useSetSubscription()
  const toast = useToast()
  const [mode, setMode] = useState<'renew' | 'date' | 'none'>('renew')
  const [months, setMonths] = useState(1)
  const [endsOn, setEndsOn] = useState(tenant.subscriptionEndsOn ?? toIsoDate(new Date()))
  const [notes, setNotes] = useState('')
  const [error, setError] = useState<string | null>(null)

  // Vista previa de la nueva fecha para renovar (suma a la vigencia si sigue vigente; si no, cuenta desde hoy).
  const preview = (() => {
    const today = new Date()
    today.setHours(12, 0, 0, 0)
    const base = tenant.subscriptionEndsOn && new Date(`${tenant.subscriptionEndsOn}T12:00:00`) >= today ? new Date(`${tenant.subscriptionEndsOn}T12:00:00`) : new Date(today.getTime() - 86_400_000)
    const next = new Date(base)
    next.setMonth(next.getMonth() + months)
    return toIsoDate(next)
  })()

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await setSubscription.mutateAsync({
        id: tenant.id,
        months: mode === 'renew' ? months : undefined,
        endsOn: mode === 'date' ? endsOn : null,
        notes: notes.trim() || null,
      })
      toast('success', mode === 'none' ? `${tenant.name} ya no tiene vencimiento.` : `Suscripción de ${tenant.name} actualizada. Ya puede entrar.`)
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo actualizar la suscripción.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-5" noValidate>
      <p className="text-sm text-slate-600">
        Estado actual: <SubscriptionChip tenant={tenant} />
      </p>

      <div className="grid grid-cols-3 gap-2" role="radiogroup" aria-label="Qué hacer con la suscripción">
        {[
          { value: 'renew' as const, label: 'Renovar', hint: 'Suma meses' },
          { value: 'date' as const, label: 'Fecha exacta', hint: 'Elegir el día' },
          { value: 'none' as const, label: 'Sin vencimiento', hint: 'Quitar límite' },
        ].map((option) => (
          <button
            key={option.value}
            type="button"
            role="radio"
            aria-checked={mode === option.value}
            onClick={() => setMode(option.value)}
            className={clsx(
              'rounded-xl p-3 text-left ring-1 transition-all',
              mode === option.value ? 'bg-accent-50 ring-2 ring-accent-500' : 'bg-white ring-slate-200 hover:ring-slate-300',
            )}
          >
            <span className="block text-sm font-semibold text-slate-800">{option.label}</span>
            <span className="text-xs text-slate-500">{option.hint}</span>
          </button>
        ))}
      </div>

      {mode === 'renew' && (
        <div className="space-y-3">
          <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
            {renewals.map((r) => (
              <button
                key={r.months}
                type="button"
                onClick={() => setMonths(r.months)}
                className={clsx(
                  'rounded-xl px-3 py-2 text-center text-sm font-semibold ring-1 transition-colors',
                  months === r.months ? 'bg-brand-900 text-white ring-brand-900' : 'bg-white text-slate-700 ring-slate-200 hover:bg-slate-50',
                )}
              >
                {r.label}
                <span className={clsx('block text-[11px] font-normal', months === r.months ? 'text-white/70' : 'text-slate-500')}>{r.hint}</span>
              </button>
            ))}
          </div>
          <p className="text-sm text-slate-600">
            Vigente hasta el <strong className="text-slate-900">{formatDate(preview, { day: 'numeric', month: 'long', year: 'numeric' })}</strong>.
          </p>
        </div>
      )}

      {mode === 'date' && <Field label="Vigente hasta (inclusive)" type="date" required value={endsOn} onChange={(e) => setEndsOn(e.target.value)} />}

      {mode === 'none' && <p className="rounded-xl bg-slate-50 p-3 text-sm text-slate-600">La empresa podrá usar el sistema sin fecha de vencimiento hasta que le pongas una.</p>}

      <Field label="Nota (opcional)" maxLength={300} value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Ej. Pago por transferencia, folio 1234" />

      <p className="text-xs text-slate-500">
        Al vencer hay {3} días de tolerancia; después, nadie de la empresa puede iniciar sesión hasta que renueves aquí. Los datos se conservan. El cambio queda
        en la bitácora de la plataforma.
      </p>

      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={setSubscription.isPending} disabled={mode === 'date' && !endsOn}>
          {mode === 'renew' ? 'Renovar y activar' : 'Guardar'}
        </Button>
      </div>
    </form>
  )
}

/* ───────────── Grupo: límite de empresas ───────────── */

export function CompanyLimitModal({ tenant, onClose }: { tenant: TenantRow | null; onClose: () => void }) {
  return (
    <Modal open={tenant !== null} title={tenant ? `Empresas de ${tenant.name}` : 'Empresas'} onClose={onClose}>
      {tenant && <CompanyLimitForm key={tenant.id} tenant={tenant} onClose={onClose} />}
    </Modal>
  )
}

function CompanyLimitForm({ tenant, onClose }: { tenant: TenantRow; onClose: () => void }) {
  const setLimit = useSetCompanyLimit()
  const toast = useToast()
  const [unlimited, setUnlimited] = useState(tenant.maxCompanies == null)
  const [limit, setLimitValue] = useState(String(tenant.maxCompanies ?? Math.max(10, tenant.companies ?? 0)))
  const [error, setError] = useState<string | null>(null)
  const numeric = Number(limit)
  const valid = unlimited || (Number.isInteger(numeric) && numeric >= 1 && numeric <= 10_000)
  const used = tenant.companies ?? 0

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await setLimit.mutateAsync({ id: tenant.id, maxCompanies: unlimited ? null : numeric })
      toast('success', unlimited ? `${tenant.name} puede dar de alta empresas sin límite.` : `Límite de ${tenant.name}: ${numeric} empresas.`)
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo cambiar el límite.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
      <p className="text-sm text-slate-600">
        El grupo tiene <strong>{used}</strong> {used === 1 ? 'empresa' : 'empresas'} ({tenant.billableCompanies ?? 0} activas, que son las que se cobran en cada corte).
      </p>
      <label className="flex items-center gap-2 text-sm font-medium text-slate-700">
        <input type="checkbox" checked={unlimited} onChange={(e) => setUnlimited(e.target.checked)} className="size-4 accent-accent-600" />
        Sin límite de empresas
      </label>
      {!unlimited && (
        <Field label="Máximo de empresas" type="number" min={1} max={10000} step={1} value={limit} onChange={(e) => setLimitValue(e.target.value)} />
      )}
      {!unlimited && valid && used > numeric && (
        <p className="text-xs text-amber-700">Ya tiene más empresas que el nuevo límite: ninguna se elimina, solo no podrá dar de alta más.</p>
      )}
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={setLimit.isPending} disabled={!valid}>
          Guardar
        </Button>
      </div>
    </form>
  )
}

/* ───────────── Plan (límite de empleados) ───────────── */

const planPresets = [10, 25, 50, 100, 250, 500]

export function PlanModal({ tenant, onClose }: { tenant: TenantRow | null; onClose: () => void }) {
  return (
    <Modal open={tenant !== null} title={tenant ? `Plan de ${tenant.name}` : 'Plan'} onClose={onClose}>
      {tenant && <PlanForm key={tenant.id} tenant={tenant} onClose={onClose} />}
    </Modal>
  )
}

function PlanForm({ tenant, onClose }: { tenant: TenantRow; onClose: () => void }) {
  const setPlan = useSetPlan()
  const toast = useToast()
  const [unlimited, setUnlimited] = useState(tenant.employeeLimit === null)
  const [limit, setLimit] = useState(String(tenant.employeeLimit ?? Math.max(10, tenant.activeEmployees)))
  const [error, setError] = useState<string | null>(null)
  const numeric = Number(limit)
  const valid = unlimited || (Number.isInteger(numeric) && numeric >= 1 && numeric <= 100_000)
  const usage = !unlimited && valid ? Math.min(1, tenant.activeEmployees / numeric) : 0

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await setPlan.mutateAsync({ id: tenant.id, employeeLimit: unlimited ? null : numeric })
      toast('success', unlimited ? `${tenant.name} ahora no tiene límite de empleados.` : `Plan de ${tenant.name} actualizado: ${numeric} empleados.`)
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo cambiar el plan.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-5" noValidate>
      <div className="grid grid-cols-2 gap-2" role="radiogroup" aria-label="Tipo de plan">
        {[
          { value: false, label: 'Con límite', hint: 'Máximo de empleados activos', icon: Gauge },
          { value: true, label: 'Sin límite', hint: 'Altas ilimitadas', icon: InfinityIcon },
        ].map((option) => (
          <button
            key={option.label}
            type="button"
            role="radio"
            aria-checked={unlimited === option.value}
            onClick={() => setUnlimited(option.value)}
            className={clsx(
              'flex items-start gap-3 rounded-xl p-3 text-left ring-1 transition-all',
              unlimited === option.value ? 'bg-accent-50 ring-2 ring-accent-500' : 'bg-white ring-slate-200 hover:ring-slate-300',
            )}
          >
            <option.icon className="mt-0.5 size-5 text-accent-700" aria-hidden="true" />
            <span>
              <span className="block font-semibold text-slate-800">{option.label}</span>
              <span className="text-xs text-slate-500">{option.hint}</span>
            </span>
          </button>
        ))}
      </div>

      {!unlimited && (
        <div className="space-y-3">
          <Field label="Empleados activos permitidos" type="number" min={1} max={100000} step={1} value={limit} onChange={(e) => setLimit(e.target.value)} />
          <div className="flex flex-wrap gap-2">
            {planPresets.map((p) => (
              <button
                key={p}
                type="button"
                onClick={() => setLimit(String(p))}
                className={clsx(
                  'rounded-full px-3 py-1 text-xs font-semibold transition-colors',
                  numeric === p ? 'bg-brand-900 text-white' : 'bg-slate-100 text-slate-600 hover:bg-slate-200',
                )}
              >
                {p}
              </button>
            ))}
          </div>
          <div>
            <div className="mb-1 flex justify-between text-xs text-slate-500">
              <span>Uso actual</span>
              <span className="tabular-nums">
                {tenant.activeEmployees} de {valid ? numeric : '—'}
              </span>
            </div>
            <div className="h-2.5 overflow-hidden rounded-full bg-slate-100">
              <div
                className={clsx('h-full rounded-full transition-[width] duration-500', usage >= 1 ? 'bg-red-500' : usage >= 0.9 ? 'bg-amber-500' : 'bg-gradient-to-r from-accent-400 to-violet-glow')}
                style={{ width: `${usage * 100}%` }}
              />
            </div>
            {valid && tenant.activeEmployees > numeric && (
              <p className="mt-2 text-xs text-amber-700">Tiene más activos que el nuevo límite: nadie se da de baja, solo no podrá sumar más hasta bajar de {numeric}.</p>
            )}
          </div>
        </div>
      )}

      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={setPlan.isPending} disabled={!valid}>
          Guardar plan
        </Button>
      </div>
    </form>
  )
}
