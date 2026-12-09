import * as SecureStore from 'expo-secure-store'
import { getUserAgent } from '../lib/device'
import { API_URL } from './config'
import type { MobileAuthResponse } from './types'

const REFRESH_KEY = 'dessti.refresh'

export class ApiError extends Error {
  readonly status: number
  readonly code: string | undefined
  constructor(status: number, message: string, code?: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
  }
}

let accessToken: string | null = null
let refreshInFlight: Promise<boolean> | null = null
let onSessionExpired: (() => void) | null = null

export function setSessionExpiredHandler(handler: (() => void) | null): void {
  onSessionExpired = handler
}

export function setAccessToken(token: string | null): void {
  accessToken = token
}

export const tokenStore = {
  get: () => SecureStore.getItemAsync(REFRESH_KEY),
  set: (value: string) => SecureStore.setItemAsync(REFRESH_KEY, value),
  clear: () => SecureStore.deleteItemAsync(REFRESH_KEY),
}

async function parseError(response: Response): Promise<ApiError> {
  let body: { title?: string; code?: string; errors?: Record<string, string[]> } = {}
  try {
    body = (await response.json()) as typeof body
  } catch {
    // Respuesta sin JSON: se usa el mensaje genérico.
  }
  const fallback =
    response.status >= 500 ? 'Ocurrió un error en el servidor. Intenta de nuevo.' : 'No se pudo completar la operación.'
  const message = body.errors ? 'Revisa los datos capturados.' : (body.title ?? fallback)
  return new ApiError(response.status, message, body.code)
}

/** Guarda la sesión recibida (access en memoria, refresh en el almacén seguro del teléfono). */
export async function storeSession(auth: MobileAuthResponse): Promise<void> {
  accessToken = auth.accessToken
  await tokenStore.set(auth.refreshToken)
}

/** Renueva la sesión con el refresh token guardado. Las llamadas simultáneas comparten una sola renovación. */
export function refreshSession(): Promise<boolean> {
  refreshInFlight ??= (async () => {
    try {
      const refreshToken = await tokenStore.get()
      if (!refreshToken) return false
      const response = await fetch(`${API_URL}/api/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json', 'X-Client': 'mobile', 'User-Agent': await getUserAgent() },
        body: JSON.stringify({ refreshToken }),
      })
      if (!response.ok) {
        if (response.status === 401 || response.status === 400) {
          accessToken = null
          await tokenStore.clear()
        }
        return false
      }
      await storeSession((await response.json()) as MobileAuthResponse)
      return true
    } catch {
      return false
    } finally {
      refreshInFlight = null
    }
  })()
  return refreshInFlight
}

interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  body?: unknown
  skipRefresh?: boolean
}

export async function api<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const agent = await getUserAgent()
  const send = (): Promise<Response> => {
    const headers: Record<string, string> = { Accept: 'application/json', 'X-Client': 'mobile', 'User-Agent': agent }
    if (options.body !== undefined) headers['Content-Type'] = 'application/json'
    if (accessToken) headers.Authorization = `Bearer ${accessToken}`
    const init: RequestInit = { method: options.method ?? 'GET', headers }
    if (options.body !== undefined) init.body = JSON.stringify(options.body)
    return fetch(`${API_URL}${path}`, init)
  }

  let response: Response
  try {
    response = await send()
  } catch {
    throw new ApiError(0, 'Sin conexión con el servidor. Revisa tu internet e intenta de nuevo.', 'network')
  }

  if (response.status === 401 && !options.skipRefresh) {
    if (await refreshSession()) {
      response = await send()
    } else {
      onSessionExpired?.()
    }
  }

  if (!response.ok) throw await parseError(response)
  if (response.status === 204) return undefined as T
  const text = await response.text()
  if (text.trim() === '') return undefined as T
  return JSON.parse(text) as T
}
