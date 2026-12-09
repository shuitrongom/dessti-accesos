import type { AttendanceDay } from '../api/types'

const pad = (n: number) => String(n).padStart(2, '0')

export const toIso = (d: Date): string => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`

export function parseIso(date: string): Date {
  const [y, m, d] = date.split('-').map(Number) as [number, number, number]
  return new Date(y, m - 1, d)
}

export const hhmm = (iso: string): string => new Date(iso).toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', hour12: false })

/** "09:00:00" -> "09:00". */
export const shortTime = (value: string): string => value.slice(0, 5)

export function duration(totalMinutes: number): string {
  const h = Math.floor(totalMinutes / 60)
  const m = Math.round(totalMinutes % 60)
  if (h === 0) return `${m} min`
  return m === 0 ? `${h} h` : `${h} h ${m} min`
}

export function capitalize(text: string): string {
  return text.charAt(0).toUpperCase() + text.slice(1)
}

export function longDate(date: Date): string {
  return capitalize(date.toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'long' }))
}

export function greeting(date = new Date()): string {
  const h = date.getHours()
  return h < 12 ? 'Buenos días' : h < 19 ? 'Buenas tardes' : 'Buenas noches'
}

export type RangeKey = 'today' | '7d' | 'month' | 'prev' | '3m'

export const rangeLabels: Record<RangeKey, string> = {
  today: 'Hoy',
  '7d': '7 días',
  month: 'Este mes',
  prev: 'Mes anterior',
  '3m': '3 meses',
}

export function rangeDates(key: RangeKey, now = new Date()): { from: string; to: string } {
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate())
  switch (key) {
    case 'today':
      return { from: toIso(today), to: toIso(today) }
    case '7d':
      return { from: toIso(new Date(today.getFullYear(), today.getMonth(), today.getDate() - 6)), to: toIso(today) }
    case 'month':
      return { from: toIso(new Date(today.getFullYear(), today.getMonth(), 1)), to: toIso(today) }
    case 'prev':
      return { from: toIso(new Date(today.getFullYear(), today.getMonth() - 1, 1)), to: toIso(new Date(today.getFullYear(), today.getMonth(), 0)) }
    case '3m':
      return { from: toIso(new Date(today.getFullYear(), today.getMonth() - 2, 1)), to: toIso(today) }
  }
}

/** Indicadores del periodo calculados con los días de asistencia (solo días laborales con resultado). */
export function attendanceStats(days: AttendanceDay[]) {
  const counted = days.filter((d) => d.status === 'OnTime' || d.status === 'Late' || d.status === 'Absent')
  const onTime = counted.filter((d) => d.status === 'OnTime').length
  const late = counted.filter((d) => d.status === 'Late').length
  const absent = counted.filter((d) => d.status === 'Absent').length
  const total = counted.length
  const punctuality = total === 0 ? null : Math.round((onTime / total) * 100)
  const attendance = total === 0 ? null : Math.round(((onTime + late) / total) * 100)
  const worked = days.reduce((sum, d) => sum + d.workedMinutes, 0)

  // Racha: días puntuales consecutivos hasta el último día con resultado.
  const sorted = [...counted].sort((a, b) => b.date.localeCompare(a.date))
  let streak = 0
  for (const d of sorted) {
    if (d.status === 'OnTime') streak++
    else break
  }

  const entries = days.filter((d) => d.firstCheckInUtc).map((d) => new Date(d.firstCheckInUtc as string))
  let averageEntry: string | null = null
  if (entries.length > 0) {
    const mins = entries.reduce((s, e) => s + e.getHours() * 60 + e.getMinutes(), 0) / entries.length
    averageEntry = `${pad(Math.floor(mins / 60))}:${pad(Math.round(mins % 60))}`
  }
  const lateMinutes = days.reduce((s, d) => s + d.lateMinutes, 0)
  return { onTime, late, absent, total, punctuality, attendance, worked, streak, averageEntry, lateMinutes }
}
