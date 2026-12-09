import {
  BadgeDollarSign,
  Ban,
  Building2,
  CalendarClock,
  Database,
  Gauge,
  Megaphone,
  Moon,
  PauseCircle,
  Pencil,
  PlayCircle,
  ShieldAlert,
  Sparkles,
  TriangleAlert,
  Wallet,
  Wrench,
  type LucideIcon,
} from 'lucide-react'
import type { AlertSeverity, AnnouncementSeverity, PaymentMethod, TenantActivity } from '../api/types'

/** Acciones que registra la plataforma sobre las empresas. */
export const auditActions: Record<string, { label: string; icon: LucideIcon; tone: string }> = {
  Created: { label: 'Alta de empresa', icon: Building2, tone: 'bg-emerald-100 text-emerald-700' },
  Renamed: { label: 'Cambio de nombre', icon: Pencil, tone: 'bg-sky-100 text-sky-700' },
  BillingChanged: { label: 'Cambio de cobro', icon: Wallet, tone: 'bg-violet-100 text-violet-700' },
  Suspended: { label: 'Suspensión', icon: PauseCircle, tone: 'bg-amber-100 text-amber-700' },
  Activated: { label: 'Reactivación', icon: PlayCircle, tone: 'bg-emerald-100 text-emerald-700' },
  PaymentRecorded: { label: 'Pago recibido', icon: BadgeDollarSign, tone: 'bg-emerald-100 text-emerald-700' },
  PaymentVoided: { label: 'Pago anulado', icon: Ban, tone: 'bg-red-100 text-red-700' },
  PlanChanged: { label: 'Cambio de plan', icon: Gauge, tone: 'bg-sky-100 text-sky-700' },
}

/** Ícono por tipo de aviso automático. */
export const alertIcons: Record<string, LucideIcon> = {
  balance_due: BadgeDollarSign,
  charge_soon: CalendarClock,
  plan_full: Gauge,
  plan_near: Gauge,
  idle: Moon,
  no_activity: Sparkles,
  seal_late: ShieldAlert,
  migrations_pending: Database,
}

export const alertTone: Record<AlertSeverity, { chip: string; ring: string; dot: 'ok' | 'warn' | 'down'; label: string }> = {
  Critical: { chip: 'bg-red-100 text-red-700', ring: 'ring-red-200', dot: 'down', label: 'Urgente' },
  Warning: { chip: 'bg-amber-100 text-amber-700', ring: 'ring-amber-200', dot: 'warn', label: 'Revisar' },
  Info: { chip: 'bg-sky-100 text-sky-700', ring: 'ring-slate-200', dot: 'ok', label: 'Aviso' },
}

export const paymentMethodLabels: Record<PaymentMethod, string> = {
  Transfer: 'Transferencia',
  Cash: 'Efectivo',
  Card: 'Tarjeta',
  Check: 'Cheque',
  Other: 'Otro',
}

export const announcementLook: Record<AnnouncementSeverity, { label: string; chip: string; banner: string; icon: LucideIcon }> = {
  Info: { label: 'Novedad', chip: 'bg-sky-100 text-sky-700', banner: 'from-sky-500/15 ring-sky-500/30', icon: Megaphone },
  Warning: { label: 'Importante', chip: 'bg-amber-100 text-amber-700', banner: 'from-amber-500/15 ring-amber-500/30', icon: TriangleAlert },
  Maintenance: { label: 'Mantenimiento', chip: 'bg-violet-100 text-violet-700', banner: 'from-violet-500/15 ring-violet-500/30', icon: Wrench },
}

export const auditAction = (action: string) => auditActions[action] ?? { label: action, icon: Building2, tone: 'bg-slate-100 text-slate-600' }

export type TenantHealth = 'active' | 'idle' | 'new' | 'suspended'

const DAY = 86_400_000

/**
 * Estado de uso de una empresa:
 * activa (registró en los últimos 7 días), sin actividad (antes registraba y dejó de hacerlo),
 * nueva (nunca ha registrado) o suspendida.
 */
export function tenantHealth(row: Pick<TenantActivity, 'isActive' | 'lastEventUtc'>, now = Date.now()): TenantHealth {
  if (!row.isActive) return 'suspended'
  if (!row.lastEventUtc) return 'new'
  return now - new Date(row.lastEventUtc).getTime() <= 7 * DAY ? 'active' : 'idle'
}

export const tenantHealthLook: Record<TenantHealth, { label: string; chip: string; dot: 'ok' | 'warn' | 'down' }> = {
  active: { label: 'En uso', chip: 'bg-emerald-100 text-emerald-700', dot: 'ok' },
  idle: { label: 'Sin actividad 7 días', chip: 'bg-amber-100 text-amber-700', dot: 'warn' },
  new: { label: 'Sin registros aún', chip: 'bg-sky-100 text-sky-700', dot: 'warn' },
  suspended: { label: 'Suspendida', chip: 'bg-slate-100 text-slate-600', dot: 'down' },
}

/** Sellos de integridad: al día si el último es de ayer u hoy (UTC). */
export function sealStatus(lastSealDate: string | null, now = new Date()): 'ok' | 'late' | 'none' {
  if (!lastSealDate) return 'none'
  const [y, m, d] = lastSealDate.split('-').map(Number)
  if (!y || !m || !d) return 'none'
  const sealed = Date.UTC(y, m - 1, d)
  const today = Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate())
  return today - sealed <= DAY ? 'ok' : 'late'
}
