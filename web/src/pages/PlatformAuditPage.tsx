import clsx from 'clsx'
import { Download, Globe2, ScrollText, Search, UserRound } from 'lucide-react'
import { useMemo, useState } from 'react'
import { usePlatformAudit } from '../api/queries'
import { TechHero } from '../components/TechHero'
import { Button, Card, EmptyState, ErrorState, Skeleton } from '../components/ui'
import { csvCell, formatRelative } from '../lib/format'
import { useNow } from '../lib/hooks'
import { auditAction, auditActions } from '../lib/platform'

const actionFilters = [{ value: 'all', label: 'Todo' }, ...Object.entries(auditActions).map(([value, look]) => ({ value, label: look.label }))]

/** Agrupa por día local para mostrar la línea de tiempo con separadores. */
function dayKey(iso: string): string {
  const d = new Date(iso)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

export function PlatformAuditPage() {
  const audit = usePlatformAudit(200)
  const now = useNow(60_000)
  const [query, setQuery] = useState('')
  const [action, setAction] = useState('all')

  const filtered = useMemo(() => {
    const text = query.trim().toLowerCase()
    return (audit.data ?? []).filter(
      (e) =>
        (action === 'all' || e.action === action) &&
        (!text || [e.tenantName, e.details, e.actor, e.ipAddress].some((v) => v?.toLowerCase().includes(text))),
    )
  }, [audit.data, query, action])

  const groups = useMemo(() => {
    const map = new Map<string, typeof filtered>()
    for (const entry of filtered) {
      const key = dayKey(entry.occurredAtUtc)
      map.set(key, [...(map.get(key) ?? []), entry])
    }
    return [...map.entries()]
  }, [filtered])

  function exportCsv() {
    const header = ['Fecha', 'Empresa', 'Acción', 'Detalle', 'Usuario', 'IP']
    const lines = filtered.map((e) =>
      [new Date(e.occurredAtUtc).toLocaleString('es-MX'), e.tenantName, auditAction(e.action).label, e.details ?? '', e.actor ?? '', e.ipAddress ?? '']
        .map(csvCell)
        .join(','),
    )
    // BOM para que Excel respete los acentos.
    const blob = new Blob([`\uFEFF${[header.join(','), ...lines].join('\r\n')}`], { type: 'text/csv;charset=utf-8' })
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = `bitacora-plataforma-${dayKey(new Date().toISOString())}.csv`
    link.click()
    URL.revokeObjectURL(url)
  }

  return (
    <div className="space-y-6">
      <TechHero globe={false}>
        <div className="flex flex-wrap items-end justify-between gap-4">
          <div className="max-w-xl">
            <p className="inline-flex items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-[11px] font-semibold uppercase tracking-[0.2em] text-accent-400">
              <ScrollText className="size-3.5" aria-hidden="true" />
              Bitácora
            </p>
            <h1 className="mt-3 text-2xl font-extrabold tracking-tight sm:text-3xl">Todo lo que pasa en la plataforma</h1>
            <p className="mt-2 text-sm text-white/70">
              Altas, cambios de nombre, cobros, suspensiones y reactivaciones de empresas, con quién lo hizo y desde dónde.
            </p>
          </div>
          <div className="glass rounded-2xl px-5 py-3 text-right">
            <p className="text-xs text-white/65">Movimientos</p>
            <p className="text-3xl font-extrabold tabular-nums">{audit.data?.length ?? '—'}</p>
          </div>
        </div>
      </TechHero>

      <Card className="p-5">
        <div className="flex flex-wrap items-center gap-3">
          <label className="relative min-w-60 flex-1">
            <span className="sr-only">Buscar en la bitácora</span>
            <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-slate-400" aria-hidden="true" />
            <input
              type="search"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="Empresa, detalle, usuario o IP"
              className="h-10 w-full rounded-xl border border-slate-300 bg-slate-50 pl-9 pr-3 text-sm text-slate-900 placeholder:text-slate-400 focus:border-accent-500 focus:bg-white focus:outline-none focus:ring-4 focus:ring-accent-500/15"
            />
          </label>
          <Button variant="secondary" onClick={exportCsv} disabled={filtered.length === 0}>
            <Download className="size-4" aria-hidden="true" />
            Exportar CSV
          </Button>
        </div>
        <div role="radiogroup" aria-label="Filtrar por acción" className="mt-3 flex flex-wrap gap-2">
          {actionFilters.map((f) => (
            <button
              key={f.value}
              type="button"
              role="radio"
              aria-checked={action === f.value}
              onClick={() => setAction(f.value)}
              className={clsx(
                'rounded-full px-3 py-1.5 text-xs font-semibold transition-all',
                action === f.value ? 'bg-brand-900 text-white shadow' : 'bg-slate-100 text-slate-600 hover:bg-slate-200',
              )}
            >
              {f.label}
            </button>
          ))}
        </div>
      </Card>

      {audit.isPending && <Skeleton className="h-64 w-full" />}
      {audit.isError && (
        <Card>
          <ErrorState message="No se pudo cargar la bitácora." onRetry={() => void audit.refetch()} />
        </Card>
      )}
      {audit.data && filtered.length === 0 && (
        <Card>
          <EmptyState title="Sin movimientos" description={audit.data.length === 0 ? 'Aún no hay acciones registradas.' : 'Nada coincide con la búsqueda.'} />
        </Card>
      )}

      {groups.map(([day, entries]) => (
        <section key={day} aria-label={day}>
          <h2 className="mb-3 flex items-center gap-3 text-xs font-semibold uppercase tracking-wider text-slate-500">
            {new Date(`${day}T12:00:00`).toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })}
            <span className="h-px flex-1 bg-gradient-to-r from-slate-200 to-transparent" aria-hidden="true" />
          </h2>
          <ol className="relative space-y-3 border-l border-slate-200 pl-6">
            {entries.map((entry, i) => {
              const look = auditAction(entry.action)
              const Icon = look.icon
              return (
                <li key={entry.id} className="relative animate-fade-up" style={{ animationDelay: `${Math.min(i, 10) * 40}ms` }}>
                  <span className={clsx('absolute -left-[2.35rem] top-3 grid size-7 place-items-center rounded-full ring-4 ring-slate-50', look.tone)}>
                    <Icon className="size-3.5" aria-hidden="true" />
                  </span>
                  <Card className="p-4">
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <div className="min-w-0">
                        <p className="font-semibold text-brand-900">
                          {look.label} · <span className="text-slate-700">{entry.tenantName}</span>
                        </p>
                        {entry.details && <p className="mt-0.5 break-words text-sm text-slate-600">{entry.details}</p>}
                      </div>
                      <time dateTime={entry.occurredAtUtc} className="shrink-0 text-xs text-slate-500" title={new Date(entry.occurredAtUtc).toLocaleString('es-MX')}>
                        {new Date(entry.occurredAtUtc).toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit' })} · {formatRelative(entry.occurredAtUtc, now)}
                      </time>
                    </div>
                    <p className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs text-slate-500">
                      <span className="inline-flex items-center gap-1">
                        <UserRound className="size-3.5" aria-hidden="true" />
                        {entry.actor ?? 'Sistema'}
                      </span>
                      {entry.ipAddress && (
                        <span className="inline-flex items-center gap-1 font-mono">
                          <Globe2 className="size-3.5" aria-hidden="true" />
                          {entry.ipAddress}
                        </span>
                      )}
                    </p>
                  </Card>
                </li>
              )
            })}
          </ol>
        </section>
      ))}
    </div>
  )
}
