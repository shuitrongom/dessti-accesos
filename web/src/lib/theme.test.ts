import { describe, expect, it } from 'vitest'
import { DEFAULT_SCHEDULE, scheduledTheme } from './theme'

const at = (h: number, m = 0) => new Date(2026, 10, 9, h, m)

describe('scheduledTheme', () => {
  it('con el horario por defecto: claro de 7:00 a 18:59, oscuro el resto', () => {
    expect(scheduledTheme(at(6, 59), DEFAULT_SCHEDULE)).toBe('dark')
    expect(scheduledTheme(at(7, 0), DEFAULT_SCHEDULE)).toBe('light')
    expect(scheduledTheme(at(13, 30), DEFAULT_SCHEDULE)).toBe('light')
    expect(scheduledTheme(at(18, 59), DEFAULT_SCHEDULE)).toBe('light')
    expect(scheduledTheme(at(19, 0), DEFAULT_SCHEDULE)).toBe('dark')
    expect(scheduledTheme(at(23, 45), DEFAULT_SCHEDULE)).toBe('dark')
  })

  it('admite horarios que cruzan la medianoche (turno nocturno)', () => {
    const night = { lightFrom: '20:00', darkFrom: '06:00' }
    expect(scheduledTheme(at(22), night)).toBe('light')
    expect(scheduledTheme(at(3), night)).toBe('light')
    expect(scheduledTheme(at(6), night)).toBe('dark')
    expect(scheduledTheme(at(12), night)).toBe('dark')
  })

  it('si ambas horas coinciden queda claro', () => {
    expect(scheduledTheme(at(2), { lightFrom: '08:00', darkFrom: '08:00' })).toBe('light')
  })
})
