// @vitest-environment node
import { afterEach, describe, expect, it, vi } from 'vitest'
import { api, ApiError } from './client'

afterEach(() => vi.unstubAllGlobals())

describe('api()', () => {
  it('acepta 202 sin cuerpo', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 202 })))
    await expect(api('/x', { method: 'POST', body: {} })).resolves.toBeUndefined()
  })

  it('parsea JSON en 200', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('{"a":1}', { status: 200 })))
    await expect(api<{ a: number }>('/x')).resolves.toEqual({ a: 1 })
  })

  it('lanza ApiError con el título en 400', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('{"title":"Mal"}', { status: 400 })))
    await expect(api('/x')).rejects.toMatchObject({ name: 'ApiError', message: 'Mal', status: 400 })
    expect(ApiError).toBeDefined()
  })
})
