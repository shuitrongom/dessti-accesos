import clsx from 'clsx'
import { Ban, KeyRound, Laptop, MonitorSmartphone, PlayCircle, Search, ShieldCheck, ShieldOff, Smartphone, TabletSmartphone } from 'lucide-react'
import { useEffect, useMemo, useState } from 'react'
import { ApiError } from '../api/client'
import {
  useDevices,
  useGrantDeviceAccess,
  useRestoreAccess,
  useSetDeviceApproval,
  useSuspendAccess,
  type AccessStatus,
  type Device,
  type EmployeeDevices,
} from '../api/queries'
import { useAuth } from '../auth/AuthContext'
import { Button, Card, ConfirmDialog, EmptyState, ErrorState, PageHeader, Skeleton, useToast } from '../components/ui'
import { formatDate, formatTime } from '../lib/format'

const statusStyles: Record<AccessStatus, { label: string; className: string }> = {
  Active: { label: 'Activo', className: 'bg-emerald-100 text-emerald-800' },
  Pending: { label: 'Pendiente de primer ingreso', className: 'bg-amber-100 text-amber-800' },
  Suspended: { label: 'Acceso suspendido', className: 'bg-red-100 text-red-800' },
  NoAccount: { label: 'Sin acceso', className: 'bg-slate-100 text-slate-600' },
}

const approvalCopy: Record<Device['approval'], { label: string; className: string }> = {
  Approved: { label: 'Autorizado', className: 'bg-emerald-100 text-emerald-800' },
  Pending: { label: 'Pendiente de autorizar', className: 'bg-amber-100 text-amber-800' },
  Blocked: { label: 'Bloqueado', className: 'bg-red-100 text-red-800' },
}

/** Autorizar o bloquear el equipo (cuenta cuando la empresa exige equipos autorizados, en Parámetros › Seguridad). */
function DeviceApprovalControl({ device }: { device: Device }) {
  const setApproval = useSetDeviceApproval()
  const toast = useToast()
  const change = (approve: boolean) =>
    void setApproval
      .mutateAsync({ id: device.id, approve })
      .then(() => toast('success', approve ? 'Equipo autorizado.' : 'Equipo bloqueado.'))
      .catch((err: unknown) => toast('error', err instanceof ApiError ? err.message : 'No se pudo cambiar.'))

  return (
    <div className="mt-1.5 flex flex-wrap items-center gap-2">
      <span className={clsx('rounded-full px-2 py-0.5 text-[11px] font-semibold', approvalCopy[device.approval].className)}>
        {approvalCopy[device.approval].label}
      </span>
      {device.approval !== 'Approved' && (
        <button type="button" disabled={setApproval.isPending} onClick={() => change(true)} className="inline-flex items-center gap-1 text-[11px] font-semibold text-emerald-700 hover:underline">
          <ShieldCheck className="size-3" aria-hidden="true" />
          Autorizar
        </button>
      )}
      {device.approval !== 'Blocked' && (
        <button type="button" disabled={setApproval.isPending} onClick={() => change(false)} className="inline-flex items-center gap-1 text-[11px] font-semibold text-red-700 hover:underline">
          <Ban className="size-3" aria-hidden="true" />
          Bloquear
        </button>
      )}
    </div>
  )
}

function DeviceIcon({ device }: { device: Device }) {
  if (device.kind === 'MobileApp') return <Smartphone className="size-5" aria-hidden="true" />
  if (device.kind === 'WebMobile') return device.platform === 'iPadOS' ? <TabletSmartphone className="size-5" aria-hidden="true" /> : <Smartphone className="size-5" aria-hidden="true" />
  return <Laptop className="size-5" aria-hidden="true" />
}

function deviceTitle(device: Device): string {
  const where = device.kind === 'WebDesktop' ? 'Navegador de computadora' : device.kind === 'WebMobile' ? 'Navegador del celular' : 'App móvil'
  const model = device.model ? ` · ${device.model}` : ''
  return `${device.browser} en ${device.platform}${model} — ${where}`
}

type PendingAction = { kind: 'suspend' | 'restore' | 'grant'; person: EmployeeDevices }

/**
 * Activación de dispositivos: por empleado, el estado de su acceso y los equipos desde los que registra
 * (navegador de computadora o de celular, con su IP). La app móvil nativa (APK/IPA) llegará en la fase 2.
 */
export function DevicesPage() {
  const { hasRole } = useAuth()
  const isAdmin = hasRole('Admin')
  const toast = useToast()
  const [search, setSearch] = useState('')
  const [debounced, setDebounced] = useState('')
  const [filter, setFilter] = useState<'all' | AccessStatus>('all')
  const [pending, setPending] = useState<PendingAction | null>(null)

  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(search.trim()), 350)
    return () => window.clearTimeout(timer)
  }, [search])

  const query = useDevices(debounced)
  const suspend = useSuspendAccess()
  const restore = useRestoreAccess()
  const grant = useGrantDeviceAccess()
  const busy = suspend.isPending || restore.isPending || grant.isPending

  const people = useMemo(
    () => (query.data ?? []).filter((p) => p.employeeActive && (filter === 'all' || p.accessStatus === filter)),
    [query.data, filter],
  )
  const counts = useMemo(() => {
    const all = (query.data ?? []).filter((p) => p.employeeActive)
    return {
      all: all.length,
      Active: all.filter((p) => p.accessStatus === 'Active').length,
      Pending: all.filter((p) => p.accessStatus === 'Pending').length,
      Suspended: all.filter((p) => p.accessStatus === 'Suspended').length,
      NoAccount: all.filter((p) => p.accessStatus === 'NoAccount').length,
    }
  }, [query.data])

  async function confirm() {
    if (!pending) return
    const { kind, person } = pending
    try {
      if (kind === 'suspend') {
        await suspend.mutateAsync(person.employeeId)
        toast('success', `Se suspendió el acceso de ${person.fullName} y se cerraron sus sesiones.`)
      } else if (kind === 'restore') {
        await restore.mutateAsync(person.employeeId)
        toast('success', `${person.fullName} puede volver a entrar. Le enviamos una contraseña nueva a ${person.email}.`)
      } else {
        await grant.mutateAsync(person.employeeId)
        toast('success', `${person.fullName} ya tiene acceso. Le enviamos su contraseña temporal a ${person.email}.`)
      }
      setPending(null)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo completar la acción.')
    }
  }

  const filters: { value: 'all' | AccessStatus; label: string; count: number }[] = [
    { value: 'all', label: 'Todos', count: counts.all },
    { value: 'Active', label: 'Activos', count: counts.Active },
    { value: 'Pending', label: 'Primer ingreso', count: counts.Pending },
    { value: 'Suspended', label: 'Suspendidos', count: counts.Suspended },
    { value: 'NoAccount', label: 'Sin acceso', count: counts.NoAccount },
  ]

  return (
    <>
      <PageHeader
        title="Dispositivos"
        description="Quién puede registrar asistencia y desde qué equipos lo hace (navegador de computadora o celular)."
      />

      <Card className="mb-6 space-y-4 p-4">
        <div className="relative">
          <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-slate-400" aria-hidden="true" />
          <input
            type="search"
            aria-label="Buscar empleado"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Nombre, número o correo"
            className="block min-h-10 w-full rounded-lg border border-slate-300 bg-white pl-9 pr-3 text-sm focus:border-accent-600"
          />
        </div>
        <div role="tablist" aria-label="Filtrar por estado del acceso" className="flex flex-wrap gap-2">
          {filters.map((f) => (
            <button
              key={f.value}
              type="button"
              role="tab"
              aria-selected={filter === f.value}
              onClick={() => setFilter(f.value)}
              className={clsx(
                'rounded-full px-3 py-1.5 text-xs font-semibold transition-colors',
                filter === f.value ? 'bg-brand-900 text-white' : 'bg-slate-100 text-slate-600 hover:bg-slate-200',
              )}
            >
              {f.label} <span className="ml-1 tabular-nums opacity-70">{f.count}</span>
            </button>
          ))}
        </div>
      </Card>

      <p className="mb-4 flex items-center gap-2 rounded-xl bg-sky-50 px-4 py-3 text-sm text-sky-800 ring-1 ring-sky-200">
        <MonitorSmartphone className="size-5 shrink-0" aria-hidden="true" />
        Cada registro web guarda el equipo y la IP. La app móvil nativa (Android / iPhone) se habilitará en la siguiente fase.
      </p>

      {query.isPending && (
        <div className="space-y-3">
          <Skeleton className="h-24 w-full" />
          <Skeleton className="h-24 w-full" />
        </div>
      )}
      {query.isError && (
        <Card>
          <ErrorState message="No se pudo cargar la información de dispositivos." onRetry={() => void query.refetch()} />
        </Card>
      )}
      {query.data && people.length === 0 && (
        <Card>
          <EmptyState title="Sin resultados" description="No hay empleados con ese filtro." />
        </Card>
      )}

      <ul className="space-y-3">
        {people.map((person) => {
          const status = statusStyles[person.accessStatus]
          return (
            <li key={person.employeeId} className="animate-fade-up">
              <Card className="p-4 sm:p-5">
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div className="flex min-w-0 items-center gap-3">
                    <span className="grid size-11 shrink-0 place-items-center rounded-full bg-gradient-to-br from-accent-500 to-violet-glow text-sm font-bold text-white" aria-hidden="true">
                      {person.fullName.slice(0, 1).toUpperCase()}
                    </span>
                    <div className="min-w-0">
                      <p className="truncate font-semibold text-slate-900">{person.fullName}</p>
                      <p className="truncate text-xs text-slate-500">
                        <span className="font-mono">{person.employeeNumber}</span> · {person.email}
                      </p>
                    </div>
                  </div>
                  <div className="flex flex-wrap items-center gap-2">
                    <span className={clsx('rounded-full px-2.5 py-0.5 text-xs font-semibold', status.className)}>{status.label}</span>
                    {isAdmin && person.accessStatus === 'NoAccount' && (
                      <Button className="h-9" disabled={busy} onClick={() => setPending({ kind: 'grant', person })}>
                        <KeyRound className="size-4" aria-hidden="true" />
                        Habilitar acceso
                      </Button>
                    )}
                    {isAdmin && person.accessStatus === 'Suspended' && (
                      <Button className="h-9" disabled={busy} onClick={() => setPending({ kind: 'restore', person })}>
                        <PlayCircle className="size-4" aria-hidden="true" />
                        Activar
                      </Button>
                    )}
                    {isAdmin && (person.accessStatus === 'Active' || person.accessStatus === 'Pending') && person.role !== 'Admin' && (
                      <Button variant="danger" className="h-9" disabled={busy} onClick={() => setPending({ kind: 'suspend', person })}>
                        <ShieldOff className="size-4" aria-hidden="true" />
                        Dar de baja acceso
                      </Button>
                    )}
                  </div>
                </div>

                {person.devices.length > 0 ? (
                  <ul className="mt-4 grid gap-2 md:grid-cols-2">
                    {person.devices.map((device) => (
                      <li key={device.id} className="flex items-start gap-3 rounded-xl bg-slate-50 p-3 ring-1 ring-slate-200/70">
                        <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-white text-accent-700 shadow-sm ring-1 ring-slate-200">
                          <DeviceIcon device={device} />
                        </span>
                        <div className="min-w-0 text-xs">
                          <p className="truncate text-sm font-semibold text-slate-800" title={deviceTitle(device)}>
                            {device.browser} · {device.platform}
                            {device.model ? ` · ${device.model}` : ''}
                          </p>
                          <p className="text-slate-500">{device.kind === 'WebDesktop' ? 'Navegador de computadora' : 'Navegador del celular'}</p>
                          <p className="mt-1 text-slate-500">
                            IP <span className="font-mono text-slate-700">{device.lastIpAddress ?? '—'}</span> · {device.useCount}{' '}
                            {device.useCount === 1 ? 'registro' : 'registros'}
                          </p>
                          <DeviceApprovalControl device={device} />
                          <p className="text-slate-400">
                            Último uso {formatDate(device.lastSeenUtc.slice(0, 10))} {formatTime(device.lastSeenUtc)}
                          </p>
                        </div>
                      </li>
                    ))}
                  </ul>
                ) : (
                  <p className="mt-3 text-xs text-slate-500">
                    {person.accessStatus === 'NoAccount' ? 'Aún no tiene acceso al sistema.' : 'Todavía no registra asistencia desde ningún equipo.'}
                  </p>
                )}
              </Card>
            </li>
          )
        })}
      </ul>

      <ConfirmDialog
        open={pending !== null}
        title={pending?.kind === 'suspend' ? 'Dar de baja el acceso' : pending?.kind === 'restore' ? 'Activar acceso' : 'Habilitar acceso'}
        danger={pending?.kind === 'suspend'}
        loading={busy}
        confirmLabel={pending?.kind === 'suspend' ? 'Dar de baja' : pending?.kind === 'restore' ? 'Activar y enviar contraseña' : 'Habilitar y enviar contraseña'}
        onClose={() => setPending(null)}
        onConfirm={() => void confirm()}
        message={
          pending?.kind === 'suspend' ? (
            <p>
              <strong>{pending.person.fullName}</strong> ya no podrá entrar ni registrar asistencia y sus sesiones se cerrarán. Sigue como empleado y
              conserva su historial.
            </p>
          ) : (
            <p>
              Generaremos una contraseña temporal segura y se la enviaremos a <strong>{pending?.person.email}</strong>. Deberá cambiarla en su primer
              ingreso.
            </p>
          )
        }
      />
    </>
  )
}
