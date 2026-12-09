import type { AttendanceDay } from '../api/types'

/** Porcentaje de puntualidad: puntuales entre (puntuales + retardos + faltas). Sin base de cálculo → null. */
export function punctualityRate(onTime: number, late: number, absent: number): number | null {
  const base = onTime + late + absent
  return base === 0 ? null : Math.round((onTime / base) * 100)
}

export interface PersonStat {
  employeeId: string
  name: string
  number: string | null
  department: string | null
  onTime: number
  late: number
  absent: number
  lateMinutes: number
  workedMinutes: number
  /** Días calculables (puntual, retardo o falta). */
  counted: number
  rate: number | null
}

/**
 * Estadística por persona sobre los días del periodo. Solo cuentan para la puntualidad los días calculables
 * (puntual, retardo, falta); descansos, festivos, justificados y "sin horario" no penalizan ni premian.
 */
export function personStats(days: AttendanceDay[]): PersonStat[] {
  const map = new Map<string, PersonStat>()
  for (const day of days) {
    const stat =
      map.get(day.employeeId) ??
      ({
        employeeId: day.employeeId,
        name: day.employeeName ?? 'Empleado',
        number: day.employeeNumber ?? null,
        department: day.department ?? null,
        onTime: 0,
        late: 0,
        absent: 0,
        lateMinutes: 0,
        workedMinutes: 0,
        counted: 0,
        rate: null,
      } satisfies PersonStat)
    if (day.status === 'OnTime') stat.onTime++
    if (day.status === 'Late') {
      stat.late++
      stat.lateMinutes += day.lateMinutes
    }
    if (day.status === 'Absent') stat.absent++
    stat.workedMinutes += day.workedMinutes
    map.set(day.employeeId, stat)
  }
  return [...map.values()].map((s) => {
    const counted = s.onTime + s.late + s.absent
    return { ...s, counted, rate: punctualityRate(s.onTime, s.late, s.absent) }
  })
}

/** Mejores por puntualidad: exige un mínimo de días calculables para no premiar a quien solo tiene un día. */
export function topPunctual(stats: PersonStat[], limit = 5, minDays = 3): PersonStat[] {
  return stats
    .filter((s) => s.counted >= minDays && s.rate !== null)
    .sort((a, b) => (b.rate ?? 0) - (a.rate ?? 0) || b.onTime - a.onTime || a.name.localeCompare(b.name, 'es'))
    .slice(0, limit)
}

/** Quienes más requieren atención: más faltas, luego más minutos de retardo. Solo si tienen algo que reportar. */
export function needAttention(stats: PersonStat[], limit = 5): PersonStat[] {
  return stats
    .filter((s) => s.absent > 0 || s.late > 0)
    .sort((a, b) => b.absent - a.absent || b.lateMinutes - a.lateMinutes || b.late - a.late || a.name.localeCompare(b.name, 'es'))
    .slice(0, limit)
}

export interface DepartmentStat {
  department: string
  people: number
  onTime: number
  late: number
  absent: number
  rate: number | null
}

export const NO_DEPARTMENT = 'Sin departamento'

/** Puntualidad por departamento. Las personas sin departamento se agrupan aparte (no se ocultan). */
export function departmentStats(stats: PersonStat[]): DepartmentStat[] {
  const map = new Map<string, DepartmentStat>()
  for (const s of stats) {
    const key = s.department?.trim() || NO_DEPARTMENT
    const d = map.get(key) ?? { department: key, people: 0, onTime: 0, late: 0, absent: 0, rate: null }
    d.people++
    d.onTime += s.onTime
    d.late += s.late
    d.absent += s.absent
    map.set(key, d)
  }
  return [...map.values()]
    .map((d) => ({ ...d, rate: punctualityRate(d.onTime, d.late, d.absent) }))
    .sort((a, b) => b.people - a.people || a.department.localeCompare(b.department, 'es'))
}

/** Hora (0-23) de la entrada en la zona horaria de la empresa. */
function hourIn(iso: string, timeZone: string): number {
  const parts = new Intl.DateTimeFormat('en-GB', { hour: '2-digit', hour12: false, timeZone }).formatToParts(new Date(iso))
  const hour = Number(parts.find((p) => p.type === 'hour')?.value ?? 0)
  return hour === 24 ? 0 : hour
}

/** Cuántas entradas hubo en cada hora del día (0-23): muestra cuándo llega la gente. */
export function checkInByHour(days: AttendanceDay[], timeZone: string): number[] {
  const hours = new Array<number>(24).fill(0)
  for (const day of days) {
    if (day.firstCheckInUtc) hours[hourIn(day.firstCheckInUtc, timeZone)]!++
  }
  return hours
}

/** Día de la semana (0 = lunes … 6 = domingo) de una fecha "yyyy-MM-dd". */
export function weekdayIndex(isoDate: string): number {
  const [y, m, d] = isoDate.split('-').map(Number)
  const jsDay = new Date(Date.UTC(y ?? 1970, (m ?? 1) - 1, d ?? 1)).getUTCDay()
  return (jsDay + 6) % 7
}

export interface WeekdayStat {
  index: number
  label: string
  onTime: number
  late: number
  absent: number
  rate: number | null
}

const WEEKDAY_LABELS = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom']

/** Puntualidad por día de la semana: detecta, por ejemplo, que los lunes llegan más tarde. */
export function weekdayStats(days: AttendanceDay[]): WeekdayStat[] {
  const stats: WeekdayStat[] = WEEKDAY_LABELS.map((label, index) => ({ index, label, onTime: 0, late: 0, absent: 0, rate: null }))
  for (const day of days) {
    const stat = stats[weekdayIndex(day.date)]!
    if (day.status === 'OnTime') stat.onTime++
    if (day.status === 'Late') stat.late++
    if (day.status === 'Absent') stat.absent++
  }
  return stats.map((s) => ({ ...s, rate: punctualityRate(s.onTime, s.late, s.absent) }))
}

/** Variación porcentual contra el periodo anterior; null si no hay base o no es comparable. */
export function trend(current: number, previous: number): number | null {
  if (previous <= 0) return null
  return Math.round(((current - previous) / previous) * 100)
}
