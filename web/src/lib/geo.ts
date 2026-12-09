import { useEffect, useState } from 'react'

export interface Coordinates {
  latitude: number
  longitude: number
}

/**
 * Obtiene la ubicación del navegador. Es opcional: si el usuario la niega o tarda demasiado,
 * se devuelve null y el acceso se registra sin coordenadas.
 */
export function getPosition(timeoutMs = 7000): Promise<(Coordinates & { accuracy: number }) | null> {
  if (!('geolocation' in navigator)) return Promise.resolve(null)
  return new Promise((resolve) => {
    navigator.geolocation.getCurrentPosition(
      (position) =>
        resolve({ latitude: position.coords.latitude, longitude: position.coords.longitude, accuracy: position.coords.accuracy }),
      () => resolve(null),
      { enableHighAccuracy: true, timeout: timeoutMs, maximumAge: 30_000 },
    )
  })
}

export interface LivePosition extends Coordinates {
  /** Precisión estimada del GPS, en metros. */
  accuracy: number
}

/**
 * Sigue la ubicación mientras `enabled` sea verdadero (por ejemplo, para mostrar la distancia a la sede).
 * `denied` indica que el usuario negó el permiso.
 */
export function useWatchPosition(enabled: boolean): { position: LivePosition | null; denied: boolean } {
  const [state, setState] = useState<{ position: LivePosition | null; denied: boolean }>({ position: null, denied: false })

  useEffect(() => {
    if (!enabled || !('geolocation' in navigator)) return
    const id = navigator.geolocation.watchPosition(
      (p) =>
        setState({
          position: { latitude: p.coords.latitude, longitude: p.coords.longitude, accuracy: p.coords.accuracy },
          denied: false,
        }),
      (error) => setState((current) => ({ ...current, denied: error.code === error.PERMISSION_DENIED })),
      { enableHighAccuracy: true, maximumAge: 5_000, timeout: 20_000 },
    )
    return () => navigator.geolocation.clearWatch(id)
  }, [enabled])

  return state
}
