import clsx from 'clsx'
import { Camera, FileUp, House, KeyRound, LockKeyhole, MoreVertical, Pencil, Plus, Search, ShieldCheck, UserCheck, UserMinus, Wand2 } from 'lucide-react'
import { EmployeeAvatar } from '../components/EmployeeAvatar'
import { EmployeeProfileModal } from '../components/EmployeeProfileModal'
import { PhotoEditorModal } from '../components/PhotoEditorModal'
import { ImportEmployeesModal } from '../components/ImportEmployeesModal'
import { WorkModalityModal } from '../components/WorkModalityModal'
import { EmployeePicker, type PickedEmployee } from '../components/EmployeePicker'
import { useEffect, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import {
  useCreateEmployee,
  useEmployees,
  useGrantAccess,
  usePolicies,
  useReactivateEmployee,
  useResetEmployeePassword,
  useUnlockEmployee,
  useSetEmployeeRole,
  useSites,
  useTerminateEmployee,
  useUpdateEmployee,
} from '../api/queries'
import type { CreateEmployeeInput, Employee, TenantRole } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import {
  Button,
  Card,
  ConfirmDialog,
  EmptyState,
  ErrorState,
  Field,
  Modal,
  PageHeader,
  SelectField,
  Skeleton,
  useToast,
} from '../components/ui'
import { formatDate, generateTemporaryPassword, toIsoDate } from '../lib/format'

const PAGE_SIZE = 20

function fieldError(error: ApiError | null, name: string): string | undefined {
  const entry = Object.entries(error?.fieldErrors ?? {}).find(([key]) => key.toLowerCase() === name.toLowerCase())
  return entry?.[1][0]
}

export function EmployeesPage() {
  const { hasRole } = useAuth()
  const isAdmin = hasRole('Admin')
  const toast = useToast()

  const [search, setSearch] = useState('')
  const [debounced, setDebounced] = useState('')
  const [active, setActive] = useState<'all' | 'true' | 'false'>('true')
  const [page, setPage] = useState(1)
  const [creating, setCreating] = useState(false)
  const [importing, setImporting] = useState(false)
  const [editing, setEditing] = useState<Employee | null>(null)
  const [terminating, setTerminating] = useState<Employee | null>(null)
  const [granting, setGranting] = useState<Employee | null>(null)
  const [resetting, setResetting] = useState<Employee | null>(null)
  const [roleFor, setRoleFor] = useState<Employee | null>(null)
  const [modalityFor, setModalityFor] = useState<Employee | null>(null)
  // Se guarda solo el id: así la ficha y el editor siempre muestran los datos más recientes de la lista.
  const [profileId, setProfileId] = useState<string | null>(null)
  const [photoForId, setPhotoForId] = useState<string | null>(null)

  const terminate = useTerminateEmployee()
  const reactivate = useReactivateEmployee()
  const grant = useGrantAccess()
  const resetPassword = useResetEmployeePassword()
  const unlock = useUnlockEmployee()

  async function doUnlock(employee: Employee) {
    try {
      await unlock.mutateAsync(employee.id)
      toast('success', `${employee.fullName} ya puede iniciar sesión.`)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo desbloquear la cuenta.')
    }
  }

  async function confirmGrant() {
    if (!granting) return
    try {
      await grant.mutateAsync(granting.id)
      toast('success', `${granting.fullName} ya tiene acceso. Le enviamos su contraseña temporal por correo.`)
      setGranting(null)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo dar acceso.')
    }
  }

  async function confirmReset() {
    if (!resetting) return
    try {
      await resetPassword.mutateAsync(resetting.id)
      toast('success', `Enviamos una contraseña temporal a ${resetting.email}.`)
      setResetting(null)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo restablecer la contraseña.')
    }
  }

  // Evita una petición por cada tecla.
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebounced(search.trim())
      setPage(1)
    }, 350)
    return () => window.clearTimeout(timer)
  }, [search])

  const query = useEmployees({
    q: debounced,
    active: active === 'all' ? undefined : active === 'true',
    page,
    pageSize: PAGE_SIZE,
  })
  const policies = usePolicies()
  const policyName = new Map((policies.data ?? []).map((p) => [p.id, p.name]))
  const sites = useSites()
  const siteName = new Map((sites.data ?? []).map((s) => [s.id, s.name]))
  const profile = query.data?.items.find((e) => e.id === profileId) ?? null
  const photoFor = query.data?.items.find((e) => e.id === photoForId) ?? null

  const total = query.data?.total ?? 0
  const pages = Math.max(1, Math.ceil(total / PAGE_SIZE))

  async function confirmTerminate() {
    if (!terminating) return
    try {
      await terminate.mutateAsync(terminating.id)
      toast('success', `${terminating.fullName} fue dado de baja y su acceso se desactivó.`)
      setTerminating(null)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo dar de baja al empleado.')
    }
  }

  async function doReactivate(employee: Employee) {
    try {
      await reactivate.mutateAsync(employee.id)
      toast('success', `${employee.fullName} fue reactivado.`)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo reactivar al empleado.')
    }
  }

  return (
    <>
      <PageHeader
        title={isAdmin ? 'Empleados' : 'Mi equipo'}
        description={isAdmin ? 'Alta, edición, roles, acceso y baja del personal.' : 'Las personas que tienes a tu cargo.'}
        actions={
          isAdmin && (
            <div className="flex gap-2">
              <Button variant="secondary" onClick={() => setImporting(true)}>
                <FileUp className="size-4" aria-hidden="true" />
                Carga masiva
              </Button>
              <Button onClick={() => setCreating(true)}>
                <Plus className="size-4" aria-hidden="true" />
                Nuevo empleado
              </Button>
            </div>
          )
        }
      />

      <Card className="mb-6 p-4">
        <div className="grid gap-4 sm:grid-cols-[1fr_12rem]">
          <div>
            <label htmlFor="buscar" className="mb-1 block text-sm font-medium text-slate-700">
              Buscar
            </label>
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-slate-400" aria-hidden="true" />
              <input
                id="buscar"
                type="search"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Nombre, número o correo"
                className="block min-h-10 w-full rounded-lg border border-slate-300 bg-white pl-9 pr-3 text-sm focus:border-accent-600"
              />
            </div>
          </div>
          <SelectField
            label="Estado"
            value={active}
            onChange={(e) => {
              setActive(e.target.value as 'all' | 'true' | 'false')
              setPage(1)
            }}
          >
            <option value="true">Activos</option>
            <option value="false">Dados de baja</option>
            <option value="all">Todos</option>
          </SelectField>
        </div>
      </Card>

      <Card>
        {query.isPending && (
          <div className="space-y-3 p-4">
            <Skeleton className="h-14 w-full" />
            <Skeleton className="h-14 w-full" />
            <Skeleton className="h-14 w-full" />
          </div>
        )}
        {query.isError && <ErrorState message="No se pudo cargar la lista de empleados." onRetry={() => void query.refetch()} />}
        {query.data && query.data.items.length === 0 && (
          <EmptyState
            title="No se encontraron empleados"
            description={debounced ? 'Prueba con otra búsqueda.' : 'Aún no hay empleados registrados.'}
            action={isAdmin && !debounced ? <Button onClick={() => setCreating(true)}>Agregar el primero</Button> : undefined}
          />
        )}
        {query.data && query.data.items.length > 0 && (
          <>
            <ul className="divide-y divide-slate-100">
              {query.data.items.map((employee) => (
                <li key={employee.id} className="flex items-center gap-4 px-4 py-3 transition-colors hover:bg-slate-50">
                  <button
                    type="button"
                    onClick={() => setProfileId(employee.id)}
                    aria-label={`Ver ficha de ${employee.fullName}`}
                    className="group flex min-w-0 flex-1 items-center gap-4 rounded-xl text-left focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-500"
                  >
                    <span className="rounded-full transition-shadow group-hover:shadow-glow">
                      <EmployeeAvatar employeeId={employee.id} name={employee.fullName} photoVersion={employee.photoVersion} muted={!employee.isActive} />
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className={clsx('block truncate font-semibold', employee.isActive ? 'text-slate-900' : 'text-slate-500')}>{employee.fullName}</span>
                      <span className="block truncate text-xs text-slate-500">
                        <span className="font-mono">{employee.employeeNumber}</span> · {employee.email}
                      </span>
                    </span>
                  </button>
                  <div className="hidden min-w-0 text-sm text-slate-600 md:block md:w-44">
                    <p className="truncate">{employee.department ?? '—'}</p>
                    <p className="truncate text-xs text-slate-400">{employee.policyId ? (policyName.get(employee.policyId) ?? 'Política') : 'Sin política'}</p>
                  </div>
                  <div className="hidden text-right text-xs text-slate-500 lg:block lg:w-32">
                    <p>Ingreso</p>
                    <p className="font-medium text-slate-700">{formatDate(employee.hiredOn)}</p>
                  </div>
                  <AccessBadges employee={employee} />
                  <span
                    className={clsx(
                      'hidden rounded-full px-2.5 py-0.5 text-xs font-semibold sm:inline',
                      employee.isActive ? 'bg-emerald-100 text-emerald-800' : 'bg-slate-200 text-slate-700',
                    )}
                  >
                    {employee.isActive ? 'Activo' : 'Baja'}
                  </span>
                  {isAdmin && (
                    <RowMenu
                      label={`Acciones de ${employee.fullName}`}
                      items={[
                        { label: 'Editar', icon: Pencil, onSelect: () => setEditing(employee) },
                        { label: 'Foto de perfil', icon: Camera, onSelect: () => setPhotoForId(employee.id) },
                        ...(employee.isActive ? [{ label: 'Modalidad (home office)', icon: House, onSelect: () => setModalityFor(employee) }] : []),
                        ...(employee.isActive && !employee.account
                          ? [{ label: 'Dar acceso', icon: KeyRound, onSelect: () => setGranting(employee) }]
                          : []),
                        ...(employee.isActive && employee.account
                          ? [
                            { label: 'Cambiar rol', icon: ShieldCheck, onSelect: () => setRoleFor(employee) },
                            ...(employee.account.isLockedOut
                              ? [{ label: 'Desbloquear cuenta', icon: KeyRound, onSelect: () => void doUnlock(employee) }]
                              : []),
                            { label: 'Restablecer contraseña', icon: LockKeyhole, onSelect: () => setResetting(employee) },
                          ]
                          : []),
                        employee.isActive
                          ? { label: 'Dar de baja', icon: UserMinus, danger: true, onSelect: () => setTerminating(employee) }
                          : { label: 'Reactivar', icon: UserCheck, onSelect: () => void doReactivate(employee) },
                      ]}
                    />
                  )}
                </li>
              ))}
            </ul>
            <div className="flex flex-wrap items-center justify-between gap-2 border-t border-slate-100 px-4 py-3 text-sm text-slate-600">
              <span>
                {total} {total === 1 ? 'empleado' : 'empleados'}
              </span>
              <div className="flex items-center gap-2">
                <Button variant="secondary" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                  Anterior
                </Button>
                <span aria-live="polite">
                  Página {page} de {pages}
                </span>
                <Button variant="secondary" disabled={page >= pages} onClick={() => setPage((p) => p + 1)}>
                  Siguiente
                </Button>
              </div>
            </div>
          </>
        )}
      </Card>

      <CreateEmployeeModal open={creating} onClose={() => setCreating(false)} />
      <ImportEmployeesModal open={importing} onClose={() => setImporting(false)} />
      <EditEmployeeModal employee={editing} onClose={() => setEditing(null)} />

      <EmployeeProfileModal
        employee={profile}
        policyName={profile?.policyId ? (policyName.get(profile.policyId) ?? null) : null}
        siteName={profile?.workSiteId ? (siteName.get(profile.workSiteId) ?? null) : null}
        canChangePhoto={isAdmin}
        onChangePhoto={() => setPhotoForId(profile?.id ?? null)}
        onClose={() => setProfileId(null)}
      />
      {photoFor && (
        <PhotoEditorModal
          open
          employeeId={photoFor.id}
          name={photoFor.fullName}
          photoVersion={photoFor.photoVersion}
          onClose={() => setPhotoForId(null)}
        />
      )}

      <RoleModal employee={roleFor} onClose={() => setRoleFor(null)} />
      <WorkModalityModal employee={modalityFor} onClose={() => setModalityFor(null)} />

      <ConfirmDialog
        open={granting !== null}
        title="Dar acceso al sistema"
        loading={grant.isPending}
        confirmLabel="Dar acceso"
        onClose={() => setGranting(null)}
        onConfirm={() => void confirmGrant()}
        message={
          <p>
            Crearemos la cuenta de <strong>{granting?.fullName}</strong> con una contraseña temporal segura y se la enviaremos a{' '}
            <strong>{granting?.email}</strong>. Deberá cambiarla en su primer ingreso.
          </p>
        }
      />

      <ConfirmDialog
        open={resetting !== null}
        title="Restablecer contraseña"
        loading={resetPassword.isPending}
        confirmLabel="Restablecer y enviar"
        onClose={() => setResetting(null)}
        onConfirm={() => void confirmReset()}
        message={
          <p>
            <strong>{resetting?.fullName}</strong> recibirá en <strong>{resetting?.email}</strong> una nueva contraseña temporal. Sus sesiones abiertas se
            cerrarán de inmediato.
          </p>
        }
      />

      <ConfirmDialog
        open={terminating !== null}
        title="Dar de baja"
        danger
        loading={terminate.isPending}
        confirmLabel="Dar de baja"
        onClose={() => setTerminating(null)}
        onConfirm={() => void confirmTerminate()}
        message={
          <p>
            <strong>{terminating?.fullName}</strong> dejará de poder iniciar sesión y registrar accesos. Su historial se conserva y puedes reactivarlo
            cuando quieras.
          </p>
        }
      />
    </>
  )
}

/* ───────────── Rol y acceso ───────────── */

const roleLabels: Record<TenantRole, string> = { Admin: 'Administrador', Supervisor: 'Supervisor', Employee: 'Empleado' }

function AccessBadges({ employee }: { employee: Employee }) {
  const account = employee.account
  if (!employee.isActive) return null
  if (!account) {
    return <span className="hidden rounded-full bg-amber-100 px-2.5 py-0.5 text-xs font-semibold text-amber-800 md:inline">Sin acceso</span>
  }
  return (
    <span className="hidden items-center gap-1.5 md:flex">
      {account.role !== 'Employee' && (
        <span
          className={clsx(
            'rounded-full px-2.5 py-0.5 text-xs font-semibold',
            account.role === 'Admin' ? 'bg-violet-100 text-violet-800' : 'bg-sky-100 text-sky-800',
          )}
        >
          {roleLabels[account.role]}
        </span>
      )}
      {account.isLockedOut && (
        <span className="rounded-full bg-rose-100 px-2.5 py-0.5 text-xs font-semibold text-rose-800" title="Bloqueada por intentos fallidos">
          Bloqueada
        </span>
      )}
      {account.pendingPasswordChange && (
        <span className="rounded-full bg-slate-100 px-2.5 py-0.5 text-xs font-medium text-slate-600" title="Aún no crea su propia contraseña">
          Temporal
        </span>
      )}
    </span>
  )
}

const roleOptions: { value: TenantRole; title: string; description: string }[] = [
  { value: 'Employee', title: 'Empleado', description: 'Registra su asistencia y consulta su historial.' },
  { value: 'Supervisor', title: 'Supervisor', description: 'Además, ve y gestiona la asistencia de su equipo.' },
  { value: 'Admin', title: 'Administrador', description: 'Control total de la empresa: personal, políticas, sedes y reportes.' },
]

function RoleModal({ employee, onClose }: { employee: Employee | null; onClose: () => void }) {
  return (
    <Modal open={employee !== null} title="Cambiar rol" onClose={onClose}>
      {employee && <RoleForm key={employee.id} employee={employee} onClose={onClose} />}
    </Modal>
  )
}

function RoleForm({ employee, onClose }: { employee: Employee; onClose: () => void }) {
  const setRole = useSetEmployeeRole()
  const toast = useToast()
  const current = employee.account?.role ?? 'Employee'
  const [role, setRoleValue] = useState<TenantRole>(current)

  async function save() {
    try {
      await setRole.mutateAsync({ id: employee.id, role })
      toast('success', `${employee.fullName} ahora es ${roleLabels[role].toLowerCase()}. Su sesión se renovó para aplicar el cambio.`)
      onClose()
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo cambiar el rol.')
    }
  }

  return (
    <div className="space-y-4">
      <p className="text-sm text-slate-600">
        Elige qué puede hacer <strong>{employee.fullName}</strong>. Por seguridad, sus sesiones abiertas se cierran para aplicar el nuevo rol.
      </p>
      <div role="radiogroup" aria-label="Rol" className="space-y-2">
        {roleOptions.map((option) => (
          <label
            key={option.value}
            className={clsx(
              'flex cursor-pointer items-start gap-3 rounded-xl border p-3 transition-colors',
              role === option.value ? 'border-accent-600 bg-accent-50 ring-1 ring-accent-600' : 'border-slate-200 hover:bg-slate-50',
            )}
          >
            <input
              type="radio"
              name="rol"
              value={option.value}
              checked={role === option.value}
              onChange={() => setRoleValue(option.value)}
              className="mt-1 size-4 accent-accent-600"
            />
            <span>
              <span className="block text-sm font-semibold text-slate-900">{option.title}</span>
              <span className="block text-xs text-slate-500">{option.description}</span>
            </span>
          </label>
        ))}
      </div>
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button loading={setRole.isPending} disabled={role === current} onClick={() => void save()}>
          Guardar rol
        </Button>
      </div>
    </div>
  )
}

/* ───────────── Menú de acciones por fila ───────────── */

interface MenuItem {
  label: string
  icon: typeof Pencil
  danger?: boolean
  onSelect: () => void
}

function RowMenu({ label, items }: { label: string; items: MenuItem[] }) {
  const [open, setOpen] = useState(false)

  useEffect(() => {
    if (!open) return
    const close = (event: KeyboardEvent) => event.key === 'Escape' && setOpen(false)
    window.addEventListener('keydown', close)
    return () => window.removeEventListener('keydown', close)
  }, [open])

  return (
    <div className="relative">
      <button
        type="button"
        aria-label={label}
        aria-haspopup="menu"
        aria-expanded={open}
        onClick={() => setOpen((v) => !v)}
        className="grid size-9 place-items-center rounded-lg text-slate-500 hover:bg-slate-100"
      >
        <MoreVertical className="size-5" aria-hidden="true" />
      </button>
      {open && (
        <>
          <button type="button" aria-label="Cerrar menú" className="fixed inset-0 z-10 cursor-default" onClick={() => setOpen(false)} />
          <ul role="menu" className="absolute right-0 z-20 mt-1 w-44 animate-pop rounded-xl bg-white p-1 shadow-lift ring-1 ring-slate-900/10">
            {items.map(({ label: itemLabel, icon: Icon, danger, onSelect }) => (
              <li key={itemLabel} role="none">
                <button
                  type="button"
                  role="menuitem"
                  onClick={() => {
                    setOpen(false)
                    onSelect()
                  }}
                  className={clsx(
                    'flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm',
                    danger ? 'text-red-600 hover:bg-red-50' : 'text-slate-700 hover:bg-slate-100',
                  )}
                >
                  <Icon className="size-4" aria-hidden="true" />
                  {itemLabel}
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
    </div>
  )
}

/* ───────────── Alta ───────────── */

function CreateEmployeeModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const create = useCreateEmployee()
  const policies = usePolicies(open)
  const sites = useSites(open)
  const toast = useToast()
  const [form, setForm] = useState({
    employeeNumber: '',
    fullName: '',
    email: '',
    hiredOn: toIsoDate(new Date()),
    department: '',
    jobTitle: '',
    policyId: '',
    workSiteId: '',
    initialPassword: '',
  })
  const [error, setError] = useState<ApiError | null>(null)

  const set = (key: keyof typeof form) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [key]: event.target.value }))

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    const input: CreateEmployeeInput = {
      employeeNumber: form.employeeNumber.trim(),
      fullName: form.fullName.trim(),
      email: form.email.trim(),
      hiredOn: form.hiredOn,
      department: form.department.trim() || null,
      jobTitle: form.jobTitle.trim() || null,
      policyId: form.policyId || null,
      workSiteId: form.workSiteId || null,
      initialPassword: form.initialPassword || null,
    }
    try {
      await create.mutateAsync(input)
      toast('success', 'Empleado creado.')
      setForm((current) => ({ ...current, employeeNumber: '', fullName: '', email: '', department: '', jobTitle: '', initialPassword: '' }))
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err : null)
      if (!(err instanceof ApiError)) toast('error', 'No se pudo crear el empleado.')
    }
  }

  return (
    <Modal open={open} title="Nuevo empleado" onClose={onClose}>
      <form onSubmit={(event) => void submit(event)} className="grid gap-4 sm:grid-cols-2" noValidate>
        <Field label="Número de empleado" required value={form.employeeNumber} onChange={set('employeeNumber')} error={fieldError(error, 'EmployeeNumber')} />
        <Field label="Fecha de ingreso" type="date" required value={form.hiredOn} onChange={set('hiredOn')} error={fieldError(error, 'HiredOn')} />
        <Field label="Nombre completo" required className="sm:col-span-2" value={form.fullName} onChange={set('fullName')} error={fieldError(error, 'FullName')} />
        <Field label="Correo electrónico" type="email" required className="sm:col-span-2" value={form.email} onChange={set('email')} error={fieldError(error, 'Email')} />
        <Field label="Departamento" value={form.department} onChange={set('department')} error={fieldError(error, 'Department')} />
        <Field label="Puesto" value={form.jobTitle} onChange={set('jobTitle')} error={fieldError(error, 'JobTitle')} />
        <SelectField label="Política de asistencia" value={form.policyId} onChange={set('policyId')}>
          <option value="">Sin política</option>
          {policies.data?.map((policy) => (
            <option key={policy.id} value={policy.id}>
              {policy.name}
            </option>
          ))}
        </SelectField>
        <SelectField label="Sede" value={form.workSiteId} onChange={set('workSiteId')}>
          <option value="">{sites.data?.some((site) => site.isActive) ? 'Sin sede' : 'Sin sede (aún no hay sedes creadas)'}</option>
          {sites.data
            ?.filter((site) => site.isActive)
            .map((site) => (
              <option key={site.id} value={site.id}>
                {site.name}
                {site.requireInside ? ' · estricta' : ''}
              </option>
            ))}
        </SelectField>
        {policies.data?.length === 0 && (
          <p role="note" className="rounded-lg bg-amber-50 px-3 py-2 text-xs text-amber-800 ring-1 ring-amber-200 sm:col-span-2">
            Aún no hay políticas de asistencia. Créala en <strong>Políticas</strong> y asígnala después; mientras tanto la asistencia de este empleado aparecerá
            como «Sin horario».
          </p>
        )}
        <div className="sm:col-span-2">
          <Field
            label="Contraseña temporal (opcional)"
            type="password"
            autoComplete="new-password"
            hint="Con una contraseña se crea su cuenta de acceso. El empleado deberá cambiarla en su primer ingreso."
            value={form.initialPassword}
            onChange={set('initialPassword')}
            error={fieldError(error, 'InitialPassword')}
          />
          <Button
            variant="ghost"
            className="mt-1 h-8 px-2 text-xs"
            onClick={() => setForm((current) => ({ ...current, initialPassword: generateTemporaryPassword() }))}
          >
            <Wand2 className="size-3.5" aria-hidden="true" />
            Generar contraseña temporal
          </Button>
          {form.initialPassword && (
            <p className="mt-1 text-xs text-slate-500">Cópiala antes de guardar: después no se puede volver a ver.</p>
          )}
        </div>
        {error && !error.fieldErrors && (
          <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700 sm:col-span-2">
            {error.message}
          </p>
        )}
        <div className="flex justify-end gap-2 sm:col-span-2">
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button type="submit" loading={create.isPending}>
            Guardar
          </Button>
        </div>
      </form>
    </Modal>
  )
}

/* ───────────── Edición ───────────── */

function EditEmployeeModal({ employee, onClose }: { employee: Employee | null; onClose: () => void }) {
  return (
    <Modal open={employee !== null} title="Editar empleado" onClose={onClose}>
      {employee && <EditEmployeeForm key={employee.id} employee={employee} onClose={onClose} />}
    </Modal>
  )
}

function EditEmployeeForm({ employee, onClose }: { employee: Employee; onClose: () => void }) {
  const update = useUpdateEmployee()
  const policies = usePolicies()
  const sites = useSites()
  // El nombre del supervisor actual viene con el empleado desde el servidor (no depende de una lista de 100).
  const [manager, setManager] = useState<PickedEmployee | null>(
    employee.managerId ? { id: employee.managerId, name: employee.managerName ?? 'Supervisor actual' } : null,
  )
  const toast = useToast()
  const [form, setForm] = useState({
    fullName: employee.fullName,
    department: employee.department ?? '',
    jobTitle: employee.jobTitle ?? '',
    policyId: employee.policyId ?? '',
    workSiteId: employee.workSiteId ?? '',
    managerId: employee.managerId ?? '',
    birthDate: employee.birthDate ?? '',
  })
  const [error, setError] = useState<ApiError | null>(null)

  const set = (key: keyof typeof form) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [key]: event.target.value }))

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await update.mutateAsync({
        id: employee.id,
        input: {
          fullName: form.fullName.trim(),
          department: form.department.trim() || null,
          jobTitle: form.jobTitle.trim() || null,
          policyId: form.policyId || null,
          workSiteId: form.workSiteId || null,
          managerId: form.managerId || null,
          birthDate: form.birthDate || null,
        },
      })
      toast('success', 'Cambios guardados.')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err : null)
      if (!(err instanceof ApiError)) toast('error', 'No se pudieron guardar los cambios.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="grid gap-4 sm:grid-cols-2" noValidate>
      <p className="rounded-lg bg-slate-50 px-3 py-2 text-sm text-slate-600 sm:col-span-2">
        <span className="font-mono">{employee.employeeNumber}</span> · {employee.email}
        <span className="block text-xs text-slate-400">El número y el correo identifican al empleado y no se editan.</span>
      </p>
      <Field label="Nombre completo" required className="sm:col-span-2" value={form.fullName} onChange={set('fullName')} error={fieldError(error, 'FullName')} />
      <Field label="Departamento" value={form.department} onChange={set('department')} error={fieldError(error, 'Department')} />
      <Field label="Puesto" value={form.jobTitle} onChange={set('jobTitle')} error={fieldError(error, 'JobTitle')} />
      <SelectField label="Política de asistencia" value={form.policyId} onChange={set('policyId')}>
        <option value="">Sin política</option>
        {policies.data?.map((policy) => (
          <option key={policy.id} value={policy.id}>
            {policy.name}
          </option>
        ))}
      </SelectField>
      <SelectField label="Sede" value={form.workSiteId} onChange={set('workSiteId')}>
        <option value="">Sin sede</option>
        {sites.data
          ?.filter((site) => site.isActive || site.id === employee.workSiteId)
          .map((site) => (
            <option key={site.id} value={site.id}>
              {site.name}
            </option>
          ))}
      </SelectField>
      <Field
        label="Fecha de nacimiento (opcional)"
        type="date"
        value={form.birthDate}
        max={new Date().toISOString().slice(0, 10)}
        onChange={set('birthDate')}
        hint="Se usa para aplicar la regla de la LFT: los menores de 18 años no pueden trabajar tiempo extra."
        error={fieldError(error, 'BirthDate')}
      />
      <div className="sm:col-span-2">
        {/* Búsqueda en el servidor (sin tope de personas). El servidor valida que tenga rol de supervisor o administrador. */}
        <EmployeePicker
          label="Supervisor"
          value={manager}
          activeOnly
          allLabel="Sin supervisor"
          placeholder="Buscar supervisor por nombre o número"
          onChange={(next) => {
            setManager(next)
            setForm((current) => ({ ...current, managerId: next?.id ?? '' }))
          }}
        />
        <p className="mt-1 text-xs text-slate-500">
          Debe tener rol de Supervisor o Administrador (se asigna desde el menú de acciones). Verá y gestionará la asistencia de este empleado.
        </p>
      </div>
      {error && !error.fieldErrors && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700 sm:col-span-2">
          {error.message}
        </p>
      )}
      <div className="flex justify-end gap-2 sm:col-span-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={update.isPending} disabled={!form.fullName.trim()}>
          Guardar cambios
        </Button>
      </div>
    </form>
  )
}
