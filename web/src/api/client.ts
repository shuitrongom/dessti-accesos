import type { AuthResponse } from './types'

/** Error normalizado de la API (ProblemDetails de ASP.NET Core). */
export class ApiError extends Error {
  readonly status: number
  readonly code: string | undefined
  readonly fieldErrors: Record<string, string[]> | undefined

  constructor(status: number, message: string, code?: string, fieldErrors?: Record<string, string[]>) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.fieldErrors = fieldErrors
  }
}

// El access token vive solo en memoria: no se guarda en localStorage, por lo que un XSS no puede robarlo
// para reutilizarlo después. La sesión se restaura con el refresh token (cookie HttpOnly).
let accessToken: string | null = null
let refreshInFlight: Promise<boolean> | null = null

export const SESSION_EXPIRED_EVENT = 'dessti:session-expired'

export function setAccessToken(token: string | null): void {
  accessToken = token
}

/**
 * Token vigente para el canal en tiempo real. Si no hay o venció, lo renueva primero
 * (SignalR lo pide en cada conexión y reconexión).
 */
export async function currentAccessToken(): Promise<string> {
  if (!accessToken || expiresWithin(accessToken, 60)) await refreshSession()
  return accessToken ?? ''
}

/** Lee la expiración del JWT (sin validarlo: eso lo hace el servidor) para renovarlo a tiempo. */
export function expiresWithin(token: string, seconds: number): boolean {
  try {
    const payload = token.split('.')[1]
    if (!payload) return true
    const json = JSON.parse(atob(payload.replace(/-/g, '+').replace(/_/g, '/'))) as { exp?: number }
    return typeof json.exp !== 'number' || json.exp * 1000 - Date.now() < seconds * 1000
  } catch {
    return true
  }
}

interface ProblemBody {
  title?: string
  code?: string
  errors?: Record<string, string[]>
}

export async function parseError(response: Response): Promise<ApiError> {
  let body: ProblemBody = {}
  try {
    body = (await response.json()) as ProblemBody
  } catch {
    // La respuesta no era JSON; se usa el mensaje genérico.
  }
  const fallback = response.status >= 500 ? 'Ocurrió un error en el servidor. Intenta de nuevo.' : 'No se pudo completar la operación.'
  const message = body.errors ? 'Revisa los datos capturados.' : (body.title ?? fallback)
  return new ApiError(response.status, message, body.code, body.errors)
}

/** Renueva el access token. Varias peticiones simultáneas comparten una sola renovación. */
export function refreshSession(): Promise<boolean> {
  refreshInFlight ??= (async () => {
    try {
      const response = await fetch('/api/auth/refresh', { method: 'POST', credentials: 'same-origin' })
      if (!response.ok) {
        accessToken = null
        return false
      }
      const data = (await response.json()) as AuthResponse
      accessToken = data.accessToken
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
  /** Evita el reintento automático con refresh (login, refresh y logout). */
  skipRefresh?: boolean
  signal?: AbortSignal
}

/** Envía una petición autenticada con una sola renovación de sesión si el token venció. */
async function authorizedFetch(path: string, init: RequestInit): Promise<Response> {
  const send = (): Promise<Response> => {
    const headers = new Headers(init.headers)
    if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`)
    return fetch(path, { ...init, headers, credentials: 'same-origin' })
  }
  let response = await send()
  if (response.status === 401) {
    if (await refreshSession()) {
      response = await send()
    } else {
      window.dispatchEvent(new Event(SESSION_EXPIRED_EVENT))
    }
  }
  if (!response.ok) throw await parseError(response)
  return response
}

/** Descarga un archivo generado por el servidor (PDF, Excel) usando la sesión en memoria. */
export async function downloadFile(path: string, fallbackName: string): Promise<void> {
  const response = await authorizedFetch(path, { headers: { Accept: '*/*' } })
  const disposition = response.headers.get('Content-Disposition') ?? ''
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition)
  const name = match?.[1] ? decodeURIComponent(match[1]) : fallbackName
  const url = URL.createObjectURL(await response.blob())
  const link = document.createElement('a')
  link.href = url
  link.download = name
  document.body.append(link)
  link.click()
  link.remove()
  // El navegador necesita un instante para iniciar la descarga antes de liberar el objeto.
  setTimeout(() => URL.revokeObjectURL(url), 10_000)
}

/** Sube un archivo con multipart/form-data y devuelve la respuesta JSON. */
export async function uploadFile<T>(path: string, file: File, method: 'POST' | 'PUT' = 'POST'): Promise<T> {
  const form = new FormData()
  form.append('file', file)
  const response = await authorizedFetch(path, { method, body: form, headers: { Accept: 'application/json' } })
  return (await response.json()) as T
}

/** Sube un archivo junto con otros campos del formulario. */
export async function uploadForm<T>(path: string, file: File, fields: Record<string, string | null | undefined>): Promise<T> {
  const form = new FormData()
  form.append('file', file)
  for (const [key, value] of Object.entries(fields)) {
    if (value !== null && value !== undefined && value !== '') form.append(key, value)
  }
  const response = await authorizedFetch(path, { method: 'POST', body: form, headers: { Accept: 'application/json' } })
  return (await response.json()) as T
}

/** Descarga un recurso protegido como Blob (por ejemplo, el logo de la empresa para mostrarlo en un <img>). */
export async function fetchBlob(path: string): Promise<Blob> {
  const response = await authorizedFetch(path, { headers: { Accept: 'image/*' } })
  return response.blob()
}

export async function api<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const send = (): Promise<Response> => {
    const headers: Record<string, string> = { Accept: 'application/json' }
    if (options.body !== undefined) headers['Content-Type'] = 'application/json'
    if (accessToken) headers.Authorization = `Bearer ${accessToken}`
    const init: RequestInit = { method: options.method ?? 'GET', headers, credentials: 'same-origin' }
    if (options.body !== undefined) init.body = JSON.stringify(options.body)
    if (options.signal) init.signal = options.signal
    return fetch(path, init)
  }

  let response = await send()

  if (response.status === 401 && !options.skipRefresh) {
    if (await refreshSession()) {
      response = await send()
    } else {
      window.dispatchEvent(new Event(SESSION_EXPIRED_EVENT))
    }
  }

  if (!response.ok) throw await parseError(response)
  if (response.status === 204) return undefined as T
  // Algunos endpoints responden 202/200 sin cuerpo (p. ej. forgot-password): no es un error.
  const text = await response.text()
  if (text.trim() === '') return undefined as T
  return JSON.parse(text) as T
}
