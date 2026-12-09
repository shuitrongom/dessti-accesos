import type { AccessMovement, AttendanceDay } from '../api/types'
import { toIsoDate } from './format'

/* ───────────── Rangos de fechas rápidos ───────────── */

export type RangePreset = 'today' | 'week' | 'month' | 'lastMonth' | 'quarter' | 'year' | 'all' | 'custom'

export interface DateRange {
  from: string
  to: string
}

/** Días máximos del historial completo (igual que el servidor: 10 años). */
export const FULL_HISTORY_DAYS = 3650

export const presetLabels: Record<Exclude<RangePreset, 'custom'>, string> = {
  today: 'Hoy',
  week: '7 días',
  month: 'Este mes',
  lastMonth: 'Mes anterior',
  quarter: '3 meses',
  year: '12 meses',
  all: 'Historial completo',
}

export function presetRange(preset: Exclude<RangePreset, 'custom'>, today = new Date()): DateRange {
  const y = today.getFullYear()
  const m = today.getMonth()
  const d = today.getDate()
  const iso = toIsoDate(today)
  switch (preset) {
    case 'today':
      return { from: iso, to: iso }
    case 'week':
      return { from: toIsoDate(new Date(y, m, d - 6)), to: iso }
    case 'month':
      return { from: toIsoDate(new Date(y, m, 1)), to: iso }
    case 'lastMonth':
      return { from: toIsoDate(new Date(y, m - 1, 1)), to: toIsoDate(new Date(y, m, 0)) }
    case 'quarter':
      return { from: toIsoDate(new Date(y, m - 2, 1)), to: iso }
    case 'year':
      return { from: toIsoDate(new Date(y - 1, m, d + 1)), to: iso }
    case 'all':
      return { from: toIsoDate(new Date(y, m, d - FULL_HISTORY_DAYS)), to: iso }
  }
}

/** Días naturales del rango, incluyendo ambos extremos. */
export function rangeDays(range: DateRange): number {
  const [fy, fm, fd] = range.from.split('-').map(Number)
  const [ty, tm, td] = range.to.split('-').map(Number)
  const from = Date.UTC(fy ?? 0, (fm ?? 1) - 1, fd ?? 1)
  const to = Date.UTC(ty ?? 0, (tm ?? 1) - 1, td ?? 1)
  return Math.round((to - from) / 86_400_000) + 1
}

/* ───────────── Indicadores personales ───────────── */

export interface PersonalStats {
  /** Días laborales evaluados (puntual + retardo + falta). */
  workdays: number
  onTime: number
  late: number
  absent: number
  /** Puntuales / días laborales (0..1). */
  punctuality: number
  /** Días con asistencia (puntual + retardo) / días laborales (0..1). */
  attendance: number
  /** Racha actual de días laborales puntuales, desde el más reciente hacia atrás. */
  currentStreak: number
  bestStreak: number
  workedMinutes: number
  lateMinutes: number
  earlyLeaveMinutes: number
  mealOverMinutes: number
  missingCheckOuts: number
  rejectedAttempts: number
  /** Promedio de minutos trabajados por día con entrada. */
  averageWorkedMinutes: number
  /** Hora promedio de entrada en minutos desde medianoche (hora local del navegador); null sin datos. */
  averageCheckInMinutes: number | null
}

const evaluated = new Set(['OnTime', 'Late', 'Absent'])

export function personalStats(days: AttendanceDay[]): PersonalStats {
  const workdays = days.filter((d) => evaluated.has(d.status))
  const onTime = workdays.filter((d) => d.status === 'OnTime').length
  const late = workdays.filter((d) => d.status === 'Late').length
  const absent = workdays.filter((d) => d.status === 'Absent').length

  // Rachas sobre días laborales en orden cronológico; festivos y descansos no rompen la racha.
  const ordered = [...workdays].sort((a, b) => a.date.localeCompare(b.date))
  let best = 0
  let run = 0
  for (const day of ordered) {
    run = day.status === 'OnTime' ? run + 1 : 0
    best = Math.max(best, run)
  }

  const checkIns = days.filter((d) => d.firstCheckInUtc).map((d) => {
    const at = new Date(d.firstCheckInUtc as string)
    return at.getHours() * 60 + at.getMinutes()
  })
  const withEntry = days.filter((d) => d.firstCheckInUtc)

  return {
    workdays: workdays.length,
    onTime,
    late,
    absent,
    punctuality: workdays.length === 0 ? 0 : onTime / workdays.length,
    attendance: workdays.length === 0 ? 0 : (onTime + late) / workdays.length,
    currentStreak: run,
    bestStreak: best,
    workedMinutes: sum(days, (d) => d.workedMinutes),
    lateMinutes: sum(days, (d) => d.lateMinutes),
    earlyLeaveMinutes: sum(days, (d) => d.earlyLeaveMinutes),
    mealOverMinutes: sum(days, (d) => d.mealOverMinutes),
    missingCheckOuts: days.filter((d) => d.missingCheckOut).length,
    rejectedAttempts: sum(days, (d) => d.rejectedAttempts),
    averageWorkedMinutes: withEntry.length === 0 ? 0 : Math.round(sum(withEntry, (d) => d.workedMinutes) / withEntry.length),
    averageCheckInMinutes: checkIns.length === 0 ? null : Math.round(checkIns.reduce((a, b) => a + b, 0) / checkIns.length),
  }
}

function sum<T>(items: T[], pick: (item: T) => number): number {
  return items.reduce((total, item) => total + pick(item), 0)
}

/** 545 → "09:05". */
export function minutesToClock(minutes: number): string {
  const h = Math.floor(minutes / 60) % 24
  const m = minutes % 60
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`
}

/* ───────────── Calendario mensual ───────────── */

export interface CalendarCell {
  date: string
  inMonth: boolean
  isToday: boolean
  isFuture: boolean
}

/** Cuadrícula de 6 semanas (lunes a domingo) que contiene el mes indicado. */
export function monthGrid(year: number, month: number, today = new Date()): CalendarCell[] {
  const first = new Date(year, month, 1)
  // getDay: 0 = domingo. La semana empieza en lunes.
  const offset = (first.getDay() + 6) % 7
  const todayIso = toIsoDate(today)
  const cells: CalendarCell[] = []
  for (let i = 0; i < 42; i++) {
    const date = new Date(year, month, 1 - offset + i)
    const iso = toIsoDate(date)
    cells.push({ date: iso, inMonth: date.getMonth() === month, isToday: iso === todayIso, isFuture: iso > todayIso })
  }
  return cells
}

/* ───────────── Bitácora ───────────── */

/** Agrupa movimientos por día local de la empresa, conservando el orden (más reciente primero). */
export function groupByDay(items: AccessMovement[]): { date: string; items: AccessMovement[] }[] {
  const groups: { date: string; items: AccessMovement[] }[] = []
  for (const item of items) {
    const last = groups.at(-1)
    if (last && last.date === item.localDate) last.items.push(item)
    else groups.push({ date: item.localDate, items: [item] })
  }
  return groups
}

/** Hora en la zona horaria de la empresa (no la del navegador): "09:04:30". */
export function timeIn(iso: string, timeZone: string, seconds = true): string {
  try {
    return new Intl.DateTimeFormat('es-MX', {
      hour: '2-digit',
      minute: '2-digit',
      ...(seconds ? { second: '2-digit' } : {}),
      hour12: false,
      timeZone,
    }).format(new Date(iso))
  } catch {
    // Zona desconocida para el navegador: se usa la local.
    return new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit', hour12: false }).format(new Date(iso))
  }
}
