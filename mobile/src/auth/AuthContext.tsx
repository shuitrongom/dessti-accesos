import * as LocalAuthentication from 'expo-local-authentication'
import * as SecureStore from 'expo-secure-store'
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, ApiError, refreshSession, setAccessToken, setSessionExpiredHandler, storeSession, tokenStore } from '../api/client'
import type { Me, MobileAuthResponse, TwoFactorRequired } from '../api/types'
import { registerForPush, unregisterPush } from '../lib/push'

const BIO_KEY = 'dessti.biometric'

type Status = 'loading' | 'signedOut' | 'locked' | 'signedIn'

export type LoginResult = { ok: true } | { ok: false; twoFactorChallenge: string }

interface AuthState {
  status: Status
  user: Me | null
  biometricAvailable: boolean
  biometricEnabled: boolean
  login: (email: string, password: string) => Promise<LoginResult>
  completeTwoFactor: (challenge: string, code: string) => Promise<void>
  unlock: () => Promise<boolean>
  logout: () => Promise<void>
  setBiometricEnabled: (enabled: boolean) => Promise<boolean>
  reloadUser: () => Promise<void>
}

const AuthContext = createContext<AuthState | null>(null)

/** Nunca lanza: si el sistema falla al consultar Face ID o la huella, se trata como "no disponible". */
async function biometricsSupported(): Promise<boolean> {
  try {
    const [hardware, enrolled] = await Promise.all([LocalAuthentication.hasHardwareAsync(), LocalAuthentication.isEnrolledAsync()])
    return hardware && enrolled
  } catch {
    return false
  }
}

/** Face ID, huella o, si el equipo no los tiene disponibles, el código del teléfono (nunca deja al empleado sin forma de entrar). */
async function promptBiometric(reason: string): Promise<boolean> {
  try {
    const result = await LocalAuthentication.authenticateAsync({
      promptMessage: reason,
      cancelLabel: 'Cancelar',
      fallbackLabel: 'Usar código',
      disableDeviceFallback: false,
    })
    return result.success
  } catch {
    return false
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<Status>('loading')
  const [user, setUser] = useState<Me | null>(null)
  const [biometricAvailable, setBiometricAvailable] = useState(false)
  const [biometricEnabled, setBioEnabled] = useState(false)

  const clearLocal = useCallback(async () => {
    setAccessToken(null)
    await tokenStore.clear()
    setUser(null)
    setStatus('signedOut')
  }, [])

  const loadSession = useCallback(async (): Promise<boolean> => {
    let me: Me
    try {
      me = await api<Me>('/api/me')
    } catch {
      return false
    }
    // La app es solo para empleados: superadmin y cuentas sin empleado asociado usan la web.
    if (!me.employeeId) {
      await clearLocal()
      throw new ApiError(403, 'Esta app es solo para empleados. Administradores: usen la versión web.', 'not_employee')
    }
    setUser(me)
    setStatus('signedIn')
    void registerForPush()
    return true
  }, [clearLocal])

  useEffect(() => {
    setSessionExpiredHandler(() => {
      void clearLocal()
    })
    return () => setSessionExpiredHandler(null)
  }, [clearLocal])

  // Arranque: decide si hay sesión guardada y si hay que pedir biometría.
  useEffect(() => {
    void (async () => {
      try {
        const supported = await biometricsSupported()
        setBiometricAvailable(supported)
        const stored = await tokenStore.get()
        if (!stored) {
          setStatus('signedOut')
          return
        }
        const bio = supported && (await SecureStore.getItemAsync(BIO_KEY)) === '1'
        setBioEnabled(bio)
        if (bio) {
          setStatus('locked')
          return
        }
        if (!(await refreshSession()) || !(await loadSession())) setStatus('signedOut')
      } catch {
        // Cualquier falla al arrancar (llavero, red) lleva al inicio de sesión: la app nunca se queda en blanco.
        setStatus('signedOut')
      }
    })()
  }, [loadSession])

  const unlock = useCallback(async (): Promise<boolean> => {
    if (!(await promptBiometric('Desbloquea Dess-TI Accesos'))) return false
    try {
      if ((await refreshSession()) && (await loadSession())) return true
    } catch {
      // Cuenta no permitida: ya se cerró la sesión local.
    }
    setStatus('signedOut')
    return false
  }, [loadSession])

  const finishLogin = useCallback(
    async (auth: MobileAuthResponse) => {
      await storeSession(auth)
      if (!(await loadSession())) throw new ApiError(0, 'No se pudo abrir la sesión. Intenta de nuevo.')
      // Con biometría disponible se activa por defecto; se puede apagar en Perfil. Si falla, el acceso no se afecta.
      try {
        if (await biometricsSupported()) {
          await SecureStore.setItemAsync(BIO_KEY, '1')
          setBioEnabled(true)
        }
      } catch {
        // Sin desbloqueo biométrico, pero con la sesión abierta.
      }
    },
    [loadSession],
  )

  const login = useCallback(
    async (email: string, password: string): Promise<LoginResult> => {
      const result = await api<MobileAuthResponse | TwoFactorRequired>('/api/auth/login', {
        method: 'POST',
        body: { email: email.trim(), password },
        skipRefresh: true,
      })
      if ('twoFactorRequired' in result) return { ok: false, twoFactorChallenge: result.challenge }
      await finishLogin(result)
      return { ok: true }
    },
    [finishLogin],
  )

  const completeTwoFactor = useCallback(
    async (challenge: string, code: string) => {
      const auth = await api<MobileAuthResponse>('/api/auth/login/2fa', {
        method: 'POST',
        body: { challenge, code: code.trim() },
        skipRefresh: true,
      })
      await finishLogin(auth)
    },
    [finishLogin],
  )

  const logout = useCallback(async () => {
    try {
      await unregisterPush()
      const refreshToken = await tokenStore.get()
      await api('/api/auth/logout', { method: 'POST', body: { refreshToken }, skipRefresh: true })
    } catch {
      // Si no hay red, igual se cierra la sesión local.
    }
    await SecureStore.deleteItemAsync(BIO_KEY)
    setBioEnabled(false)
    await clearLocal()
  }, [clearLocal])

  const setBiometricEnabled = useCallback(async (enabled: boolean): Promise<boolean> => {
    if (enabled) {
      if (!(await promptBiometric('Confirma para activar el desbloqueo biométrico'))) return false
      await SecureStore.setItemAsync(BIO_KEY, '1')
    } else {
      await SecureStore.deleteItemAsync(BIO_KEY)
    }
    setBioEnabled(enabled)
    return true
  }, [])

  const reloadUser = useCallback(async () => {
    setUser(await api<Me>('/api/me'))
  }, [])

  const value = useMemo<AuthState>(
    () => ({ status, user, biometricAvailable, biometricEnabled, login, completeTwoFactor, unlock, logout, setBiometricEnabled, reloadUser }),
    [status, user, biometricAvailable, biometricEnabled, login, completeTwoFactor, unlock, logout, setBiometricEnabled, reloadUser],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth debe usarse dentro de AuthProvider')
  return ctx
}
