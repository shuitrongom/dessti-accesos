import { describe, expect, it } from 'vitest'
import { csvCell, distanceMeters, formatDistance, formatMinutes, generateTemporaryPassword, shortTime, toApiTime, toIsoDate } from './format'

describe('formatMinutes', () => {
  it('muestra solo minutos cuando no llega a una hora', () => {
    expect(formatMinutes(45)).toBe('45 min')
  })

  it('combina horas y minutos con relleno', () => {
    expect(formatMinutes(485)).toBe('8 h 05 min')
  })

  it('trata valores no positivos como cero', () => {
    expect(formatMinutes(0)).toBe('0 min')
    expect(formatMinutes(-5)).toBe('0 min')
  })
})

describe('horas para la API', () => {
  it('agrega segundos a la hora de un input time', () => {
    expect(toApiTime('09:00')).toBe('09:00:00')
    expect(toApiTime('09:00:00')).toBe('09:00:00')
  })

  it('recorta los segundos para mostrar', () => {
    expect(shortTime('18:30:00')).toBe('18:30')
  })
})

describe('toIsoDate', () => {
  it('usa la fecha local sin desfase por zona horaria', () => {
    expect(toIsoDate(new Date(2026, 10, 2))).toBe('2026-11-02')
  })
})

describe('csvCell', () => {
  it('escapa comillas', () => {
    expect(csvCell('Ana "la jefa"')).toBe('"Ana ""la jefa"""')
  })

  it('neutraliza fórmulas de hoja de cálculo', () => {
    expect(csvCell('=SUM(A1:A9)')).toBe('"\'=SUM(A1:A9)"')
    expect(csvCell('@cmd')).toBe('"\'@cmd"')
  })

  it('deja intactos los valores normales', () => {
    expect(csvCell('Ana López')).toBe('"Ana López"')
  })
})

describe('distanceMeters', () => {
  it('es cero entre el mismo punto', () => {
    expect(distanceMeters(19.4326, -99.1332, 19.4326, -99.1332)).toBe(0)
  })

  it('coincide con el cálculo del servidor para ~111 m por cada 0.001° de latitud', () => {
    const meters = distanceMeters(19.4326, -99.1332, 19.4336, -99.1332)
    expect(meters).toBeGreaterThan(105)
    expect(meters).toBeLessThan(117)
  })
})

describe('formatDistance', () => {
  it('usa metros por debajo de un kilómetro', () => {
    expect(formatDistance(87.4)).toBe('87 m')
  })

  it('usa kilómetros desde 1000 m', () => {
    expect(formatDistance(1530)).toBe('1.5 km')
  })
})

describe('generateTemporaryPassword', () => {
  it('cumple la política del servidor en cada ejecución', () => {
    for (let i = 0; i < 200; i++) {
      const password = generateTemporaryPassword()
      expect(password.length).toBeGreaterThanOrEqual(12)
      expect(password).toMatch(/[a-z]/)
      expect(password).toMatch(/[A-Z]/)
      expect(password).toMatch(/\d/)
      expect(password).toMatch(/[^a-zA-Z0-9]/)
    }
  })

  it('no repite contraseñas', () => {
    const set = new Set(Array.from({ length: 50 }, () => generateTemporaryPassword()))
    expect(set.size).toBe(50)
  })
})
