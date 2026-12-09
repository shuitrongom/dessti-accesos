import type { AccessKind, AttendanceStatus, BillingCycle, Weekday } from '../api/types'

export const statusLabels: Record<AttendanceStatus, string> = {
  Pending: 'Pendiente',
  OnTime: 'Puntual',
  Late: 'Retardo',
  Absent: 'Falta',
  Holiday: 'Festivo',
  RestDay: 'Descanso',
  NoSchedule: 'Sin horario',
  Justified: 'Justificado',
}

/** 87.4 → "87 m"; 1530 → "1.5 km". */
export function formatDistance(meters: number): string {
  if (meters < 1000) return `${Math.round(meters)} m`
  return `${(meters / 1000).toFixed(1)} km`
}

/** Distancia entre dos coordenadas (Haversine), en metros. Misma fórmula que usa el servidor. */
export function distanceMeters(lat1: number, lon1: number, lat2: number, lon2: number): number {
  const toRad = (deg: number) => (deg * Math.PI) / 180
  const dLat = toRad(lat2 - lat1)
  const dLon = toRad(lon2 - lon1)
  const a = Math.sin(dLat / 2) ** 2 + Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.sin(dLon / 2) ** 2
  return 6_371_000 * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a))
}

/** Contraseña temporal segura (cumple la política del servidor). */
export function generateTemporaryPassword(): string {
  const lower = 'abcdefghijkmnpqrstuvwxyz'
  const upper = 'ABCDEFGHJKLMNPQRSTUVWXYZ'
  const digits = '23456789'
  const symbols = '!@#$%*-_=+?'
  const all = lower + upper + digits + symbols
  const random = crypto.getRandomValues(new Uint32Array(40))
  const at = (set: string, index: number) => set.charAt((random[index] ?? 0) % set.length)
  const chars = [at(lower, 0), at(upper, 1), at(digits, 2), at(symbols, 3)]
  for (let i = 4; i < 16; i++) chars.push(at(all, i))
  for (let i = chars.length - 1; i > 0; i--) {
    const j = (random[20 + i] ?? 0) % (i + 1)
      ;[chars[i], chars[j]] = [chars[j] as string, chars[i] as string]
  }
  return chars.join('')
}

export const accessLabels: Record<AccessKind, string> = {
  CheckIn: 'Entrada',
  MealStart: 'Salida a comer',
  MealEnd: 'Regreso de comer',
  CheckOut: 'Salida',
}

export const accessActionLabels: Record<AccessKind, string> = {
  CheckIn: 'Registrar entrada',
  MealStart: 'Salir a comer',
  MealEnd: 'Regresar de comer',
  CheckOut: 'Registrar salida',
}

export const weekdays: { value: Weekday; label: string }[] = [
  { value: 'Monday', label: 'Lunes' },
  { value: 'Tuesday', label: 'Martes' },
  { value: 'Wednesday', label: 'Miércoles' },
  { value: 'Thursday', label: 'Jueves' },
  { value: 'Friday', label: 'Viernes' },
  { value: 'Saturday', label: 'Sábado' },
  { value: 'Sunday', label: 'Domingo' },
]

export const weekdayLabel = (day: Weekday): string => weekdays.find((d) => d.value === day)?.label ?? day

/** 485 -> "8 h 05 min". */
export function formatMinutes(total: number): string {
  if (total <= 0) return '0 min'
  const hours = Math.floor(total / 60)
  const minutes = total % 60
  if (hours === 0) return `${minutes} min`
  return `${hours} h ${String(minutes).padStart(2, '0')} min`
}

/** Hora local del navegador a partir de un instante ISO. */
export function formatTime(iso: string | null): string {
  if (!iso) return '—'
  return new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit', hour12: false }).format(new Date(iso))
}

/** Fecha "yyyy-MM-dd" a texto legible. Se interpreta como fecha local para evitar el desfase por zona horaria. */
export function formatDate(isoDate: string, options: Intl.DateTimeFormatOptions = { day: '2-digit', month: 'short', year: 'numeric' }): string {
  const [year, month, day] = isoDate.split('-').map(Number)
  if (!year || !month || !day) return isoDate
  return new Intl.DateTimeFormat('es-MX', options).format(new Date(year, month - 1, day))
}

export function toIsoDate(date: Date): string {
  const y = date.getFullYear()
  const m = String(date.getMonth() + 1).padStart(2, '0')
  const d = String(date.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
}

export function monthStart(date = new Date()): string {
  return toIsoDate(new Date(date.getFullYear(), date.getMonth(), 1))
}

/** "09:00:00" -> "09:00". */
export const shortTime = (time: string): string => time.slice(0, 5)

/** El input type=time entrega "09:00"; la API espera "09:00:00". */
export const toApiTime = (time: string): string => (time.length === 5 ? `${time}:00` : time)

/** Escapa una celda para CSV y neutraliza fórmulas (inyección CSV en Excel). */
export function csvCell(value: string | number): string {
  let text = String(value)
  if (/^[=+\-@\t\r]/.test(text)) text = `'${text}`
  return `"${text.replaceAll('"', '""')}"`
}

/* ───────────── Cobros y dinero ───────────── */

export const billingCycleLabels: Record<BillingCycle, string> = {
  Monthly: 'Mensual',
  Quarterly: 'Trimestral',
  Semiannual: 'Semestral',
  Annual: 'Anual',
  Lifetime: 'De por vida',
}

export const billingCycleHints: Record<BillingCycle, string> = {
  Monthly: 'Cobro cada mes',
  Quarterly: 'Cobro cada 3 meses',
  Semiannual: 'Cobro cada 6 meses',
  Annual: 'Cobro cada año',
  Lifetime: 'Un solo pago',
}

export const billingCycles: BillingCycle[] = ['Monthly', 'Quarterly', 'Semiannual', 'Annual', 'Lifetime']

export function formatMoney(amount: number, currency = 'MXN'): string {
  return new Intl.NumberFormat('es-MX', { style: 'currency', currency, maximumFractionDigits: amount % 1 === 0 ? 0 : 2 }).format(amount)
}

/** Abrevia importes grandes para tarjetas: 1 250 000 → "$1.25 M". */
export function formatMoneyCompact(amount: number, currency = 'MXN'): string {
  return new Intl.NumberFormat('es-MX', { style: 'currency', currency, notation: 'compact', maximumFractionDigits: 2 }).format(amount)
}

/** Saludo según la hora local. */
export function greeting(date = new Date()): string {
  const hour = date.getHours()
  if (hour < 12) return 'Buenos días'
  if (hour < 19) return 'Buenas tardes'
  return 'Buenas noches'
}

/** Primer nombre para saludar: "Ana López" → "Ana". */
export function firstName(fullName: string | null | undefined, fallback = ''): string {
  return fullName?.trim().split(/\s+/)[0] ?? fallback
}

/** Zonas horarias frecuentes para el alta de empresas. */
export const commonTimeZones: { id: string; label: string }[] = [
  { id: 'America/Mexico_City', label: 'Ciudad de México (centro)' },
  { id: 'America/Monterrey', label: 'Monterrey' },
  { id: 'America/Cancun', label: 'Cancún (sureste)' },
  { id: 'America/Chihuahua', label: 'Chihuahua' },
  { id: 'America/Hermosillo', label: 'Hermosillo (Sonora)' },
  { id: 'America/Tijuana', label: 'Tijuana (Pacífico)' },
  { id: 'America/Bogota', label: 'Bogotá' },
  { id: 'America/Lima', label: 'Lima' },
  { id: 'America/Santiago', label: 'Santiago' },
  { id: 'America/Argentina/Buenos_Aires', label: 'Buenos Aires' },
  { id: 'Europe/Madrid', label: 'Madrid' },
  { id: 'America/New_York', label: 'Nueva York' },
]

/* ───────────── Incidencias ───────────── */

export const incidenceTypeLabels: Record<import('../api/types').IncidenceType, string> = {
  MissedPunch: 'Olvido de checada',
  Permission: 'Permiso',
  Vacation: 'Vacaciones',
  SickLeave: 'Incapacidad',
  AbsenceJustification: 'Justificante',
  OvertimeAuthorization: 'Autorización de tiempo extra',
}

export const incidenceTypeHints: Record<import('../api/types').IncidenceType, string> = {
  MissedPunch: 'Agrega el movimiento que no registraste',
  Permission: 'Ausencia o llegada tarde con permiso',
  Vacation: 'Se descuentan de tu saldo de la LFT',
  SickLeave: 'Incapacidad médica (IMSS)',
  AbsenceJustification: 'Justifica una falta o retardo',
  OvertimeAuthorization: 'Autoriza horas extra por día',
}

export const incidenceStatusLabels: Record<import('../api/types').IncidenceStatus, string> = {
  Pending: 'Pendiente',
  Approved: 'Aprobada',
  Rejected: 'Rechazada',
  Cancelled: 'Cancelada',
}

/** "2026-11-09" a "2026-11-12" → "9 – 12 nov 2026"; un solo día → "lun 9 nov 2026". */
export function formatDateRange(from: string, to: string): string {
  if (from === to) return formatDate(from, { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' })
  return `${formatDate(from, { day: 'numeric', month: 'short' })} – ${formatDate(to, { day: 'numeric', month: 'short', year: 'numeric' })}`
}

/* ───────────── Tiempo relativo y tamaños ───────────── */

/** "hace 5 min", "hace 3 h", "hace 2 días"; fechas futuras cercanas se muestran como "ahora". */
export function formatRelative(iso: string | null, now = new Date()): string {
  if (!iso) return 'Nunca'
  const seconds = Math.round((now.getTime() - new Date(iso).getTime()) / 1000)
  if (seconds < 45) return 'ahora'
  const minutes = Math.round(seconds / 60)
  if (minutes < 60) return `hace ${minutes} min`
  const hours = Math.round(minutes / 60)
  if (hours < 24) return `hace ${hours} h`
  const days = Math.round(hours / 24)
  if (days < 30) return `hace ${days} ${days === 1 ? 'día' : 'días'}`
  const months = Math.round(days / 30)
  if (months < 12) return `hace ${months} ${months === 1 ? 'mes' : 'meses'}`
  const years = Math.round(days / 365)
  return `hace ${years} ${years === 1 ? 'año' : 'años'}`
}

/** 1536 → "1.5 KB"; 52428800 → "50 MB". */
export function formatBytes(bytes: number | null): string {
  if (bytes === null || !Number.isFinite(bytes)) return '—'
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let value = bytes
  let unit = 0
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024
    unit++
  }
  return `${value >= 100 || unit === 0 ? Math.round(value) : value.toFixed(1)} ${units[unit]}`
}

/** Duración legible: "3 d 4 h", "5 h 12 min", "8 min". */
export function formatUptime(milliseconds: number): string {
  const minutes = Math.max(0, Math.floor(milliseconds / 60_000))
  const days = Math.floor(minutes / 1440)
  const hours = Math.floor((minutes % 1440) / 60)
  const mins = minutes % 60
  if (days > 0) return `${days} d ${hours} h`
  if (hours > 0) return `${hours} h ${mins} min`
  return `${mins} min`
}
