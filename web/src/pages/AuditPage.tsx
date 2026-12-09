import { ChevronLeft, ChevronRight, FilePen, FilePlus, FileX } from 'lucide-react'
import { useState } from 'react'
import { useAudit } from '../api/queries'
import { Button, Card, EmptyState, ErrorState, PageHeader, SelectField, Skeleton } from '../components/ui'

const entityLabels: Record<string, string> = {
  Employee: 'Empleado',
  WorkSite: 'Sede',
  AttendancePolicy: 'Política',
  Holiday: 'Día festivo',
  Incidence: 'Incidencia',
  ShiftAssignment: 'Rol de turnos',
  Kiosk: 'Kiosco',
}

const actionCopy: Record<string, { label: string; icon: typeof FilePlus; tone: string }> = {
  Added: { label: 'Alta', icon: FilePlus, tone: 'bg-emerald-100 text-emerald-700' },
  Modified: { label: 'Cambio', icon: FilePen, tone: 'bg-sky-100 text-sky-700' },
  Deleted: { label: 'Baja', icon: FileX, tone: 'bg-red-100 text-red-700' },
}

/** Campos técnicos → texto legible. */
const fieldLabels: Record<string, string> = {
  FullName: 'nombre',
  Department: 'departamento',
  JobTitle: 'puesto',
  PolicyId: 'política',
  WorkSiteId: 'sede',
  ManagerId: 'supervisor',
  IsActive: 'activo',
  TerminatedOn: 'fecha de baja',
  BirthDate: 'fecha de nacimiento',
  WorkWeekCode: 'modalidad semanal',
  Status: 'estatus',
  ReviewComment: 'comentario',
  Name: 'nombre',
}

export function AuditPage() {
  const [entity, setEntity] = useState('')
  const [page, setPage] = useState(1)
  const audit = useAudit({ entity, page })
  const data = audit.data
  const totalPages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1

  return (
    <>
      <PageHeader title="Auditoría" description="Quién cambió qué y cuándo: empleados, sedes, políticas, festivos, incidencias, turnos y kioscos." />
      <Card className="mb-4 p-4">
        <SelectField
          label="Tipo de registro"
          value={entity}
          onChange={(e) => {
            setEntity(e.target.value)
            setPage(1)
          }}
          className="max-w-xs"
        >
          <option value="">Todos</option>
          {Object.entries(entityLabels).map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </SelectField>
      </Card>
      <Card className="overflow-hidden">
        {audit.isPending && <Skeleton className="m-5 h-48" />}
        {audit.isError && <ErrorState message="No se pudo cargar la auditoría." onRetry={() => void audit.refetch()} />}
        {data && data.items.length === 0 && <EmptyState title="Sin cambios registrados" />}
        {data && data.items.length > 0 && (
          <ol className="divide-y divide-slate-100">
            {data.items.map((entry) => {
              const action = actionCopy[entry.action] ?? { label: entry.action, icon: FilePen, tone: 'bg-slate-100 text-slate-700' }
              const Icon = action.icon
              const fields = entry.details?.split(',').map((f) => fieldLabels[f] ?? f).join(', ')
              return (
                <li key={entry.id} className="flex items-start gap-3 px-5 py-3">
                  <span className={`grid size-9 shrink-0 place-items-center rounded-xl ${action.tone}`} aria-hidden="true">
                    <Icon className="size-4" />
                  </span>
                  <div className="min-w-0 flex-1 text-sm">
                    <p className="font-medium text-slate-900">
                      {action.label} de {(entityLabels[entry.entityName] ?? entry.entityName).toLowerCase()}
                      {fields && <span className="font-normal text-slate-500"> · {fields}</span>}
                    </p>
                    <p className="font-mono text-[11px] text-slate-400">
                      {entry.entityId}
                      {entry.ipAddress && ` · IP ${entry.ipAddress}`}
                    </p>
                  </div>
                  <time dateTime={entry.occurredAtUtc} className="shrink-0 text-xs tabular-nums text-slate-500">
                    {new Date(entry.occurredAtUtc).toLocaleString('es-MX', { dateStyle: 'medium', timeStyle: 'short' })}
                  </time>
                </li>
              )
            })}
          </ol>
        )}
        {data && data.total > data.pageSize && (
          <nav aria-label="Paginación" className="flex items-center justify-end gap-2 border-t border-slate-100 px-5 py-3 text-sm">
            <Button variant="secondary" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
              <ChevronLeft className="size-4" aria-hidden="true" />
              Anterior
            </Button>
            <span className="tabular-nums text-slate-500">
              {page} / {totalPages}
            </span>
            <Button variant="secondary" disabled={page >= totalPages} onClick={() => setPage((p) => p + 1)}>
              Siguiente
              <ChevronRight className="size-4" aria-hidden="true" />
            </Button>
          </nav>
        )}
      </Card>
    </>
  )
}
