import { describe, expect, it } from 'vitest'
import { sealStatus, tenantHealth } from './platform'

const now = new Date('2026-11-09T18:00:00Z')

describe('tenantHealth', () => {
  it('distingue en uso, sin actividad, nueva y suspendida', () => {
    expect(tenantHealth({ isActive: true, lastEventUtc: '2026-11-08T12:00:00Z' }, now.getTime())).toBe('active')
    expect(tenantHealth({ isActive: true, lastEventUtc: '2026-10-20T12:00:00Z' }, now.getTime())).toBe('idle')
    expect(tenantHealth({ isActive: true, lastEventUtc: null }, now.getTime())).toBe('new')
    expect(tenantHealth({ isActive: false, lastEventUtc: '2026-11-08T12:00:00Z' }, now.getTime())).toBe('suspended')
  })
})

describe('sealStatus', () => {
  it('al día con el sello de ayer, atrasado con uno anterior y sin sellos', () => {
    expect(sealStatus('2026-11-08', now)).toBe('ok')
    expect(sealStatus('2026-11-09', now)).toBe('ok')
    expect(sealStatus('2026-11-05', now)).toBe('late')
    expect(sealStatus(null, now)).toBe('none')
  })
})
