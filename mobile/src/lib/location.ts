import * as Location from 'expo-location'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Linking } from 'react-native'

export type LocationState = 'checking' | 'ready' | 'denied' | 'blocked' | 'servicesOff'

export interface Fix {
  latitude: number
  longitude: number
  accuracyMeters: number
  /** Android: el sistema marcó la lectura como simulada (apps de GPS falso). */
  mocked: boolean
}

/** Metros entre dos coordenadas (fórmula de haversine). */
export function distanceMeters(a: { latitude: number; longitude: number }, b: { latitude: number; longitude: number }): number {
  const rad = (d: number) => (d * Math.PI) / 180
  const dLat = rad(b.latitude - a.latitude)
  const dLon = rad(b.longitude - a.longitude)
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(rad(a.latitude)) * Math.cos(rad(b.latitude)) * Math.sin(dLon / 2) ** 2
  return 6371000 * 2 * Math.atan2(Math.sqrt(h), Math.sqrt(1 - h))
}

export function signalQuality(accuracy: number | null): { label: string; level: 0 | 1 | 2 | 3 | 4 } {
  if (accuracy === null) return { label: 'Buscando señal', level: 0 }
  if (accuracy <= 15) return { label: 'Excelente', level: 4 }
  if (accuracy <= 35) return { label: 'Buena', level: 3 }
  if (accuracy <= 80) return { label: 'Regular', level: 2 }
  return { label: 'Baja', level: 1 }
}

export async function readLocationState(): Promise<LocationState> {
  if (!(await Location.hasServicesEnabledAsync())) return 'servicesOff'
  const permission = await Location.getForegroundPermissionsAsync()
  if (permission.granted) return 'ready'
  return permission.canAskAgain ? 'denied' : 'blocked'
}

/** Pide el permiso; si el sistema ya no lo permite pedir, abre los Ajustes de la app. */
export async function requestLocationAccess(): Promise<LocationState> {
  const current = await readLocationState()
  if (current === 'ready') return current
  if (current === 'blocked' || current === 'servicesOff') {
    await Linking.openSettings()
    return current
  }
  const result = await Location.requestForegroundPermissionsAsync()
  if (result.granted) return readLocationState()
  return result.canAskAgain ? 'denied' : 'blocked'
}

/**
 * Obtiene una lectura fresca y lo más precisa posible: escucha el GPS hasta lograr la precisión objetivo
 * o agotar el tiempo, y devuelve la mejor lectura. Descarta lecturas viejas guardadas en caché.
 */
export function acquireFix(options: { targetAccuracy?: number; maxWaitMs?: number; onProgress?: (accuracy: number) => void } = {}): Promise<Fix> {
  const target = options.targetAccuracy ?? 25
  const maxWait = options.maxWaitMs ?? 12_000

  return new Promise<Fix>((resolve, reject) => {
    let best: Location.LocationObject | null = null
    let finished = false
    let subscription: Location.LocationSubscription | null = null
    let timer: ReturnType<typeof setTimeout> | null = null

    const finish = () => {
      if (finished) return
      finished = true
      if (timer) clearTimeout(timer)
      subscription?.remove()
      if (!best) {
        reject(new Error('No se pudo obtener tu ubicación. Revisa que el GPS esté activo e inténtalo de nuevo.'))
        return
      }
      resolve({
        latitude: best.coords.latitude,
        longitude: best.coords.longitude,
        accuracyMeters: best.coords.accuracy ?? 9999,
        mocked: best.mocked === true,
      })
    }

    timer = setTimeout(finish, maxWait)
    Location.watchPositionAsync({ accuracy: Location.Accuracy.BestForNavigation, timeInterval: 500, distanceInterval: 0 }, (position) => {
      if (Date.now() - position.timestamp > 20_000) return
      const accuracy = position.coords.accuracy ?? 9999
      if (!best || accuracy < (best.coords.accuracy ?? 9999) || position.mocked === true) best = position
      options.onProgress?.(accuracy)
      if (position.mocked === true || accuracy <= target) finish()
    })
      .then((sub) => {
        if (finished) sub.remove()
        else subscription = sub
      })
      .catch((e: unknown) => {
        finished = true
        if (timer) clearTimeout(timer)
        reject(e instanceof Error ? e : new Error('No se pudo obtener tu ubicación.'))
      })
  })
}

/** Seguimiento en vivo de la ubicación mientras la pantalla está visible (para mostrar precisión y distancia a la zona). */
export function useLiveLocation(active: boolean) {
  const [state, setState] = useState<LocationState>('checking')
  const [position, setPosition] = useState<Location.LocationObject | null>(null)
  const subscription = useRef<Location.LocationSubscription | null>(null)

  const refresh = useCallback(async () => {
    setState(await readLocationState())
  }, [])

  useEffect(() => {
    if (active) void refresh()
  }, [active, refresh])

  useEffect(() => {
    if (!active || state !== 'ready') return
    let cancelled = false
    void Location.watchPositionAsync({ accuracy: Location.Accuracy.High, timeInterval: 3000, distanceInterval: 3 }, (p) => setPosition(p)).then((sub) => {
      if (cancelled) sub.remove()
      else subscription.current = sub
    })
    return () => {
      cancelled = true
      subscription.current?.remove()
      subscription.current = null
    }
  }, [active, state])

  const request = useCallback(async () => {
    setState(await requestLocationAccess())
  }, [])

  return { state, position, request, refresh }
}
