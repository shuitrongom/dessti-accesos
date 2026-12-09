import { describe, expect, it } from 'vitest'
import { brandingProblems, brandingVariables, contrast, DEFAULT_ACCENT, DEFAULT_PRIMARY } from './branding'

describe('contrast', () => {
  it('blanco contra negro es 21:1', () => {
    expect(contrast('#000000', '#FFFFFF')).toBeCloseTo(21, 2)
  })

  it('es simétrico', () => {
    expect(contrast('#0A2540', '#00C896')).toBeCloseTo(contrast('#00C896', '#0A2540'), 6)
  })
})

describe('brandingProblems (mismas reglas que el servidor)', () => {
  it('acepta los colores por defecto', () => {
    expect(brandingProblems(DEFAULT_PRIMARY, DEFAULT_ACCENT)).toEqual([])
  })

  it('rechaza un principal demasiado claro para texto blanco', () => {
    expect(brandingProblems('#FFE500', '#0A2540').map((p) => p.field)).toContain('primary')
  })

  it('rechaza un acento que se confunde con el principal', () => {
    expect(brandingProblems('#0A2540', '#0B2B4A').map((p) => p.field)).toEqual(['accent'])
  })

  it('rechaza formatos inválidos', () => {
    expect(brandingProblems('0A2540', '#GGGGGG')).toHaveLength(2)
  })
})

describe('brandingVariables', () => {
  it('usa los colores elegidos como tonos base y deriva el resto', () => {
    const vars = brandingVariables('#1E3A8A', '#38BDF8')
    expect(vars['--color-brand-900']).toBe('#1E3A8A')
    expect(vars['--color-accent-500']).toBe('#38BDF8')
    expect(vars['--color-brand-950']).toContain('color-mix')
  })
})
