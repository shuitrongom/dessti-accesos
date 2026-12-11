import clsx from 'clsx'
import { Activity, Building2, CalendarClock, Clock, Gauge, History, Network, KeyRound, PauseCircle, Pencil, PlayCircle, Plus, Receipt, Search, Users, Wallet, Wand2 } from 'lucide-react'
import { AdminsModal, BalanceChip, CompanyLimitModal, PaymentsModal, PlanModal, SubscriptionChip, SubscriptionModal } from '../components/TenantCommerce'
import { StatusDot } from '../components/TechHero'
import { tenantHealth, tenantHealthLook } from '../lib/platform'
import { useMemo, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import {
  useBillingHistory,
  useChangeBilling,
  useCreateTenant,
  usePlatformActivity,
  usePlatformOverview,
  useRenameTenant,
  useSetTenantActive,
  useTenants,
} from '../api/queries'
import type { BillingCycle, TenantRow } from '../api/types'
import {
  Button,
  Card,
  ChoiceCards,
  ConfirmDialog,
  EmptyState,
  ErrorState,
  Field,
  Modal,
  MoneyField,
  PageHeader,
  SelectField,
  Skeleton,
  useToast,
} from '../components/ui'
import {
  billingCycleHints,
  billingCycleLabels,
  billingCycles,
  commonTimeZones,
  formatDate,
  formatMoney,
  formatRelative,
  toIsoDate,
} from '../lib/format'

type TenantFilter = 'all' | 'active' | 'idle' | 'suspended'

const tenantFilters: { value: TenantFilter; label: string }[] = [
  { value: 'all', label: 'Todas' },
  { value: 'active', label: 'Activas' },
  { value: 'idle', label: 'Sin actividad' },
  { value: 'suspended', label: 'Suspendidas' },
]

function tenantInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  return ((parts[0]?.[0] ?? '?') + (parts[1]?.[0] ?? '')).toUpperCase()
}

const cycleMonths: Record<BillingCycle, number | null> = { Monthly: 1, Quarterly: 3, Semiannual: 6, Annual: 12, Lifetime: null }

const cycleOptions = billingCycles.map((value) => ({ value, label: billingCycleLabels[value], hint: billingCycleHints[value] }))

/** Equivalente por mes del esquema, redondeado como lo hace el servidor. */
function monthlyEquivalent(cycle: BillingCycle, amount: number): number {
  const months = cycleMonths[cycle]
  return months ? Math.round((amount / months) * 100) / 100 : 0
}

function fieldError(error: ApiError | null, name: string): string | undefined {
  const entry = Object.entries(error?.fieldErrors ?? {}).find(([key]) => key.toLowerCase() === name.toLowerCase())
  return entry?.[1][0]
}

function generatePassword(): string {
  const lower = 'abcdefghijkmnpqrstuvwxyz'
  const upper = 'ABCDEFGHJKLMNPQRSTUVWXYZ'
  const digits = '23456789'
  const symbols = '!@#$%^&*-_=+?'
  const all = lower + upper + digits + symbols
  const pick = (set: string, random: number) => set.charAt(random % set.length)
  const bytes = crypto.getRandomValues(new Uint32Array(18))
  const chars = [pick(lower, bytes[0] ?? 0), pick(upper, bytes[1] ?? 0), pick(digits, bytes[2] ?? 0), pick(symbols, bytes[3] ?? 0)]
  for (let i = 4; i < bytes.length; i++) chars.push(pick(all, bytes[i] ?? 0))
  // Mezcla Fisher-Yates con aleatoriedad criptográfica.
  const shuffle = crypto.getRandomValues(new Uint32Array(chars.length))
  for (let i = chars.length - 1; i > 0; i--) {
    const j = (shuffle[i] ?? 0) % (i + 1)
      ;[chars[i], chars[j]] = [chars[j] as string, chars[i] as string]
  }
  return chars.join('')
}

export function TenantsPage() {
  const tenants = useTenants()
  const overview = usePlatformOverview()
  const currency = overview.data?.currency ?? 'MXN'
  const toast = useToast()
  const setActive = useSetTenantActive()

  const [creating, setCreating] = useState(false)
  const [billingFor, setBillingFor] = useState<TenantRow | null>(null)
  const [toggleFor, setToggleFor] = useState<TenantRow | null>(null)
  const [renaming, setRenaming] = useState<TenantRow | null>(null)
  const [paymentsFor, setPaymentsFor] = useState<TenantRow | null>(null)
  const [planFor, setPlanFor] = useState<TenantRow | null>(null)
  const [subscriptionFor, setSubscriptionFor] = useState<TenantRow | null>(null)
  const [companyLimitFor, setCompanyLimitFor] = useState<TenantRow | null>(null)
  const [adminsFor, setAdminsFor] = useState<TenantRow | null>(null)
  const activity = usePlatformActivity()
  const [query, setQuery] = useState('')
  const [filter, setFilter] = useState<TenantFilter>('all')

  const usageById = useMemo(() => new Map((activity.data?.tenants ?? []).map((t) => [t.tenantId, t])), [activity.data])
  const visibleTenants = useMemo(() => {
    const text = query.trim().toLowerCase()
    return (tenants.data ?? []).filter((t) => {
      if (text && !t.name.toLowerCase().includes(text) && !(t.adminEmail ?? '').toLowerCase().includes(text)) return false
      if (filter === 'active') return t.isActive
      if (filter === 'suspended') return !t.isActive
      if (filter === 'idle') {
        const health = tenantHealth({ isActive: t.isActive, lastEventUtc: usageById.get(t.id)?.lastEventUtc ?? null })
        return health === 'idle' || health === 'new'
      }
      return true
    })
  }, [tenants.data, query, filter, usageById])

  async function confirmToggle() {
    if (!toggleFor) return
    try {
      await setActive.mutateAsync({ id: toggleFor.id, active: !toggleFor.isActive })
      toast('success', toggleFor.isActive ? `${toggleFor.name} fue suspendida.` : `${toggleFor.name} fue reactivada.`)
      setToggleFor(null)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo actualizar la empresa.')
    }
  }

  return (
    <>
      <PageHeader
        title="Empresas"
        description="Da de alta empresas, define cómo se les cobra y controla su acceso."
        actions={
          <Button onClick={() => setCreating(true)}>
            <Plus className="size-4" aria-hidden="true" />
            Nueva empresa
          </Button>
        }
      />

      {tenants.isPending && (
        <div className="space-y-3">
          <Skeleton className="h-24 w-full" />
          <Skeleton className="h-24 w-full" />
        </div>
      )}
      {tenants.isError && (
        <Card>
          <ErrorState message="No se pudo cargar la lista de empresas." onRetry={() => void tenants.refetch()} />
        </Card>
      )}
      {tenants.data && tenants.data.length === 0 && (
        <Card>
          <EmptyState
            title="Aún no hay empresas"
            description="Crea la primera empresa para entregarle su acceso de administrador."
            action={<Button onClick={() => setCreating(true)}>Nueva empresa</Button>}
          />
        </Card>
      )}

      {tenants.data && tenants.data.length > 0 && (
        <div className="mb-5 flex flex-wrap items-center gap-3">
          <label className="relative min-w-60 flex-1">
            <span className="sr-only">Buscar empresa</span>
            <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-slate-400" aria-hidden="true" />
            <input
              type="search"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="Buscar por nombre o correo del administrador"
              className="h-10 w-full rounded-xl border border-slate-300 bg-white pl-9 pr-3 text-sm text-slate-900 placeholder:text-slate-400 focus:border-accent-500 focus:outline-none focus:ring-4 focus:ring-accent-500/15"
            />
          </label>
          <div role="radiogroup" aria-label="Filtrar empresas" className="flex flex-wrap gap-2">
            {tenantFilters.map((f) => (
              <button
                key={f.value}
                type="button"
                role="radio"
                aria-checked={filter === f.value}
                onClick={() => setFilter(f.value)}
                className={clsx(
                  'rounded-full px-3 py-1.5 text-xs font-semibold transition-all',
                  filter === f.value ? 'bg-brand-900 text-white shadow' : 'bg-slate-100 text-slate-600 hover:bg-slate-200',
                )}
              >
                {f.label}
              </button>
            ))}
          </div>
        </div>
      )}

      {tenants.data && tenants.data.length > 0 && visibleTenants.length === 0 && (
        <Card>
          <EmptyState title="Sin coincidencias" description="Ninguna empresa coincide con la búsqueda o el filtro." />
        </Card>
      )}

      <ul className="grid gap-4 xl:grid-cols-2">
        {visibleTenants.map((tenant, index) => {
          const usage = usageById.get(tenant.id)
          const health = tenantHealthLook[tenantHealth({ isActive: tenant.isActive, lastEventUtc: usage?.lastEventUtc ?? null })]
          return (
            <li key={tenant.id} className="animate-fade-up" style={{ animationDelay: `${Math.min(index, 10) * 50}ms` }}>
              <Card className={clsx('h-full p-5 transition-all duration-300 hover:-translate-y-0.5 hover:shadow-lift', !tenant.isActive && 'opacity-80')}>
                <div className="flex items-start gap-4">
                  <span
                    className={clsx(
                      'grid size-12 shrink-0 place-items-center rounded-2xl text-base font-extrabold text-white shadow-lg',
                      tenant.isActive ? 'bg-gradient-to-br from-accent-500 to-violet-glow' : 'bg-gradient-to-br from-slate-400 to-slate-500',
                    )}
                    aria-hidden="true"
                  >
                    {tenantInitials(tenant.name)}
                  </span>
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <h2 className="truncate text-lg font-bold text-brand-900">{tenant.name}</h2>
                      <span className={clsx('inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold', health.chip)}>
                        <StatusDot tone={health.dot} className="size-2" />
                        {health.label}
                      </span>
                    </div>
                    <p className="mt-0.5 truncate text-sm text-slate-500">{tenant.adminEmail ?? 'Sin administrador'}</p>
                    <div className="mt-2 flex flex-wrap items-center gap-2">
                      {tenant.isGroup && (
                        <span className="inline-flex items-center gap-1 rounded-full bg-violet-100 px-2.5 py-0.5 text-xs font-semibold text-violet-800">
                          <Building2 className="size-3" aria-hidden="true" />
                          Grupo · {tenant.companies ?? 0}
                          {tenant.maxCompanies != null ? ` de ${tenant.maxCompanies}` : ''} {tenant.companies === 1 ? 'empresa' : 'empresas'}
                        </span>
                      )}
                      <BalanceChip balance={tenant.balance} currency={currency} />
                      <SubscriptionChip tenant={tenant} />
                      <span className="inline-flex items-center gap-1 rounded-full bg-slate-100 px-2.5 py-0.5 text-xs font-semibold text-slate-600">
                        <Gauge className="size-3" aria-hidden="true" />
                        {tenant.employeeLimit === null ? 'Sin límite' : `${tenant.activeEmployees}/${tenant.employeeLimit} empleados`}
                      </span>
                    </div>
                  </div>

                  <div className="shrink-0 text-right">
                    <p className="text-2xl font-extrabold tabular-nums text-brand-900">
                      {formatMoney(tenant.isGroup ? (tenant.periodAmount ?? 0) : tenant.billingAmount, currency)}
                    </p>
                    {tenant.isGroup && (
                      <p className="text-xs font-medium text-violet-700">
                        {tenant.billableCompanies ?? 0} × {formatMoney(tenant.billingAmount, currency)} por empresa
                      </p>
                    )}
                    <p className="text-xs text-slate-500">
                      {billingCycleLabels[tenant.billingCycle]}
                      {tenant.billingCycle !== 'Lifetime' && tenant.billingCycle !== 'Monthly' && (
                        <> · {formatMoney(tenant.monthlyEquivalent, currency)}/mes</>
                      )}
                    </p>
                  </div>
                </div>

                <dl className="mt-4 grid grid-cols-2 gap-2 sm:grid-cols-4">
                  {[
                    { label: 'Empleados', value: tenant.activeEmployees, icon: Users },
                    { label: 'Con acceso', value: usage?.usersWithAccess ?? '—', icon: KeyRound },
                    { label: 'Registros 7 d', value: usage?.events7Days ?? '—', icon: Activity },
                    { label: 'Último registro', value: usage ? formatRelative(usage.lastEventUtc) : '—', icon: Clock },
                  ].map(({ label, value, icon: Icon }) => (
                    <div key={label} className="rounded-xl bg-slate-50 px-3 py-2 ring-1 ring-slate-200/70">
                      <dt className="flex items-center gap-1 text-[11px] text-slate-500">
                        <Icon className="size-3" aria-hidden="true" />
                        {label}
                      </dt>
                      <dd className="truncate text-sm font-bold tabular-nums text-slate-800">{value}</dd>
                    </div>
                  ))}
                </dl>

                <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-slate-100 pt-4">
                  <p className="text-sm text-slate-500">
                    {tenant.billingCycle === 'Lifetime'
                      ? `Pago único desde ${formatDate(tenant.billingStartDate)}`
                      : tenant.nextChargeDate
                        ? `Próximo cobro: ${formatDate(tenant.nextChargeDate, { day: 'numeric', month: 'long', year: 'numeric' })}`
                        : 'Sin cobros programados'}
                  </p>
                  <div className="flex flex-wrap gap-2">
                    <Button variant="ghost" onClick={() => setRenaming(tenant)} aria-label={`Cambiar nombre de ${tenant.name}`}>
                      <Pencil className="size-4" aria-hidden="true" />
                      Nombre
                    </Button>
                    <Button variant="secondary" onClick={() => setBillingFor(tenant)}>
                      <Wallet className="size-4" aria-hidden="true" />
                      Cobro
                    </Button>
                    <Button variant="secondary" onClick={() => setPaymentsFor(tenant)}>
                      <Receipt className="size-4" aria-hidden="true" />
                      Pagos
                    </Button>
                    <Button variant="secondary" onClick={() => setSubscriptionFor(tenant)}>
                      <CalendarClock className="size-4" aria-hidden="true" />
                      Suscripción
                    </Button>
                    {tenant.isGroup && (
                      <Button variant="secondary" onClick={() => setCompanyLimitFor(tenant)}>
                        <Building2 className="size-4" aria-hidden="true" />
                        Empresas
                      </Button>
                    )}
                    <Button variant="secondary" onClick={() => setPlanFor(tenant)}>
                      <Gauge className="size-4" aria-hidden="true" />
                      Plan
                    </Button>
                    <Button variant="secondary" onClick={() => setAdminsFor(tenant)}>
                      <KeyRound className="size-4" aria-hidden="true" />
                      Accesos
                    </Button>
                    <Button variant={tenant.isActive ? 'ghost' : 'secondary'} onClick={() => setToggleFor(tenant)}>
                      {tenant.isActive ? <PauseCircle className="size-4" aria-hidden="true" /> : <PlayCircle className="size-4" aria-hidden="true" />}
                      {tenant.isActive ? 'Suspender' : 'Reactivar'}
                    </Button>
                  </div>
                </div>
              </Card>
            </li>
          )
        })}
      </ul>

      <CreateTenantModal open={creating} onClose={() => setCreating(false)} currency={currency} />
      <BillingModal tenant={billingFor} onClose={() => setBillingFor(null)} currency={currency} />
      <PaymentsModal tenant={paymentsFor} currency={currency} onClose={() => setPaymentsFor(null)} />
      <PlanModal tenant={planFor} onClose={() => setPlanFor(null)} />
      <SubscriptionModal tenant={subscriptionFor} onClose={() => setSubscriptionFor(null)} />
      <CompanyLimitModal tenant={companyLimitFor} onClose={() => setCompanyLimitFor(null)} />
      <AdminsModal tenant={adminsFor} onClose={() => setAdminsFor(null)} />
      <Modal open={renaming !== null} title="Cambiar nombre de la empresa" onClose={() => setRenaming(null)}>
        {renaming && <RenameTenantForm key={renaming.id} tenant={renaming} onClose={() => setRenaming(null)} />}
      </Modal>

      <ConfirmDialog
        open={toggleFor !== null}
        title={toggleFor?.isActive ? 'Suspender empresa' : 'Reactivar empresa'}
        danger={toggleFor?.isActive ?? false}
        loading={setActive.isPending}
        confirmLabel={toggleFor?.isActive ? 'Suspender' : 'Reactivar'}
        onClose={() => setToggleFor(null)}
        onConfirm={() => void confirmToggle()}
        message={
          toggleFor?.isActive ? (
            <p>
              <strong>{toggleFor.name}</strong> y todos sus usuarios dejarán de poder iniciar sesión y se cerrarán sus sesiones abiertas. Sus datos se
              conservan y puedes reactivarla cuando quieras.
            </p>
          ) : (
            <p>
              Los usuarios de <strong>{toggleFor?.name}</strong> podrán iniciar sesión de nuevo.
            </p>
          )
        }
      />
    </>
  )
}

/* ───────────── Alta de empresa ───────────── */

function CreateTenantModal({ open, onClose, currency }: { open: boolean; onClose: () => void; currency: string }) {
  const create = useCreateTenant()
  const toast = useToast()
  const [form, setForm] = useState({
    name: '',
    timeZoneId: 'America/Mexico_City',
    cycle: 'Monthly' as BillingCycle,
    amount: '',
    startDate: toIsoDate(new Date()),
    adminEmail: '',
    adminPassword: '',
  })
  const [isGroup, setIsGroup] = useState(false)
  const [maxCompanies, setMaxCompanies] = useState('')
  const [error, setError] = useState<ApiError | null>(null)
  const [createdPassword, setCreatedPassword] = useState<{ email: string; password: string } | null>(null)

  const set = (key: keyof typeof form) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [key]: event.target.value }))

  const amount = Number(form.amount)
  const amountValid = form.amount !== '' && Number.isFinite(amount) && amount >= 0
  const lifetime = form.cycle === 'Lifetime'

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await create.mutateAsync({
        name: form.name.trim(),
        timeZoneId: form.timeZoneId,
        billingCycle: form.cycle,
        billingAmount: amount,
        billingStartDate: form.startDate || null,
        adminEmail: form.adminEmail.trim(),
        adminPassword: form.adminPassword,
        isGroup,
        maxCompanies: isGroup && maxCompanies.trim() ? Number(maxCompanies) : null,
      })
      toast('success', isGroup ? `Grupo «${form.name.trim()}» creado. Su administrador ya puede dar de alta sus empresas.` : `Empresa «${form.name.trim()}» creada.`)
      setCreatedPassword({ email: form.adminEmail.trim(), password: form.adminPassword })
      setForm((current) => ({ ...current, name: '', amount: '', adminEmail: '', adminPassword: '' }))
    } catch (err) {
      setError(err instanceof ApiError ? err : null)
      if (!(err instanceof ApiError)) toast('error', 'No se pudo crear la empresa.')
    }
  }

  function close() {
    setCreatedPassword(null)
    setError(null)
    onClose()
  }

  return (
    <Modal open={open} title={createdPassword ? 'Empresa creada' : 'Nueva empresa'} onClose={close}>
      {createdPassword ? (
        <div className="space-y-4">
          <p className="text-sm text-slate-600">Entrega estos datos al administrador de la empresa. La contraseña no se vuelve a mostrar.</p>
          <dl className="space-y-2 rounded-xl bg-slate-50 p-4 text-sm">
            <div className="flex justify-between gap-4">
              <dt className="text-slate-500">Correo</dt>
              <dd className="font-medium">{createdPassword.email}</dd>
            </div>
            <div className="flex justify-between gap-4">
              <dt className="text-slate-500">Contraseña</dt>
              <dd className="font-mono font-medium">{createdPassword.password}</dd>
            </div>
          </dl>
          <div className="flex justify-end">
            <Button onClick={close}>Listo</Button>
          </div>
        </div>
      ) : (
        <form onSubmit={(event) => void submit(event)} className="space-y-5" noValidate>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Nombre de la empresa" required className="sm:col-span-2" value={form.name} onChange={set('name')} error={fieldError(error, 'Name')} />
            <SelectField label="Zona horaria" className="sm:col-span-2" value={form.timeZoneId} onChange={set('timeZoneId')} error={fieldError(error, 'TimeZoneId')}>
              {commonTimeZones.map((zone) => (
                <option key={zone.id} value={zone.id}>
                  {zone.label}
                </option>
              ))}
            </SelectField>
          </div>

          <label
            className={clsx(
              'flex cursor-pointer items-start gap-3 rounded-xl px-3 py-3 ring-1 transition-colors',
              isGroup ? 'bg-violet-50 ring-violet-300' : 'bg-white ring-slate-200 hover:bg-slate-50',
            )}
          >
            <input type="checkbox" checked={isGroup} onChange={(e) => setIsGroup(e.target.checked)} className="mt-0.5 size-5 accent-accent-600" />
            <span>
              <span className="flex items-center gap-1.5 text-sm font-semibold text-brand-900">
                <Network className="size-4 text-violet-600" aria-hidden="true" />
                Es un grupo de empresas
              </span>
              <span className="block text-xs text-slate-500">
                Un solo cobro para el dueño del grupo. Su administrador crea las empresas (cada una aislada con su logo, colores, razón social, sedes y
                empleados), entra a cada una y ve tableros consolidados. Aquí solo verás el grupo.
              </span>
            </span>
          </label>

          <ChoiceCards legend="¿Cómo se le cobrará?" value={form.cycle} options={cycleOptions} onChange={(cycle) => setForm((c) => ({ ...c, cycle }))} />

          <div className="grid gap-4 sm:grid-cols-2">
            <MoneyField
              label={isGroup ? (lifetime ? 'Pago único por empresa' : 'Precio por empresa, por periodo') : lifetime ? 'Monto del pago único' : 'Monto por periodo'}
              currency={currency}
              required
              value={form.amount}
              onChange={set('amount')}
              error={fieldError(error, 'BillingAmount')}
              hint={
                isGroup
                  ? 'En cada corte se cobra este precio por cada empresa activa del grupo. Las empresas no ven nada de cobros.'
                  : amountValid && !lifetime
                    ? `Equivale a ${formatMoney(monthlyEquivalent(form.cycle, amount), currency)} al mes.`
                    : lifetime
                      ? 'Se registra como ingreso único, no recurrente.'
                      : undefined
              }
            />
            {isGroup && (
              <Field
                label="Límite de empresas (opcional)"
                type="number"
                min={1}
                max={10000}
                value={maxCompanies}
                onChange={(e) => setMaxCompanies(e.target.value)}
                hint="Cuántas empresas puede dar de alta el administrador del grupo. Vacío = sin límite."
              />
            )}
            <Field label="Inicio del cobro" type="date" required value={form.startDate} onChange={set('startDate')} error={fieldError(error, 'BillingStartDate')} />
          </div>

          <div className="space-y-4 rounded-xl bg-slate-50 p-4">
            <p className="text-sm font-semibold text-brand-900">Administrador de la empresa</p>
            <Field label="Correo" type="email" required value={form.adminEmail} onChange={set('adminEmail')} error={fieldError(error, 'AdminEmail')} />
            <div>
              <Field
                label="Contraseña inicial"
                required
                autoComplete="new-password"
                value={form.adminPassword}
                onChange={set('adminPassword')}
                error={fieldError(error, 'AdminPassword')}
                hint="Contraseña temporal: el administrador deberá cambiarla en su primer ingreso. Mínimo 12 caracteres con mayúscula, minúscula, número y símbolo."
              />
              <Button variant="ghost" className="mt-1 h-8 px-2 text-xs" onClick={() => setForm((c) => ({ ...c, adminPassword: generatePassword() }))}>
                <Wand2 className="size-3.5" aria-hidden="true" />
                Generar contraseña segura
              </Button>
            </div>
          </div>

          {error && !error.fieldErrors && (
            <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
              {error.message}
            </p>
          )}

          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={close}>
              Cancelar
            </Button>
            <Button type="submit" loading={create.isPending} disabled={!form.name.trim() || !amountValid || !form.adminEmail || !form.adminPassword}>
              Crear empresa
            </Button>
          </div>
        </form>
      )}
    </Modal>
  )
}

/* ───────────── Edición del cobro e historial ───────────── */

function BillingModal({ tenant, onClose, currency }: { tenant: TenantRow | null; onClose: () => void; currency: string }) {
  return (
    <Modal open={tenant !== null} title={tenant ? `Cobro de ${tenant.name}` : 'Cobro'} onClose={onClose}>
      {tenant && <BillingForm key={tenant.id} tenant={tenant} currency={currency} onClose={onClose} />}
    </Modal>
  )
}

function BillingForm({ tenant, currency, onClose }: { tenant: TenantRow; currency: string; onClose: () => void }) {
  const change = useChangeBilling()
  const history = useBillingHistory(tenant.id)
  const toast = useToast()
  const [cycle, setCycle] = useState<BillingCycle>(tenant.billingCycle)
  const [amount, setAmount] = useState(String(tenant.billingAmount))
  const [effectiveFrom, setEffectiveFrom] = useState(toIsoDate(new Date()))
  const [reason, setReason] = useState('')
  const [error, setError] = useState<ApiError | null>(null)

  const numeric = Number(amount)
  const amountValid = amount !== '' && Number.isFinite(numeric) && numeric >= 0
  const unchanged = cycle === tenant.billingCycle && numeric === tenant.billingAmount && effectiveFrom === tenant.billingStartDate
  const lifetime = cycle === 'Lifetime'

  const hint = useMemo(() => {
    if (!amountValid) return undefined
    if (lifetime) return 'Se registra como ingreso único, no recurrente.'
    return `Equivale a ${formatMoney(monthlyEquivalent(cycle, numeric), currency)} al mes.`
  }, [amountValid, lifetime, cycle, numeric, currency])

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await change.mutateAsync({
        id: tenant.id,
        input: { billingCycle: cycle, billingAmount: numeric, effectiveFrom, reason: reason.trim() || null },
      })
      toast('success', 'Esquema de cobro actualizado.')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err : null)
      if (!(err instanceof ApiError)) toast('error', 'No se pudo actualizar el cobro.')
    }
  }

  return (
    <div className="space-y-6">
      <div className="rounded-xl bg-gradient-to-br from-brand-900 to-brand-700 p-4 text-white">
        <p className="text-xs text-white/70">Esquema vigente</p>
        <p className="mt-1 text-2xl font-extrabold tabular-nums">{formatMoney(tenant.billingAmount, currency)}</p>
        <p className="text-sm text-white/70">
          {billingCycleLabels[tenant.billingCycle]} · desde {formatDate(tenant.billingStartDate)}
        </p>
      </div>

      <form onSubmit={(event) => void submit(event)} className="space-y-5" noValidate>
        <ChoiceCards legend="Nueva periodicidad" value={cycle} options={cycleOptions} onChange={setCycle} />
        <div className="grid gap-4 sm:grid-cols-2">
          <MoneyField
            label={lifetime ? 'Nuevo monto del pago único' : 'Nuevo monto por periodo'}
            currency={currency}
            required
            value={amount}
            onChange={(e) => setAmount(e.target.value)}
            error={fieldError(error, 'BillingAmount')}
            hint={hint}
          />
          <Field
            label="Aplica desde"
            type="date"
            required
            value={effectiveFrom}
            onChange={(e) => setEffectiveFrom(e.target.value)}
            error={fieldError(error, 'EffectiveFrom')}
            hint="Los cobros se cuentan a partir de esta fecha."
          />
        </div>
        <div>
          <label htmlFor="reason" className="mb-1 block text-sm font-medium text-slate-700">
            Motivo del cambio (opcional)
          </label>
          <textarea
            id="reason"
            rows={2}
            maxLength={300}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            className="block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm focus:border-accent-600"
            placeholder="Ej. Convenio anual con descuento"
          />
        </div>
        {error && !error.fieldErrors && (
          <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
            {error.message}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>
            Cerrar
          </Button>
          <Button type="submit" loading={change.isPending} disabled={!amountValid || !effectiveFrom || unchanged}>
            Guardar cambio
          </Button>
        </div>
      </form>

      <section aria-labelledby="historial">
        <h3 id="historial" className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
          <History className="size-4 text-accent-600" aria-hidden="true" />
          Historial de cambios
        </h3>
        {history.isPending && <Skeleton className="h-16 w-full" />}
        {history.isError && <p className="text-sm text-red-600">No se pudo cargar el historial.</p>}
        {history.data && (
          <ol className="space-y-3 border-l-2 border-slate-200 pl-4">
            {history.data.map((entry) => (
              <li key={entry.id} className="relative text-sm">
                <span className="absolute -left-[1.4rem] top-1.5 size-2.5 rounded-full bg-accent-500 ring-4 ring-white" aria-hidden="true" />
                <p className="font-medium text-slate-800">
                  {entry.previousCycle === null || entry.previousAmount === null ? (
                    <>
                      Alta · {billingCycleLabels[entry.newCycle]} {formatMoney(entry.newAmount, currency)}
                    </>
                  ) : (
                    <>
                      {billingCycleLabels[entry.previousCycle]} {formatMoney(entry.previousAmount, currency)} →{' '}
                      {billingCycleLabels[entry.newCycle]} {formatMoney(entry.newAmount, currency)}
                    </>
                  )}
                </p>
                <p className="text-xs text-slate-500">
                  Desde {formatDate(entry.effectiveFrom)} · registrado el{' '}
                  {formatDate(entry.changedAtUtc.slice(0, 10))}
                  {entry.changedBy ? ` por ${entry.changedBy}` : ''}
                </p>
                {entry.reason && <p className="mt-0.5 text-xs italic text-slate-500">«{entry.reason}»</p>}
              </li>
            ))}
          </ol>
        )}
      </section>
    </div>
  )
}

/* ───────────── Cambio de nombre ───────────── */

function RenameTenantForm({ tenant, onClose }: { tenant: TenantRow; onClose: () => void }) {
  const rename = useRenameTenant()
  const toast = useToast()
  const [name, setName] = useState(tenant.name)
  const [error, setError] = useState<string | null>(null)
  const trimmed = name.trim()

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await rename.mutateAsync({ id: tenant.id, name: trimmed })
      toast('success', `La empresa ahora se llama ${trimmed}.`)
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo cambiar el nombre.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
      <Field label="Nombre de la empresa" required maxLength={150} value={name} onChange={(e) => setName(e.target.value)} />
      <p className="text-xs text-slate-500">El cambio queda registrado en la auditoría y se refleja en reportes y correos nuevos.</p>
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={rename.isPending} disabled={!trimmed || trimmed === tenant.name}>
          Guardar
        </Button>
      </div>
    </form>
  )
}
