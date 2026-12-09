import { describe, expect, it } from 'vitest'
import type { AccessMovement, AttendanceDay, AttendanceStatus } from '../api/types'
import { groupByDay, minutesToClock, monthGrid, personalStats, presetRange, rangeDays, timeIn } from './history'

function day(date: string, status: AttendanceStatus, extra: Partial<AttendanceDay> = {}): AttendanceDay {
  return {
    employeeId: 'e1',
    date,
    status,
    firstCheckInUtc: null,
    mealStartUtc: null,
    mealEndUtc: null,
    lastCheckOutUtc: null,
    workedMinutes: 0,
    lateMinutes: 0,
    earlyLeaveMinutes: 0,
    mealOverMinutes: 0,
    missingCheckOut: false,
    rejectedAttempts: 0,
    ...extra,
  }
}

describe('presetRange', () => {
  const today = new Date(2026, 10, 6) // 6 nov 2026

  it('calcula el mes en curso y el anterior completo', () => {
    expect(presetRange('month', today)).toEqual({ from: '2026-11-01', to: '2026-11-06' })
    expect(presetRange('lastMonth', today)).toEqual({ from: '2026-10-01', to: '2026-10-31' })
  })

  it('la semana incluye hoy y los 6 días anteriores', () => {
    expect(rangeDays(presetRange('week', today))).toBe(7)
  })

  it('el historial completo no rebasa el máximo del servidor (10 años)', () => {
    expect(rangeDays(presetRange('all', today))).toBeLessThanOrEqual(3661)
  })

  it('12 meses no rebasa el límite de un año para varios empleados', () => {
    expect(rangeDays(presetRange('year', today))).toBeLessThanOrEqual(366)
  })
})

describe('personalStats', () => {
  it('calcula puntualidad, asistencia y totales sobre días laborales', () => {
    const stats = personalStats([
      day('2026-11-02', 'OnTime', { workedMinutes: 480 }),
      day('2026-11-03', 'Late', { workedMinutes: 470, lateMinutes: 12 }),
      day('2026-11-04', 'Absent'),
      day('2026-11-05', 'OnTime', { workedMinutes: 490 }),
      day('2026-11-07', 'RestDay'),
    ])

    expect(stats.workdays).toBe(4)
    expect(stats.punctuality).toBeCloseTo(0.5)
    expect(stats.attendance).toBeCloseTo(0.75)
    expect(stats.lateMinutes).toBe(12)
    expect(stats.workedMinutes).toBe(1440)
  })

  it('las rachas ignoran descansos y festivos pero se rompen con retardos y faltas', () => {
    const stats = personalStats([
      day('2026-11-02', 'OnTime'),
      day('2026-11-03', 'OnTime'),
      day('2026-11-04', 'OnTime'),
      day('2026-11-05', 'Late'),
      day('2026-11-06', 'OnTime'),
      day('2026-11-07', 'RestDay'),
      day('2026-11-08', 'Holiday'),
      day('2026-11-09', 'OnTime'),
    ])

    expect(stats.bestStreak).toBe(3)
    expect(stats.currentStreak).toBe(2)
  })

  it('sin días laborales no divide entre cero', () => {
    const stats = personalStats([])
    expect(stats.punctuality).toBe(0)
    expect(stats.averageCheckInMinutes).toBeNull()
  })
})

describe('monthGrid', () => {
  it('tiene 6 semanas que empiezan en lunes', () => {
    const grid = monthGrid(2026, 10, new Date(2026, 10, 6)) // noviembre 2026: el 1 es domingo
    expect(grid).toHaveLength(42)
    expect(grid[0]?.date).toBe('2026-10-26')
    expect(grid[6]?.date).toBe('2026-11-01')
    expect(grid.find((c) => c.isToday)?.date).toBe('2026-11-06')
    expect(grid.find((c) => c.date === '2026-11-07')?.isFuture).toBe(true)
  })
})

describe('bitácora', () => {
  const movement = (id: string, localDate: string): AccessMovement => ({
    id,
    employeeId: 'e1',
    employeeNumber: 'E1',
    employeeName: 'Ana',
    kind: 'CheckIn',
    occurredAtUtc: '2026-11-02T15:04:30Z',
    localDate,
    outcome: 'Accepted',
    source: 'Web',
    withinGeofence: null,
    latitude: null,
    longitude: null,
    rejectionReason: null,
    distanceMeters: null,
    deviceKind: null,
    device: null,
    ipAddress: null,
    selfService: true,
  })

  it('agrupa por día conservando el orden', () => {
    const groups = groupByDay([movement('a', '2026-11-03'), movement('b', '2026-11-03'), movement('c', '2026-11-02')])
    expect(groups.map((g) => [g.date, g.items.length])).toEqual([
      ['2026-11-03', 2],
      ['2026-11-02', 1],
    ])
  })

  it('muestra la hora en la zona de la empresa', () => {
    expect(timeIn('2026-11-02T15:04:30Z', 'America/Mexico_City')).toBe('09:04:30')
  })

  it('formatea minutos como reloj', () => {
    expect(minutesToClock(545)).toBe('09:05')
  })
})
