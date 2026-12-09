import { describe, expect, it } from 'vitest'
import type { AttendanceDay, AttendanceStatus } from '../api/types'
import { checkInByHour, departmentStats, needAttention, NO_DEPARTMENT, personStats, punctualityRate, topPunctual, trend, weekdayIndex, weekdayStats } from './teamStats'

let counter = 0
function day(employeeId: string, name: string, status: AttendanceStatus, extra: Partial<AttendanceDay> = {}): AttendanceDay {
  counter++
  return {
    employeeId,
    date: '2026-11-02',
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
    employeeName: name,
    employeeNumber: `E${counter}`,
    department: null,
    ...extra,
  }
}

describe('punctualityRate', () => {
  it('es null sin días calculables y se redondea', () => {
    expect(punctualityRate(0, 0, 0)).toBeNull()
    expect(punctualityRate(2, 1, 0)).toBe(67)
    expect(punctualityRate(0, 0, 4)).toBe(0)
  })
})

describe('personStats', () => {
  const days = [
    day('a', 'Ana', 'OnTime', { workedMinutes: 480 }),
    day('a', 'Ana', 'Late', { lateMinutes: 20, workedMinutes: 460 }),
    day('a', 'Ana', 'Holiday'),
    day('b', 'Beto', 'Absent'),
  ]

  it('solo cuentan puntual, retardo y falta; festivos no penalizan', () => {
    const [ana, beto] = personStats(days)
    expect(ana).toMatchObject({ name: 'Ana', onTime: 1, late: 1, absent: 0, counted: 2, rate: 50, lateMinutes: 20, workedMinutes: 940 })
    expect(beto).toMatchObject({ absent: 1, rate: 0 })
  })

  it('el ranking exige un mínimo de días y ordena por puntualidad', () => {
    const many = [
      ...Array.from({ length: 4 }, () => day('x', 'Xavier', 'OnTime')),
      ...Array.from({ length: 3 }, () => day('y', 'Yolanda', 'OnTime')),
      day('y', 'Yolanda', 'Late'),
      day('z', 'Zoe', 'OnTime'), // un solo día: no entra
    ]
    expect(topPunctual(personStats(many)).map((p) => p.name)).toEqual(['Xavier', 'Yolanda'])
  })

  it('"requieren atención" prioriza faltas y omite a quien no tiene nada', () => {
    const list = personStats([day('a', 'Ana', 'OnTime'), day('b', 'Beto', 'Late', { lateMinutes: 30 }), day('c', 'Carla', 'Absent'), day('c', 'Carla', 'Late')])
    expect(needAttention(list).map((p) => p.name)).toEqual(['Carla', 'Beto'])
  })
})

describe('departmentStats', () => {
  it('agrupa por departamento e incluye a quien no tiene', () => {
    const stats = personStats([
      day('a', 'Ana', 'OnTime', { department: 'Ventas' }),
      day('b', 'Beto', 'Late', { department: 'Ventas' }),
      day('c', 'Carla', 'OnTime'),
    ])
    const result = departmentStats(stats)
    expect(result.find((d) => d.department === 'Ventas')).toMatchObject({ people: 2, rate: 50 })
    expect(result.find((d) => d.department === NO_DEPARTMENT)).toMatchObject({ people: 1, rate: 100 })
  })
})

describe('horarios y días', () => {
  it('cuenta las entradas por hora en la zona de la empresa', () => {
    // 15:05 UTC = 09:05 en Ciudad de México.
    const hours = checkInByHour([day('a', 'Ana', 'OnTime', { firstCheckInUtc: '2026-11-02T15:05:00Z' })], 'America/Mexico_City')
    expect(hours[9]).toBe(1)
    expect(hours.reduce((a, b) => a + b, 0)).toBe(1)
  })

  it('calcula el día de la semana sin depender de la zona del navegador', () => {
    expect(weekdayIndex('2026-11-02')).toBe(0) // lunes
    expect(weekdayIndex('2026-11-08')).toBe(6) // domingo
  })

  it('puntualidad por día de la semana', () => {
    const stats = weekdayStats([day('a', 'Ana', 'OnTime'), day('b', 'Beto', 'Late')])
    expect(stats[0]).toMatchObject({ label: 'Lun', onTime: 1, late: 1, rate: 50 })
    expect(stats[1]?.rate).toBeNull()
  })
})

describe('trend', () => {
  it('compara contra el periodo anterior y evita dividir entre cero', () => {
    expect(trend(12, 10)).toBe(20)
    expect(trend(5, 10)).toBe(-50)
    expect(trend(5, 0)).toBeNull()
  })
})
