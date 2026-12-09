import clsx from 'clsx'
import { Activity, Cpu, Database, GitBranch, Lock, RefreshCw, Server, ShieldCheck } from 'lucide-react'
import { useEffect, useMemo, useState, type ComponentType, type ReactNode } from 'react'
import { usePlatformActivity, useSystemHealth } from '../api/queries'
import { Sparkline } from '../components/charts'
import { StatusDot, TechHero } from '../components/TechHero'
import { Button, Card, ErrorState, SectionTitle, Skeleton } from '../components/ui'
import { formatBytes, formatDate, formatRelative, formatUptime } from '../lib/format'
import { useNow } from '../lib/hooks'
import { sealStatus, tenantHealth, tenantHealthLook, type TenantHealth } from '../lib/platform'

const LATENCY_SAMPLES = 24

/** Guarda las últimas mediciones de latencia (una por cada actualización de la salud). */
function useLatencyHistory(latency: number | undefined, at: number) {
  const [samples, setSamples] = useState<number[]>([])
  useEffect(() => {
    if (latency === undefined || at === 0) return
    setSamples((current) => [...current, latency].slice(-LATENCY_SAMPLES))
  }, [latency, at])
  return samples
}

function Fact({ label, value, mono }: { label: string; value: ReactNode; mono?: boolean }) {
  return (
    <div className="flex items-baseline justify-between gap-3 border-b border-slate-100 py-2 last:border-0">
      <dt className="text-sm text-slate-500">{label}</dt>
      <dd className={clsx('min-w-0 truncate text-right text-sm font-semibold text-slate-800', mono && 'font-mono text-xs')}>{value}</dd>
    </div>
  )
}

function HealthCard({ icon, title, tone, children }: { icon: ComponentType<{ className?: string }>; title: string; tone: 'ok' | 'warn' | 'down'; children: ReactNode }) {
  return (
    <Card className="p-5">
      <SectionTitle
        icon={icon}
        title={title}
        action={
          <span className="inline-flex items-center gap-1.5 text-xs font-medium text-slate-500">
            <StatusDot tone={tone} />
            {tone === 'ok' ? 'Correcto' : tone === 'warn' ? 'Revisar' : 'Falla'}
          </span>
        }
      />
      <dl>{children}</dl>
    </Card>
  )
}

const filters: { value: TenantHealth | 'all'; label: string }[] = [
  { value: 'all', label: 'Todas' },
  { value: 'active', label: 'En uso' },
  { value: 'idle', label: 'Sin actividad' },
  { value: 'new', label: 'Sin registros' },
  { value: 'suspended', label: 'Suspendidas' },
]

export function PlatformMonitorPage() {
  const health = useSystemHealth()
  const activity = usePlatformActivity()
  const now = useNow(30_000)
  const [filter, setFilter] = useState<TenantHealth | 'all'>('all')
  const h = health.data
  const latencies = useLatencyHistory(h?.databaseLatencyMs, health.dataUpdatedAt)

  const rows = useMemo(
    () => (activity.data?.tenants ?? []).map((t) => ({ ...t, health: tenantHealth(t, now.getTime()) })),
    [activity.data, now],
  )
  const visible = filter === 'all' ? rows : rows.filter((r) => r.health === filter)
  const counts = rows.reduce<Record<string, number>>((acc, r) => ({ ...acc, [r.health]: (acc[r.health] ?? 0) + 1 }), {})

  const dbTone = !h ? 'warn' : !h.databaseOnline ? 'down' : h.databaseLatencyMs > 250 ? 'warn' : 'ok'
  const migrationTone = !h ? 'warn' : h.pendingMigrations > 0 ? 'warn' : 'ok'
  const rlsTone = !h ? 'warn' : h.tablesWithForcedRls > 0 ? 'ok' : 'down'
  const overall = health.isError || dbTone === 'down' || rlsTone === 'down' ? 'down' : dbTone === 'warn' || migrationTone === 'warn' ? 'warn' : 'ok'
  const uptime = h ? formatUptime(new Date(h.serverTimeUtc).getTime() - new Date(h.startedAtUtc).getTime()) : '—'
  const lastLatency = latencies[latencies.length - 1]

  return (
    <div className="space-y-6">
      <TechHero>
        <div className="flex flex-wrap items-start justify-between gap-6">
          <div className="max-w-xl">
            <p className="inline-flex items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-[11px] font-semibold uppercase tracking-[0.2em] text-accent-400">
              <Activity className="size-3.5" aria-hidden="true" />
              Monitoreo
            </p>
            <h1 className="mt-3 flex items-center gap-3 text-2xl font-extrabold tracking-tight sm:text-3xl">
              <StatusDot tone={overall} className="size-3" />
              {overall === 'ok' ? 'Todos los sistemas operan con normalidad' : overall === 'warn' ? 'El servicio opera con avisos' : 'Hay una falla en el servicio'}
            </h1>
            <p className="mt-2 text-sm text-white/70">
              Base de datos, migraciones, aislamiento por empresa y servidor. Se revisa solo cada 15 segundos.
            </p>
          </div>
          <Button variant="secondary" onClick={() => void Promise.all([health.refetch(), activity.refetch()])} loading={health.isFetching} className="bg-white/10 text-white ring-1 ring-white/20 hover:bg-white/20">
            <RefreshCw className="size-4" aria-hidden="true" />
            Revisar ahora
          </Button>
        </div>

        <dl className="mt-8 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <div className="glass rounded-2xl p-4">
            <dt className="text-xs text-white/65">Latencia de la base</dt>
            <dd className="mt-1 font-mono text-2xl font-bold tabular-nums">{lastLatency !== undefined ? `${lastLatency} ms` : '—'}</dd>
            <div className="mt-2">
              <Sparkline values={latencies.length > 1 ? latencies : [0, 0]} label="Latencia de las últimas mediciones" height={28} />
            </div>
          </div>
          <div className="glass rounded-2xl p-4">
            <dt className="text-xs text-white/65">Tiempo encendido</dt>
            <dd className="mt-1 text-2xl font-bold tabular-nums">{uptime}</dd>
            <p className="mt-2 text-xs text-white/60">Versión {h?.version ?? '—'}</p>
          </div>
          <div className="glass rounded-2xl p-4">
            <dt className="text-xs text-white/65">Tablas con aislamiento forzado</dt>
            <dd className="mt-1 text-2xl font-bold tabular-nums">{h?.tablesWithForcedRls ?? '—'}</dd>
            <p className="mt-2 text-xs text-white/60">Row-Level Security de PostgreSQL</p>
          </div>
          <div className="glass rounded-2xl p-4">
            <dt className="text-xs text-white/65">Sesiones abiertas</dt>
            <dd className="mt-1 text-2xl font-bold tabular-nums">{activity.data?.activeSessions ?? '—'}</dd>
            <p className="mt-2 text-xs text-white/60">{activity.data ? `${activity.data.usersWithAccess} personas con acceso` : '—'}</p>
          </div>
        </dl>
      </TechHero>

      {health.isError && (
        <Card>
          <ErrorState message="No se pudo consultar la salud del sistema." onRetry={() => void health.refetch()} />
        </Card>
      )}

      {!h && !health.isError ? (
        <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
          {[0, 1, 2, 3].map((i) => (
            <Skeleton key={i} className="h-56 w-full" />
          ))}
        </div>
      ) : (
        h && (
          <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
            <HealthCard icon={Database} title="Base de datos" tone={dbTone}>
              <Fact label="Estado" value={h.databaseOnline ? 'En línea' : 'Sin conexión'} />
              <Fact label="Latencia" value={`${h.databaseLatencyMs} ms`} />
              <Fact label="Motor" value={h.databaseVersion ?? '—'} />
              <Fact label="Tamaño" value={formatBytes(h.databaseSizeBytes)} />
            </HealthCard>
            <HealthCard icon={GitBranch} title="Migraciones" tone={migrationTone}>
              <Fact label="Aplicadas" value={h.appliedMigrations} />
              <Fact label="Pendientes" value={h.pendingMigrations} />
              <Fact label="Última" value={h.lastMigration?.replace(/^\d+_/, '') ?? '—'} mono />
            </HealthCard>
            <HealthCard icon={Lock} title="Seguridad" tone={rlsTone}>
              <Fact label="Aislamiento por empresa" value={h.tablesWithForcedRls > 0 ? 'Activo' : 'Inactivo'} />
              <Fact label="Tablas protegidas" value={h.tablesWithForcedRls} />
              <Fact label="Registros" value="Firmados y sellados" />
            </HealthCard>
            <HealthCard icon={Server} title="Servidor" tone="ok">
              <Fact label="Entorno" value={h.environment} />
              <Fact label="Plataforma" value={h.runtime} />
              <Fact label="Procesadores" value={h.processorCount} />
              <Fact label="Memoria en uso" value={formatBytes(h.workingSetBytes)} />
            </HealthCard>
          </div>
        )
      )}

      <Card className="overflow-hidden">
        <div className="p-5 pb-0">
          <SectionTitle icon={Cpu} title="Uso por empresa" subtitle="Solo totales: la plataforma no ve a las personas ni sus registros." />
          <div role="radiogroup" aria-label="Filtrar empresas" className="flex flex-wrap gap-2 pb-4">
            {filters.map((f) => (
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
                <span className="ml-1.5 tabular-nums opacity-70">{f.value === 'all' ? rows.length : (counts[f.value] ?? 0)}</span>
              </button>
            ))}
          </div>
        </div>

        {activity.isPending ? (
          <Skeleton className="m-5 h-40" />
        ) : activity.isError ? (
          <ErrorState message="No se pudo cargar el uso por empresa." onRetry={() => void activity.refetch()} />
        ) : visible.length === 0 ? (
          <p className="px-5 pb-6 text-sm text-slate-500">No hay empresas con este filtro.</p>
        ) : (
          <div className="scroll-slim overflow-x-auto">
            <table className="w-full min-w-[56rem] text-sm">
              <thead className="bg-slate-50 text-left text-xs uppercase tracking-wide text-slate-500">
                <tr>
                  <th scope="col" className="px-5 py-3 font-semibold">Empresa</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">Empleados</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">Con acceso</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">Sesiones</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">24 h</th>
                  <th scope="col" className="px-3 py-3 text-right font-semibold">7 días</th>
                  <th scope="col" className="px-3 py-3 font-semibold">Último registro</th>
                  <th scope="col" className="px-5 py-3 font-semibold">Sello de integridad</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {visible.map((t, i) => {
                  const look = tenantHealthLook[t.health]
                  const seal = sealStatus(t.lastSealDate, now)
                  return (
                    <tr key={t.tenantId} className="animate-fade-up transition-colors hover:bg-slate-50" style={{ animationDelay: `${Math.min(i, 12) * 35}ms` }}>
                      <td className="px-5 py-3">
                        <p className="font-semibold text-slate-800">{t.tenantName}</p>
                        <span className={clsx('mt-1 inline-flex items-center gap-1.5 rounded-full px-2 py-0.5 text-[11px] font-semibold', look.chip)}>
                          <StatusDot tone={look.dot} className="size-2" />
                          {look.label}
                        </span>
                      </td>
                      <td className="px-3 py-3 text-right tabular-nums text-slate-700">{t.activeEmployees}</td>
                      <td className="px-3 py-3 text-right tabular-nums text-slate-700">{t.usersWithAccess}</td>
                      <td className="px-3 py-3 text-right tabular-nums text-slate-700">{t.activeSessions}</td>
                      <td className="px-3 py-3 text-right font-semibold tabular-nums text-brand-900">{t.events24Hours}</td>
                      <td className="px-3 py-3 text-right font-semibold tabular-nums text-brand-900">{t.events7Days}</td>
                      <td className="px-3 py-3 text-slate-600" title={t.lastEventUtc ? new Date(t.lastEventUtc).toLocaleString('es-MX') : undefined}>
                        {formatRelative(t.lastEventUtc, now)}
                      </td>
                      <td className="px-5 py-3">
                        <span
                          className={clsx(
                            'inline-flex items-center gap-1.5 text-xs font-medium',
                            seal === 'ok' ? 'text-emerald-700' : seal === 'late' ? 'text-amber-700' : 'text-slate-500',
                          )}
                        >
                          <ShieldCheck className="size-4" aria-hidden="true" />
                          {seal === 'none' ? 'Sin sellos' : `${seal === 'ok' ? 'Al día' : 'Atrasado'} · ${formatDate(t.lastSealDate ?? '', { day: 'numeric', month: 'short' })}`}
                        </span>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  )
}
