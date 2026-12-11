import { useQueryClient } from '@tanstack/react-query'
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, refreshSession, SESSION_EXPIRED_EVENT, setAccessToken } from '../api/client'
import type { AuthResponse, Me, Role } from '../api/types'

type Status = 'loading' | 'anonymous' | 'authenticated'

interface AuthState {
  status: Status
  user: Me | null
  /** Devuelve el reto del segundo factor, o null si la sesión ya quedó abierta. */
  login: (email: string, password: string) => Promise<string | null>
  verifyTwoFactor: (challenge: string, code: string) => Promise<void>
  logout: () => Promise<void>
  changePassword: (currentPassword: string, newPassword: string) => Promise<void>
  /** Vuelve a leer los datos del usuario (por ejemplo, tras cambiar su foto). */
  reloadUser: () => Promise<void>
  /** Administrador de grupo: entra a una empresa del grupo, o vuelve a la vista del grupo con null. */
  switchCompany: (tenantId: string | null) => Promise<void>
  hasRole: (...roles: Role[]) => boolean
}

const AuthContext = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const client = useQueryClient()
  const [status, setStatus] = useState<Status>('loading')
  const [user, setUser] = useState<Me | null>(null)

  const clearSession = useCallback(() => {
    setAccessToken(null)
    setUser(null)
    setStatus('anonymous')
    client.clear()
  }, [client])

  // Al abrir la aplicación se intenta restaurar la sesión con la cookie del refresh token.
  useEffect(() => {
    let cancelled = false
    void (async () => {
      const restored = await refreshSession()
      if (cancelled) return
      if (!restored) {
        setStatus('anonymous')
        return
      }
      try {
        const me = await api<Me>('/api/me')
        if (cancelled) return
        setUser(me)
        setStatus('authenticated')
      } catch {
        if (!cancelled) clearSession()
      }
    })()
    return () => {
      cancelled = true
    }
  }, [clearSession])

  // Si una petición no puede renovar la sesión, se cierra la sesión localmente.
  useEffect(() => {
    window.addEventListener(SESSION_EXPIRED_EVENT, clearSession)
    return () => window.removeEventListener(SESSION_EXPIRED_EVENT, clearSession)
  }, [clearSession])

  const startSession = useCallback(async (auth: AuthResponse) => {
    setAccessToken(auth.accessToken)
    const me = await api<Me>('/api/me')
    setUser(me)
    setStatus('authenticated')
  }, [])

  /** Primer paso. Si la cuenta tiene segundo factor devuelve el reto y la sesión aún no se abre. */
  const login = useCallback(
    async (email: string, password: string): Promise<string | null> => {
      const response = await api<AuthResponse | { twoFactorRequired: true; challenge: string }>('/api/auth/login', {
        method: 'POST',
        body: { email, password },
        skipRefresh: true,
      })
      if ('twoFactorRequired' in response) return response.challenge
      await startSession(response)
      return null
    },
    [startSession],
  )

  const verifyTwoFactor = useCallback(
    async (challenge: string, code: string) => {
      const auth = await api<AuthResponse>('/api/auth/login/2fa', { method: 'POST', body: { challenge, code }, skipRefresh: true })
      await startSession(auth)
    },
    [startSession],
  )

  const logout = useCallback(async () => {
    try {
      await api<void>('/api/auth/logout', { method: 'POST', skipRefresh: true })
    } finally {
      clearSession()
    }
  }, [clearSession])

  /** Cambia la contraseña; el servidor cierra las demás sesiones y entrega una sesión nueva. */
  const changePassword = useCallback(async (currentPassword: string, newPassword: string) => {
    const auth = await api<AuthResponse>('/api/auth/change-password', {
      method: 'POST',
      body: { currentPassword, newPassword },
      skipRefresh: true,
    })
    setAccessToken(auth.accessToken)
    setUser(await api<Me>('/api/me'))
  }, [])

  const reloadUser = useCallback(async () => {
    setUser(await api<Me>('/api/me'))
  }, [])

  // Al cambiar de empresa se descarta todo lo cacheado: los datos de una empresa nunca se muestran en otra.
  const switchCompany = useCallback(
    async (tenantId: string | null) => {
      const auth = await api<AuthResponse>('/api/auth/switch-company', { method: 'POST', body: { tenantId }, skipRefresh: true })
      client.clear()
      setAccessToken(auth.accessToken)
      setUser(await api<Me>('/api/me'))
    },
    [client],
  )

  const value = useMemo<AuthState>(
    () => ({
      status,
      user,
      login,
      verifyTwoFactor,
      logout,
      changePassword,
      reloadUser,
      switchCompany,
      hasRole: (...roles) => roles.some((role) => user?.roles.includes(role)),
    }),
    [status, user, login, verifyTwoFactor, logout, changePassword, reloadUser, switchCompany],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthState {
  const context = useContext(AuthContext)
  if (!context) throw new Error('useAuth debe usarse dentro de <AuthProvider>.')
  return context
}
