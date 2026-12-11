import clsx from 'clsx'
import { AlertTriangle, Archive, Brain, Cake, CheckCheck, FileWarning, FolderOpen, Megaphone, PartyPopper, Search, TrendingDown, UserPlus, Users } from 'lucide-react'
import { useEffect, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import {
  documentLabels,
  terminationLabels,
  useArchiveCommunication,
  useCommunications,
  useCreateCommunication,
  useHrDashboard,
  type HrPerson,
  type TerminationReason,
} from '../api/hr'
import { useEmployees } from '../api/queries'
import { EmployeeFileModal } from '../components/EmployeeFileModal'
import { Nom035Admin } from '../components/Nom035'
import { Button, Card, EmptyState, ErrorState, Field, Modal, PageHeader, Skeleton, useToast } from '../components/ui'
import { formatDate } from '../lib/format'

type Tab = 'dashboard' | 'files' | 'communications' | 'nom035'

function Nom035Tab() {
  const dashboard = useHrDashboard()
  return <Nom035Admin activeEmployees={dashboard.data?.activeEmployees ?? 0} />
}

/** Recursos Humanos: tablero, expedientes y comunicados. Cada empresa ve solo a su personal. */
export function HrPage() {
  const [tab, setTab] = useState<Tab>('dashboard')
  const [fileFor, setFileFor] = useState<string | null>(null)

  return (
    <>
      <PageHeader
        eyebrow="Recursos Humanos"
        title="Recursos Humanos"
        description="Expediente digital, documentos con vigencia, movimientos, ingreso y salida, capacitación y comunicados."
      />
      <div className="mb-6 flex flex-wrap gap-2" role="tablist" aria-label="Secciones de RH">
        {(
          [
            { id: 'dashboard', label: 'Tablero', icon: TrendingDown },
            { id: 'files', label: 'Expedientes', icon: FolderOpen },
            { id: 'communications', label: 'Comunicados', icon: Megaphone },
            { id: 'nom035', label: 'NOM-035', icon: Brain },
          ] as const
        ).map((t) => (
          <button
            key={t.id}
            type="button"
            role="tab"
            aria-selected={tab === t.id}
            onClick={() => setTab(t.id)}
            className={clsx(
              'inline-flex items-center gap-2 rounded-xl px-4 py-2 text-sm font-semibold transition-colors',
              tab === t.id ? 'bg-brand-900 text-white shadow-lift' : 'bg-white text-slate-600 ring-1 ring-slate-200 hover:bg-slate-50',
            )}
          >
            <t.icon className="size-4" aria-hidden="true" />
            {t.label}
          </button>
        ))}
      </div>

      {tab === 'dashboard' && <HrDashboardTab onOpen={setFileFor} />}
      {tab === 'files' && <FilesTab onOpen={setFileFor} />}
      {tab === 'communications' && <CommunicationsTab />}
      {tab === 'nom035' && <Nom035Tab />}

      <EmployeeFileModal employeeId={fileFor} onClose={() => setFileFor(null)} />
    </>
  )
}

function HrDashboardTab({ onOpen }: { onOpen: (id: string) => void }) {
  const dashboard = useHrDashboard()
  const data = dashboard.data
  if (dashboard.isError) return <ErrorState message="No se pudo cargar el tablero de RH." onRetry={() => void dashboard.refetch()} />
  if (!data) return <Skeleton className="h-96 w-full" />

  const kpis = [
    { label: 'Plantilla activa', value: data.activeEmployees, tone: 'from-brand-900 to-brand-700' },
    { label: 'Altas del mes', value: data.hiresThisMonth, tone: 'from-emerald-600 to-teal-500' },
    { label: 'Bajas del mes', value: data.terminationsThisMonth, tone: 'from-rose-600 to-red-500' },
    { label: 'Rotación 12 meses', value: `${data.turnoverPercent12Months} %`, tone: 'from-amber-500 to-orange-500' },
    { label: 'Antigüedad promedio', value: `${data.averageSeniorityYears} años`, tone: 'from-indigo-600 to-violet-500' },
  ]
  const pending = [
    { label: 'Expedientes incompletos', value: data.profilesIncomplete, icon: FolderOpen },
    { label: 'Documentos vencidos', value: data.documentsExpired, icon: FileWarning },
    { label: 'Documentos por vencer (30 días)', value: data.documentsExpiringSoon, icon: AlertTriangle },
    { label: 'Contratos por terminar', value: data.contractsEndingSoon, icon: AlertTriangle },
    { label: 'Capacitaciones por vencer', value: data.trainingsExpiringSoon, icon: AlertTriangle },
    { label: 'Tareas de ingreso pendientes', value: data.pendingOnboardingTasks, icon: UserPlus },
    { label: 'Tareas de salida pendientes', value: data.pendingOffboardingTasks, icon: CheckCheck },
  ]

  return (
    <div className="space-y-6">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
        {kpis.map((k, i) => (
          <div key={k.label} className={clsx('animate-fade-up rounded-2xl bg-gradient-to-br p-4 text-white shadow-lift', k.tone)} style={{ animationDelay: `${i * 60}ms` }}>
            <p className="text-xs text-white/75">{k.label}</p>
            <p className="mt-1 text-2xl font-extrabold tabular-nums">{k.value}</p>
          </div>
        ))}
      </div>

      <div className="grid gap-4 lg:grid-cols-3">
        <Card className="p-5 lg:col-span-1">
          <h2 className="mb-3 text-sm font-semibold text-brand-900">Pendientes</h2>
          <ul className="space-y-2">
            {pending.map((p) => (
              <li key={p.label} className="flex items-center justify-between gap-3 text-sm">
                <span className="flex items-center gap-2 text-slate-600">
                  <p.icon className={clsx('size-4', p.value > 0 ? 'text-amber-600' : 'text-slate-400')} aria-hidden="true" />
                  {p.label}
                </span>
                <span className={clsx('rounded-full px-2 py-0.5 text-xs font-bold tabular-nums', p.value > 0 ? 'bg-amber-100 text-amber-800' : 'bg-slate-100 text-slate-500')}>
                  {p.value}
                </span>
              </li>
            ))}
          </ul>
        </Card>
        <Bars title="Plantilla por área" rows={data.byDepartment} />
        <Bars title="Antigüedad" rows={data.bySeniority} />
      </div>

      <div className="grid gap-4 lg:grid-cols-3">
        <PeopleList title="Cumpleaños (30 días)" icon={Cake} people={data.upcomingBirthdays} suffix={(p) => `cumple ${p.years}`} onOpen={onOpen} />
        <PeopleList title="Aniversarios (30 días)" icon={PartyPopper} people={data.upcomingAnniversaries} suffix={(p) => `${p.years} ${p.years === 1 ? 'año' : 'años'}`} onOpen={onOpen} />
        <PeopleList title="Contratos por terminar" icon={AlertTriangle} people={data.contractsEnding} suffix={() => 'termina'} onOpen={onOpen} />
      </div>

      <div className="grid gap-4 lg:grid-cols-2">
        <Card className="p-5">
          <h2 className="mb-3 text-sm font-semibold text-brand-900">Documentos vencidos o por vencer</h2>
          {data.documentAlerts.length === 0 ? (
            <p className="text-sm text-slate-500">Todo en orden.</p>
          ) : (
            <ul className="divide-y divide-slate-100">
              {data.documentAlerts.map((d) => (
                <li key={d.documentId} className="flex items-center justify-between gap-3 py-2 text-sm">
                  <button type="button" className="min-w-0 truncate text-left font-medium text-slate-800 hover:text-accent-700" onClick={() => onOpen(d.employeeId)}>
                    {d.employeeName} · {documentLabels[d.type]}
                  </button>
                  <span className={clsx('shrink-0 rounded-full px-2 py-0.5 text-xs font-semibold', d.status === 'Expired' ? 'bg-red-100 text-red-700' : 'bg-amber-100 text-amber-800')}>
                    {d.status === 'Expired' ? 'Venció' : 'Vence'} {formatDate(d.expiresOn)}
                  </span>
                </li>
              ))}
            </ul>
          )}
        </Card>
        <Bars
          title={`Causas de baja (12 meses · ${data.terminations12Months})`}
          rows={data.terminationReasons.map((r) => ({ label: terminationLabels[r.label as TerminationReason] ?? r.label, count: r.count }))}
        />
      </div>
    </div>
  )
}

function Bars({ title, rows }: { title: string; rows: { label: string; count: number }[] }) {
  const max = Math.max(1, ...rows.map((r) => r.count))
  return (
    <Card className="p-5">
      <h2 className="mb-3 text-sm font-semibold text-brand-900">{title}</h2>
      {rows.length === 0 ? (
        <p className="text-sm text-slate-500">Sin datos.</p>
      ) : (
        <ul className="space-y-2">
          {rows.slice(0, 8).map((r) => (
            <li key={r.label}>
              <div className="flex justify-between text-xs text-slate-600">
                <span className="truncate">{r.label}</span>
                <span className="tabular-nums font-semibold">{r.count}</span>
              </div>
              <div className="mt-1 h-2 overflow-hidden rounded-full bg-slate-100">
                <div className="h-full rounded-full bg-gradient-to-r from-accent-400 to-violet-glow" style={{ width: `${(r.count / max) * 100}%` }} />
              </div>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}

function PeopleList({
  title,
  icon: Icon,
  people,
  suffix,
  onOpen,
}: {
  title: string
  icon: typeof Cake
  people: HrPerson[]
  suffix: (p: HrPerson) => string
  onOpen: (id: string) => void
}) {
  return (
    <Card className="p-5">
      <h2 className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
        <Icon className="size-4 text-accent-600" aria-hidden="true" />
        {title}
      </h2>
      {people.length === 0 ? (
        <p className="text-sm text-slate-500">Nadie en los próximos días.</p>
      ) : (
        <ul className="divide-y divide-slate-100">
          {people.slice(0, 10).map((p) => (
            <li key={`${p.employeeId}-${p.date}`} className="flex items-center justify-between gap-3 py-2 text-sm">
              <button type="button" className="min-w-0 truncate text-left font-medium text-slate-800 hover:text-accent-700" onClick={() => onOpen(p.employeeId)}>
                {p.fullName}
              </button>
              <span className="shrink-0 text-xs text-slate-500">
                {formatDate(p.date, { day: 'numeric', month: 'short' })} · {suffix(p)}
              </span>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}

function FilesTab({ onOpen }: { onOpen: (id: string) => void }) {
  const [search, setSearch] = useState('')
  const [debounced, setDebounced] = useState('')
  const [showInactive, setShowInactive] = useState(false)
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(search.trim()), 300)
    return () => window.clearTimeout(timer)
  }, [search])
  const employees = useEmployees({ q: debounced, active: showInactive ? undefined : true, page: 1, pageSize: 100 })

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-3">
        <label className="relative block min-w-64 flex-1">
          <span className="sr-only">Buscar empleado</span>
          <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-slate-400" aria-hidden="true" />
          <input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Buscar por nombre, número o correo"
            className="h-11 w-full rounded-xl border border-slate-200 bg-white pl-9 pr-3 text-sm outline-none focus:border-accent-500 focus:ring-2 focus:ring-accent-200"
          />
        </label>
        <label className="flex items-center gap-2 text-sm text-slate-600">
          <input type="checkbox" checked={showInactive} onChange={(e) => setShowInactive(e.target.checked)} className="size-4 accent-accent-600" />
          Incluir bajas
        </label>
      </div>
      {employees.isPending && <Skeleton className="h-64 w-full" />}
      {employees.data && employees.data.items.length === 0 && <EmptyState title="Sin resultados" description="No hay empleados que coincidan con la búsqueda." />}
      <ul className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        {employees.data?.items.map((e) => (
          <li key={e.id}>
            <button
              type="button"
              onClick={() => onOpen(e.id)}
              className="flex w-full items-center gap-3 rounded-2xl bg-white p-4 text-left shadow-card ring-1 ring-slate-200/70 transition-all hover:-translate-y-0.5 hover:ring-accent-300"
            >
              <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-gradient-to-br from-brand-900 to-accent-600 text-sm font-bold text-white">
                {e.fullName.slice(0, 1)}
              </span>
              <span className="min-w-0">
                <span className="block truncate font-semibold text-slate-800">{e.fullName}</span>
                <span className="block truncate text-xs text-slate-500">
                  {e.employeeNumber} · {e.jobTitle ?? 'Sin puesto'} {e.isActive ? '' : '· Baja'}
                </span>
              </span>
            </button>
          </li>
        ))}
      </ul>
    </div>
  )
}

function CommunicationsTab() {
  const communications = useCommunications()
  const archive = useArchiveCommunication()
  const toast = useToast()
  const [creating, setCreating] = useState(false)

  return (
    <div className="space-y-4">
      <div className="flex justify-end">
        <Button onClick={() => setCreating(true)}>
          <Megaphone className="size-4" aria-hidden="true" />
          Nuevo comunicado
        </Button>
      </div>
      {communications.isPending && <Skeleton className="h-40 w-full" />}
      {communications.data?.length === 0 && (
        <EmptyState title="Sin comunicados" description="Publica avisos para todo el personal. Les llega como notificación en la app y puedes pedir que confirmen la lectura." />
      )}
      <ul className="space-y-3">
        {communications.data?.map((c) => {
          const percent = c.audience > 0 ? Math.round((c.readers / c.audience) * 100) : 0
          return (
            <li key={c.id}>
              <Card className={clsx('p-5', c.archived && 'opacity-60')}>
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div className="min-w-0">
                    <h3 className="font-bold text-brand-900">{c.title}</h3>
                    <p className="text-xs text-slate-500">
                      {formatDate(c.publishedAtUtc.slice(0, 10), { day: 'numeric', month: 'long', year: 'numeric' })}
                      {c.archived && ' · archivado'}
                    </p>
                  </div>
                  {!c.archived && (
                    <Button
                      variant="ghost"
                      onClick={() =>
                        void archive.mutateAsync(c.id).then(
                          () => toast('success', 'Comunicado archivado.'),
                          () => toast('error', 'No se pudo archivar.'),
                        )
                      }
                    >
                      <Archive className="size-4" aria-hidden="true" />
                      Archivar
                    </Button>
                  )}
                </div>
                <p className="mt-2 whitespace-pre-line text-sm text-slate-700">{c.body}</p>
                {c.requiresAcknowledgement && (
                  <div className="mt-3">
                    <div className="flex justify-between text-xs text-slate-500">
                      <span>Confirmaron lectura</span>
                      <span className="tabular-nums">
                        {c.readers} de {c.audience} ({percent} %)
                      </span>
                    </div>
                    <div className="mt-1 h-2 overflow-hidden rounded-full bg-slate-100">
                      <div className="h-full rounded-full bg-emerald-500" style={{ width: `${percent}%` }} />
                    </div>
                  </div>
                )}
              </Card>
            </li>
          )
        })}
      </ul>
      <Modal open={creating} title="Nuevo comunicado" onClose={() => setCreating(false)}>
        {creating && <CommunicationForm onClose={() => setCreating(false)} />}
      </Modal>
    </div>
  )
}

function CommunicationForm({ onClose }: { onClose: () => void }) {
  const create = useCreateCommunication()
  const toast = useToast()
  const [title, setTitle] = useState('')
  const [body, setBody] = useState('')
  const [ack, setAck] = useState(true)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await create.mutateAsync({ title: title.trim(), body: body.trim(), requiresAcknowledgement: ack })
      toast('success', 'Comunicado publicado y enviado a la app del personal.')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo publicar.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
      <Field label="Título" required maxLength={150} value={title} onChange={(e) => setTitle(e.target.value)} />
      <label className="block text-sm font-medium text-slate-700">
        Mensaje
        <textarea
          required
          maxLength={5000}
          rows={6}
          value={body}
          onChange={(e) => setBody(e.target.value)}
          className="mt-1 w-full rounded-xl border border-slate-200 p-3 text-sm outline-none focus:border-accent-500 focus:ring-2 focus:ring-accent-200"
        />
      </label>
      <label className="flex items-center gap-2 text-sm text-slate-700">
        <input type="checkbox" checked={ack} onChange={(e) => setAck(e.target.checked)} className="size-4 accent-accent-600" />
        Pedir confirmación de lectura
      </label>
      <p className="flex items-center gap-2 text-xs text-slate-500">
        <Users className="size-3.5" aria-hidden="true" />
        Se envía a todo el personal activo de la empresa.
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
        <Button type="submit" loading={create.isPending} disabled={!title.trim() || !body.trim()}>
          Publicar
        </Button>
      </div>
    </form>
  )
}
