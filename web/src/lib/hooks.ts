import { useCallback, useEffect, useState } from 'react'
import { applyBranding, DESSTI_ACCENT, DESSTI_PRIMARY } from './branding'

const prefersReducedMotion = (): boolean => window.matchMedia('(prefers-reduced-motion: reduce)').matches

/** Cuenta animada desde 0 hasta el valor. Respeta la preferencia de movimiento reducido. */
export function useCountUp(target: number, durationMs = 900): number {
  const [value, setValue] = useState(0)

  useEffect(() => {
    if (prefersReducedMotion() || durationMs <= 0) {
      setValue(target)
      return
    }
    let frame = 0
    const start = performance.now()
    const tick = (now: number) => {
      const progress = Math.min(1, (now - start) / durationMs)
      const eased = 1 - Math.pow(1 - progress, 3)
      setValue(target * eased)
      if (progress < 1) frame = requestAnimationFrame(tick)
    }
    frame = requestAnimationFrame(tick)
    return () => cancelAnimationFrame(frame)
  }, [target, durationMs])

  return value
}

/** Fecha y hora actuales, refrescadas cada `intervalMs`. */
export function useNow(intervalMs = 1000): Date {
  const [now, setNow] = useState(() => new Date())
  useEffect(() => {
    const id = window.setInterval(() => setNow(new Date()), intervalMs)
    return () => window.clearInterval(id)
  }, [intervalMs])
  return now
}

/**
 * Aplica la identidad de Dess-Ti a un contenedor (inicio de sesión y pantallas públicas), sin afectar
 * a la empresa que se cargue después. Devuelve la referencia que se asigna al elemento raíz.
 */
export function useDesstiBranding() {
  return useCallback((element: HTMLElement | null) => {
    if (element) applyBranding(DESSTI_PRIMARY, DESSTI_ACCENT, element)
  }, [])
}

/** Usa una imagen (por ejemplo, el logo de la empresa) como ícono de la pestaña; restaura el original al salir. */
export function useFavicon(url: string | null) {
  useEffect(() => {
    if (!url) return
    const link = document.querySelector<HTMLLinkElement>('link[rel="icon"]')
    if (!link) return
    const original = { href: link.href, type: link.type }
    link.href = url
    link.type = 'image/png'
    return () => {
      link.href = original.href
      link.type = original.type
    }
  }, [url])
}
