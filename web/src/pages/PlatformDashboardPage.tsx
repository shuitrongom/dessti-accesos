import clsx from 'clsx'
import {
  Activity,
  ArrowUpRight,
  BadgeDollarSign,
  BellRing,
  Building2,
  CalendarClock,
  CheckCircle2,
  Receipt,
  Wallet,
  Database,
  Infinity as InfinityIcon,
  PauseCircle,
  Radio,
  ScrollText,
  ShieldCheck,
  Users,
} from 'lucide-react'
import { useEffect, useState } from 'react'
import { Link, useLocation } from 'react-router'
import { usePlatformActivity, usePlatformAlerts, usePlatformAudit, usePlatformOverview, useSystemHealth } from '../api/queries'
import type { BillingCycle } from '../api/types'
import { AreaChart, Donut, MeterRow, SimpleBars } from '../components/charts'
import { StatusDot, TechHero } from '../components/TechHero'
import { Card, ErrorState, Kpi, SectionTitle as CardTitle, Skeleton } from '../components/ui'
import { useAuth } from '../auth/AuthContext'
import { billingCycleLabels, formatDate, formatMoney, formatMoneyCompact, formatRelative, greeting } from '../lib/format'
import { useCountUp, useNow } from '../lib/hooks'
import { alertIcons, alertTone, auditAction, tenantHealth, tenantHealthLook } from '../lib/platform'

const cycleColor: Record<BillingCycle, string> = {
  Monthly: '#3b82f6',
  Quarterly: '#8b5cf6',
  Semiannual: '#06b6d4',
  Annual: '#f59e0b',
  Lifetime: '#ec4899',
}

/** Avisos automáticos: saldos, cobros próximos, planes llenos, empresas sin actividad, sellos atrasados. */
function SectionAlerts() {
  const alerts = usePlatformAlerts()
  const [showAll, setShowAll] = useState(false)
  const list = alerts.data ?? []
  const visible = showAll ? list : list.slice(0, 6)
  const urgent = list.filter((a) => a.severity === 'Critical').length

  return (
    <>
      <CardTitle
        icon={BellRing}
        title="Avisos"
        subtitle={alerts.data ? (list.length === 0 ? 'Todo en orden.' : `${list.length} avisos · ${urgent} urgentes`) : 'Revisando la plataforma…'}
        action={
          list.length > 6 ? (
            <button type="button" onClick={() => setShowAll((v) => !v)} className="text-sm font-medium text-accent-700 hover:underline">
              {showAll ? 'Ver menos' : `Ver los ${list.length}`}
            </button>
          ) : undefined
        }
      />
      {alerts.isPending ? (
        <Skeleton className="h-24 w-full" />
      ) : alerts.isError ? (
        <ErrorState message="No se pudieron calcular los avisos." onRetry={() => void alerts.refetch()} />
      ) : list.length === 0 ? (
        <div className="flex items-center gap-3 rounded-2xl bg-emerald-50 p-4 text-sm text-emerald-800 ring-1 ring-emerald-200">
          <CheckCircle2 className="size-5 shrink-0" aria-hidden="true" />
          Sin saldos vencidos, planes llenos ni empresas inactivas. Todo marcha bien.
        </div>
      ) : (
        <ul className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
          {visible.map((a, i) => {
            const Icon = alertIcons[a.kind] ?? BellRing
            const tone = alertTone[a.severity]
            return (
              <li
                key={`${a.kind}-${a.tenantId ?? 'global'}`}
                className={clsx('flex animate-fade-up items-start gap-3 rounded-2xl bg-white p-3 ring-1 transition-all hover:-translate-y-0.5 hover:shadow-card', tone.ring)}
                style={{ animationDelay: `${Math.min(i, 9) * 45}ms` }}
              >
                <span className={clsx('grid size-9 shrink-0 place-items-center rounded-xl', tone.chip)}>
                  <Icon className="size-4" aria-hidden="true" />
                </span>
                <div className="min-w-0">
                  <p className="flex flex-wrap items-center gap-1.5 text-sm font-semibold text-slate-800">
                    {a.title}
                    <span className={clsx('rounded-full px-1.5 py-0.5 text-[10px] font-bold uppercase tracking-wide', tone.chip)}>{tone.label}</span>
                  </p>
                  {a.tenantName && <p className="truncate text-xs font-medium text-slate-600">{a.tenantName}</p>}
                  <p className="text-xs text-slate-500">{a.detail}</p>
                </div>
              </li>
            )
          })}
        </ul>
      )}
    </>
  )
}

export function PlatformDashboardPage() {
  const location = useLocation()
  // La campana lleva a #avisos: se desplaza hasta la sección cuando la página ya pintó.
  useEffect(() => {
    if (location.hash !== '#avisos') return
    const timer = window.setTimeout(() => document.getElementById('avisos')?.scrollIntoView({ behavior: 'smooth', block: 'start' }), 150)
    return () => window.clearTimeout(timer)
  }, [location.hash, location.key])
  const { user } = useAuth()
  const overview = usePlatformOverview()
  const activity = usePlatformActivity()
  const health = useSystemHealth()
  const audit = usePlatformAudit(6)
  const now = useNow(1000)
  const data = overview.data
  const animatedMrr = useCountUp(data?.monthlyRecurringRevenue ?? 0, 1200)

  if (overview.isError) {
    return (
      <Card>
        <ErrorState message="No se pudo cargar el panel de la plataforma." onRetry={() => void overview.refetch()} />
      </Card>
    )
  }

  const currency = data?.currency ?? 'MXN'
  const recurringTenants = data?.byCycle.filter((c) => c.cycle !== 'Lifetime').reduce((sum, c) => sum + c.tenants, 0) ?? 0
  const h = health.data
  const systemTone = health.isError || (h && !h.databaseOnline) ? 'down' : h && (h.pendingMigrations > 0 || h.databaseLatencyMs > 250) ? 'warn' : 'ok'
  const systemLabel = systemTone === 'down' ? 'Servicio con fallas' : systemTone === 'warn' ? 'Servicio con avisos' : 'Todos los sistemas operan'
  const topTenants = activity.data?.tenants.slice(0, 6) ?? []
  const maxEvents = Math.max(1, ...topTenants.map((t) => t.events7Days))
  const name = user?.fullName?.trim() || 'equipo Dess-Ti'

  return (
    <div className="space-y-6">
      <TechHero>
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <p className="inline-flex items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-[11px] font-semibold uppercase tracking-[0.2em] text-accent-400">
              <Radio className="size-3.5" aria-hidden="true" />
              Centro de mando
            </p>
            <h1 className="mt-3 text-2xl font-extrabold tracking-tight sm:text-3xl">
              {greeting(now)}, <span className="text-gradient">{name}</span>
            </h1>
            <p className="mt-1 text-sm capitalize text-white/70">{now.toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })}</p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Link to="/plataforma/monitoreo" className="glass inline-flex items-center gap-2 rounded-full px-3 py-1.5 text-xs font-medium text-white/85 transition-colors hover:bg-white/15">
              <StatusDot tone={systemTone} />
              {systemLabel}
              {h?.databaseOnline && <span className="font-mono text-white/60">{h.databaseLatencyMs} ms</span>}
            </Link>
            <span className="glass rounded-full px-3 py-1.5 font-mono text-xs tabular-nums text-white/85">
              {now.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false })}
            </span>
          </div>
        </div>

        <div className="mt-8 max-w-3xl">
          <p className="text-sm font-medium text-white/70">Ingreso recurrente mensual</p>
          {data ? (
            <p className="mt-1 text-5xl font-extrabold tracking-tight tabular-nums sm:text-6xl" aria-label={formatMoney(data.monthlyRecurringRevenue, currency)}>
              {formatMoney(Math.round(animatedMrr), currency)}
            </p>
          ) : (
            <Skeleton className="mt-3 h-14 w-72 bg-white/20" />
          )}
          <p className="mt-2 max-w-xl text-sm text-white/65">
            Suma de los cobros de empresas activas, expresados por mes. Los pagos de por vida se muestran aparte.
          </p>

          <dl className="mt-6 grid gap-3 sm:grid-cols-3">
            {[
              ['Proyección anual', data ? formatMoneyCompact(data.annualRecurringRevenue, currency) : '—'],
              ['Por cobrar en 30 días', data ? formatMoneyCompact(data.expectedNext30Days, currency) : '—'],
              ['Pagos únicos (de por vida)', data ? formatMoneyCompact(data.lifetimeRevenue, currency) : '—'],
            ].map(([label, value], i) => (
              <div key={label} className="glass animate-fade-up rounded-2xl p-4 transition-colors hover:bg-white/12" style={{ animationDelay: `${120 + i * 90}ms` }}>
                <dt className="text-xs text-white/65">{label}</dt>
                <dd className="mt-1 text-2xl font-bold tabular-nums">{value}</dd>
              </div>
            ))}
          </dl>
        </div>
      </TechHero>

      <section id="avisos" className="scroll-mt-24">
        <Card className="p-5">
          <SectionAlerts />
        </Card>
      </section>

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <Kpi
          label="Cobrado en 30 días"
          value={data ? formatMoneyCompact(data.collectedLast30Days, currency) : '—'}
          hint="Pagos registrados"
          icon={<BadgeDollarSign className="size-5" />}
          tone="good"
        />
        <Kpi
          label="Por cobrar (saldos)"
          value={data ? formatMoneyCompact(data.outstandingBalance, currency) : '—'}
          hint={data ? `${data.tenantsWithBalance} ${data.tenantsWithBalance === 1 ? 'empresa debe' : 'empresas deben'}` : undefined}
          icon={<Wallet className="size-5" />}
          tone={data && data.outstandingBalance > 0 ? 'bad' : 'brand'}
        />
        <Kpi
          label="Promedio por empresa"
          value={data && data.activeTenants > 0 ? formatMoneyCompact(data.monthlyRecurringRevenue / data.activeTenants, currency) : '—'}
          hint="Ingreso recurrente al mes"
          icon={<CalendarClock className="size-5" />}
          tone="violet"
        />
        <Kpi
          label="Próximos 30 días"
          value={data ? formatMoneyCompact(data.expectedNext30Days, currency) : '—'}
          hint={data ? `${data.upcomingCharges.length} cobros programados` : undefined}
          icon={<Receipt className="size-5" />}
          tone="brand"
        />
      </div>

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <Kpi label="Empresas activas" value={data?.activeTenants ?? '—'} hint={data ? `${data.tenants} en total` : undefined} icon={<Building2 className="size-5" />} tone="good" />
        <Kpi
          label="Suspendidas"
          value={data?.suspendedTenants ?? '—'}
          icon={<PauseCircle className="size-5" />}
          tone={data && data.suspendedTenants > 0 ? 'warn' : 'brand'}
        />
        <Kpi
          label="Empleados en la plataforma"
          value={data?.activeEmployees ?? '—'}
          hint={activity.data ? `${activity.data.usersWithAccess} con acceso al sistema` : undefined}
          icon={<Users className="size-5" />}
          tone="violet"
        />
        <Kpi label="Con cobro recurrente" value={data ? recurringTenants : '—'} icon={<InfinityIcon className="size-5" />} tone="brand" />
      </div>

      <div className="grid gap-6 lg:grid-cols-3">
        <Card className="p-5 lg:col-span-2">
          <CardTitle icon={Activity} title="Registros en la plataforma" subtitle="Entradas, comidas y salidas de todas las empresas, últimos 14 días." />
          {activity.data ? (
            <AreaChart
              caption="Registros de acceso por día en los últimos 14 días"
              data={activity.data.daily.map((d) => ({
                label: formatDate(d.date, { day: 'numeric', month: 'short' }),
                value: d.events,
                title: `${formatDate(d.date, { weekday: 'long', day: 'numeric', month: 'long' })}: ${d.events} registros`,
              }))}
            />
          ) : (
            <Skeleton className="h-44 w-full" />
          )}
        </Card>

        <Card className="p-5">
          <CardTitle icon={Radio} title="Pulso en vivo" subtitle="Se actualiza cada minuto." />
          <ul className="space-y-3">
            {[
              { label: 'Registros en 24 h', value: activity.data?.events24Hours, tone: 'from-accent-400 to-accent-600' },
              { label: 'Registros en 7 días', value: activity.data?.events7Days, tone: 'from-violet-glow to-sky-500' },
              { label: 'Personas con sesión abierta', value: activity.data?.activeSessions, tone: 'from-emerald-400 to-teal-500' },
            ].map((item) => (
              <li key={item.label} className="flex items-center gap-3 rounded-2xl bg-slate-50 p-3 ring-1 ring-slate-200/70">
                <span className={clsx('h-10 w-1.5 rounded-full bg-gradient-to-b', item.tone)} aria-hidden="true" />
                <div className="min-w-0 flex-1">
                  <p className="text-xs text-slate-500">{item.label}</p>
                  <p className="text-2xl font-extrabold tabular-nums text-brand-900">{item.value ?? '—'}</p>
                </div>
              </li>
            ))}
          </ul>
        </Card>
      </div>

      <div className="grid gap-6 lg:grid-cols-2">
        <Card className="p-5">
          <CardTitle icon={Building2} title="Altas de empresas" subtitle="Últimos 12 meses." />
          {data ? (
            <SimpleBars
              caption="Empresas dadas de alta por mes en los últimos 12 meses"
              data={data.signupsByMonth.map((m) => ({
                label: formatDate(`${m.month}-01`, { month: 'short' }).replace('.', ''),
                value: m.count,
                title: `${formatDate(`${m.month}-01`, { month: 'long', year: 'numeric' })}: ${m.count} ${m.count === 1 ? 'empresa' : 'empresas'}`,
              }))}
            />
          ) : (
            <Skeleton className="h-36 w-full" />
          )}
        </Card>

        <Card className="p-5">
          <CardTitle icon={InfinityIcon} title="Esquemas de cobro" subtitle="Empresas activas y su aporte mensual." />
          {data ? (
            <div className="grid items-center gap-6 sm:grid-cols-[auto_1fr]">
              <Donut
                size={150}
                thickness={16}
                caption="Empresas activas por esquema de cobro"
                segments={data.byCycle.map((c) => ({ label: billingCycleLabels[c.cycle], value: c.tenants, color: cycleColor[c.cycle] }))}
                center={
                  <div>
                    <p className="text-2xl font-extrabold tabular-nums text-brand-900">{data.activeTenants}</p>
                    <p className="text-[11px] text-slate-500">activas</p>
                  </div>
                }
              />
              <div className="space-y-3">
                {data.byCycle.map((c) => (
                  <MeterRow
                    key={c.cycle}
                    label={billingCycleLabels[c.cycle]}
                    value={c.tenants}
                    total={data.activeTenants}
                    color={cycleColor[c.cycle]}
                    trailing={c.cycle === 'Lifetime' ? `${c.tenants} · único` : `${c.tenants} · ${formatMoney(c.monthlyRecurring, currency)}/mes`}
                  />
                ))}
              </div>
            </div>
          ) : (
            <Skeleton className="h-36 w-full" />
          )}
        </Card>
      </div>

      <div className="grid gap-6 lg:grid-cols-2">
        <Card className="p-5">
          <CardTitle
            icon={Database}
            title="Empresas por uso"
            subtitle="Registros de los últimos 7 días."
            action={
              <Link to="/plataforma/monitoreo" className="inline-flex items-center gap-1 text-sm font-medium text-accent-700 hover:underline">
                Monitoreo
                <ArrowUpRight className="size-4" aria-hidden="true" />
              </Link>
            }
          />
          {!activity.data ? (
            <Skeleton className="h-40 w-full" />
          ) : topTenants.length === 0 ? (
            <p className="text-sm text-slate-500">Todavía no hay empresas.</p>
          ) : (
            <ul className="space-y-3">
              {topTenants.map((t, i) => {
                const look = tenantHealthLook[tenantHealth(t)]
                return (
                  <li key={t.tenantId} className="animate-fade-up" style={{ animationDelay: `${i * 60}ms` }}>
                    <div className="mb-1 flex items-center justify-between gap-3 text-sm">
                      <span className="flex min-w-0 items-center gap-2">
                        <StatusDot tone={look.dot} />
                        <span className="truncate font-medium text-slate-800">{t.tenantName}</span>
                      </span>
                      <span className="shrink-0 tabular-nums text-slate-500">
                        <span className="font-semibold text-brand-900">{t.events7Days}</span> · {formatRelative(t.lastEventUtc, now)}
                      </span>
                    </div>
                    <div className="h-2 overflow-hidden rounded-full bg-slate-100">
                      <div
                        className="h-full rounded-full bg-gradient-to-r from-accent-400 to-violet-glow shadow-[0_0_12px_-2px_var(--color-accent-400)] transition-[width] duration-700"
                        style={{ width: `${Math.max(2, (t.events7Days / maxEvents) * 100)}%` }}
                      />
                    </div>
                  </li>
                )
              })}
            </ul>
          )}
        </Card>

        <Card className="p-5">
          <CardTitle
            icon={CalendarClock}
            title="Próximos cobros"
            subtitle="Siguientes 30 días."
            action={
              <Link to="/plataforma/empresas" className="inline-flex items-center gap-1 text-sm font-medium text-accent-700 hover:underline">
                Empresas
                <ArrowUpRight className="size-4" aria-hidden="true" />
              </Link>
            }
          />
          {!data ? (
            <Skeleton className="h-24 w-full" />
          ) : data.upcomingCharges.length === 0 ? (
            <p className="text-sm text-slate-500">No hay cobros programados en los próximos 30 días.</p>
          ) : (
            <ul className="divide-y divide-slate-100">
              {data.upcomingCharges.map((charge) => (
                <li key={`${charge.tenantId}-${charge.date}`} className="flex items-center justify-between gap-4 py-3">
                  <div className="flex min-w-0 items-center gap-3">
                    <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-slate-50 text-center ring-1 ring-slate-200">
                      <span className="text-sm font-bold leading-none text-brand-900">{formatDate(charge.date, { day: 'numeric' })}</span>
                    </span>
                    <div className="min-w-0">
                      <p className="truncate font-medium text-slate-800">{charge.tenantName}</p>
                      <p className="text-xs text-slate-500">
                        {billingCycleLabels[charge.cycle]} · {formatDate(charge.date, { weekday: 'long', month: 'long' })}
                      </p>
                    </div>
                  </div>
                  <p className="font-bold tabular-nums text-brand-900">{formatMoney(charge.amount, currency)}</p>
                </li>
              ))}
            </ul>
          )}
          <p className="mt-4 text-xs text-slate-500">Cifras calculadas a partir de los esquemas de cobro vigentes. La plataforma todavía no registra pagos recibidos.</p>
        </Card>
      </div>

      <Card className="p-5">
        <CardTitle
          icon={ScrollText}
          title="Actividad reciente de la plataforma"
          subtitle="Lo último que se hizo con las empresas."
          action={
            <Link to="/plataforma/bitacora" className="inline-flex items-center gap-1 text-sm font-medium text-accent-700 hover:underline">
              Bitácora completa
              <ArrowUpRight className="size-4" aria-hidden="true" />
            </Link>
          }
        />
        {!audit.data ? (
          <Skeleton className="h-24 w-full" />
        ) : audit.data.length === 0 ? (
          <p className="text-sm text-slate-500">Aún no hay movimientos registrados.</p>
        ) : (
          <ol className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
            {audit.data.map((entry, i) => {
              const look = auditAction(entry.action)
              const Icon = look.icon
              return (
                <li key={entry.id} className="flex animate-fade-up items-start gap-3 rounded-2xl bg-slate-50 p-3 ring-1 ring-slate-200/70" style={{ animationDelay: `${i * 50}ms` }}>
                  <span className={clsx('grid size-9 shrink-0 place-items-center rounded-xl', look.tone)}>
                    <Icon className="size-4" aria-hidden="true" />
                  </span>
                  <div className="min-w-0">
                    <p className="truncate text-sm font-semibold text-slate-800">{entry.tenantName}</p>
                    <p className="text-xs text-slate-500">
                      {look.label} · {formatRelative(entry.occurredAtUtc, now)}
                    </p>
                  </div>
                </li>
              )
            })}
          </ol>
        )}
      </Card>

      <p className="flex items-center justify-center gap-2 text-xs text-slate-500">
        <ShieldCheck className="size-4 text-accent-600" aria-hidden="true" />
        La plataforma solo ve totales por empresa: nunca nombres, ubicaciones ni horarios de los empleados.
      </p>
    </div>
  )
}
