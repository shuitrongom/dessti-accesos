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
  try {
    await tokenStore.set(auth.refreshToken)
  } catch {
    // Si el llavero del teléfono falla, la sesión funciona mientras la app esté abierta (no se conserva al cerrarla).
  }
}

/** Renueva la sesión con el refresh token guardado. Las llamadas simultáneas comparten una sola renovación. */
export function refreshSession(): Promise<boolean> {
  refreshInFlight ??= (async () => {
    try {
      const refreshToken = await tokenStore.get()
      if (!refreshToken) return false
      const response = await fetchWithTimeout(`${API_URL}/api/auth/refresh`, {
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

const REQUEST_TIMEOUT_MS = 25_000

/** Una petición con tiempo límite: una red que bloquea el puerto no debe dejar la pantalla esperando sin fin. */
async function fetchWithTimeout(url: string, init: RequestInit, timeoutMs = REQUEST_TIMEOUT_MS): Promise<Response> {
  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(), timeoutMs)
  try {
    return await fetch(url, { ...init, signal: controller.signal })
  } catch (e) {
    if (controller.signal.aborted) {
      throw new ApiError(0, 'El servidor no respondió a tiempo. Tu red puede estar bloqueando la conexión: prueba con otra red (datos móviles o Wi-Fi).', 'timeout')
    }
    throw new ApiError(0, 'No se pudo conectar con el servidor. Revisa tu internet e inténtalo de nuevo.', 'network')
  } finally {
    clearTimeout(timer)
  }
}

/** Prueba de conexión para soporte: indica si el teléfono alcanza al servidor y qué error recibe si no. */
export async function diagnoseConnection(): Promise<{ ok: boolean; detail: string }> {
  const started = Date.now()
  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(), 12_000)
  try {
    const response = await fetch(`${API_URL}/health`, { headers: { 'X-Client': 'mobile' }, signal: controller.signal })
    clearTimeout(timer)
    return { ok: response.ok, detail: `Servidor alcanzado (HTTP ${response.status}) en ${Date.now() - started} ms.\n${API_URL}` }
  } catch (e) {
    clearTimeout(timer)
    const reason = controller.signal.aborted ? 'Tiempo de espera agotado (12 s).' : e instanceof Error ? `${e.name}: ${e.message}` : String(e)
    return {
      ok: false,
      detail: `No se pudo alcanzar el servidor (${Date.now() - started} ms).\n${API_URL}\n\n${reason}\n\nSi estás en un Wi-Fi de oficina o público, prueba con datos móviles: algunas redes bloquean el puerto 8011.`,
    }
  }
}

export async function api<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const agent = await getUserAgent()
  const send = (): Promise<Response> => {
    const headers: Record<string, string> = { Accept: 'application/json', 'X-Client': 'mobile', 'User-Agent': agent }
    if (options.body !== undefined) headers['Content-Type'] = 'application/json'
    if (accessToken) headers.Authorization = `Bearer ${accessToken}`
    const init: RequestInit = { method: options.method ?? 'GET', headers }
    if (options.body !== undefined) init.body = JSON.stringify(options.body)
    return fetchWithTimeout(`${API_URL}${path}`, init)
  }

  let response = await send()

  if (response.status === 401 && !options.skipRefresh) {
    if (await refreshSession()) {
      response = await send()
    } else {
      onSessionExpired?.()
    }
  }

  return readBody<T>(response)
}

async function readBody<T>(response: Response): Promise<T> {
  if (!response.ok) throw await parseError(response)
  if (response.status === 204) return undefined as T
  const text = await response.text()
  if (text.trim() === '') return undefined as T
  return JSON.parse(text) as T
}


