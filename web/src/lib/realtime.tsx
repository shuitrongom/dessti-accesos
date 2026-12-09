import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from '@microsoft/signalr'
import { useQueryClient } from '@tanstack/react-query'
import { createContext, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { currentAccessToken } from '../api/client'
import { keys } from '../api/queries'
import type { AccessKind } from '../api/types'

export interface AccessActivity {
  employeeId: string
  employeeName: string
  kind: AccessKind
  occurredAtUtc: string
  withinGeofence: boolean | null
  source: string
}

export type RealtimeStatus = 'connecting' | 'live' | 'reconnecting' | 'offline'

interface RealtimeContextValue {
  status: RealtimeStatus
  /** Actividad reciente recibida en esta sesión (la más nueva primero). */
  activity: AccessActivity[]
}

const RealtimeContext = createContext<RealtimeContextValue>({ status: 'offline', activity: [] })

const MAX_ACTIVITY = 20

/**
 * Conexión en tiempo real con la empresa. Al llegar un acceso refresca la jornada y la asistencia
 * (agrupando ráfagas para no saturar la API) y lo agrega al feed en vivo. Se reconecta sola con espera
 * progresiva; si el canal cae, la app sigue funcionando con consultas normales.
 */
export function RealtimeProvider({ enabled, children }: { enabled: boolean; children: ReactNode }) {
  const client = useQueryClient()
  const [status, setStatus] = useState<RealtimeStatus>('offline')
  const [activity, setActivity] = useState<AccessActivity[]>([])
  const refreshTimer = useRef<number | undefined>(undefined)

  useEffect(() => {
    if (!enabled) return

    const refresh = () => {
      window.clearTimeout(refreshTimer.current)
      refreshTimer.current = window.setTimeout(() => {
        void client.invalidateQueries({ queryKey: keys.today })
        void client.invalidateQueries({ queryKey: keys.attendance })
      }, 400)
    }

    const connection: HubConnection = new HubConnectionBuilder()
      .withUrl('/hubs/attendance', { accessTokenFactory: currentAccessToken })
      .withAutomaticReconnect([0, 2_000, 5_000, 10_000, 20_000, 30_000])
      .configureLogging(LogLevel.Warning)
      .build()

    connection.on('accessRegistered', (event: AccessActivity) => {
      setActivity((current) => [event, ...current].slice(0, MAX_ACTIVITY))
      refresh()
    })
    connection.onreconnecting(() => setStatus('reconnecting'))
    connection.onreconnected(() => {
      setStatus('live')
      refresh() // Pudo haber actividad mientras no había conexión.
    })
    connection.onclose(() => setStatus('offline'))

    let cancelled = false
    let retry: number | undefined
    const start = async (attempt = 0) => {
      if (cancelled) return
      setStatus(attempt === 0 ? 'connecting' : 'reconnecting')
      try {
        await connection.start()
        if (!cancelled) setStatus('live')
      } catch {
        // El primer intento puede fallar (red, servidor reiniciando): se reintenta con espera creciente.
        if (!cancelled) retry = window.setTimeout(() => void start(attempt + 1), Math.min(30_000, 2_000 * 2 ** attempt))
      }
    }
    void start()

    return () => {
      cancelled = true
      window.clearTimeout(retry)
      window.clearTimeout(refreshTimer.current)
      if (connection.state !== HubConnectionState.Disconnected) void connection.stop()
    }
  }, [enabled, client])

  const value = useMemo(() => ({ status: enabled ? status : 'offline', activity }), [enabled, status, activity])
  return <RealtimeContext.Provider value={value}>{children}</RealtimeContext.Provider>
}

export function useRealtime(): RealtimeContextValue {
  return useContext(RealtimeContext)
}
