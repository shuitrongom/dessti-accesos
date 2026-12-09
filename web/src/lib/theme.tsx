import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'

/**
 * light / dark: fijos. auto: por horario (claro de día, oscuro en la tarde-noche). system: sigue al sistema operativo.
 */
export type ThemeMode = 'light' | 'dark' | 'auto' | 'system'

/** Horario del modo automático, en hora local "HH:MM". */
export interface ThemeSchedule {
  lightFrom: string
  darkFrom: string
}

const STORAGE_KEY = 'dessti:theme'
const SCHEDULE_KEY = 'dessti:theme-schedule'

export const DEFAULT_SCHEDULE: ThemeSchedule = { lightFrom: '07:00', darkFrom: '19:00' }

interface ThemeContextValue {
  mode: ThemeMode
  resolved: 'light' | 'dark'
  setMode: (mode: ThemeMode) => void
  schedule: ThemeSchedule
  setSchedule: (schedule: ThemeSchedule) => void
  /** En modo automático: cuándo será el próximo cambio ("HH:MM") y a qué tema. */
  nextChange: { at: string; to: 'light' | 'dark' } | null
}

const ThemeContext = createContext<ThemeContextValue | null>(null)

const isTime = (value: unknown): value is string => typeof value === 'string' && /^([01]\d|2[0-3]):[0-5]\d$/.test(value)

const minutes = (time: string) => {
  const [h, m] = time.split(':').map(Number)
  return (h ?? 0) * 60 + (m ?? 0)
}

/**
 * Tema que corresponde a esta hora según el horario. Admite horarios que cruzan la medianoche
 * (por ejemplo, claro desde las 20:00 para turnos nocturnos). Si ambas horas coinciden, queda claro.
 */
export function scheduledTheme(now: Date, schedule: ThemeSchedule): 'light' | 'dark' {
  const current = now.getHours() * 60 + now.getMinutes()
  const light = minutes(schedule.lightFrom)
  const dark = minutes(schedule.darkFrom)
  if (light === dark) return 'light'
  const inLight = light < dark ? current >= light && current < dark : current >= light || current < dark
  return inLight ? 'light' : 'dark'
}

function readMode(): ThemeMode {
  try {
    const value = localStorage.getItem(STORAGE_KEY)
    return value === 'light' || value === 'dark' || value === 'system' || value === 'auto' ? value : 'auto'
  } catch {
    return 'auto'
  }
}

export function readSchedule(): ThemeSchedule {
  try {
    const value: unknown = JSON.parse(localStorage.getItem(SCHEDULE_KEY) ?? 'null')
    if (value && typeof value === 'object' && 'lightFrom' in value && 'darkFrom' in value) {
      const { lightFrom, darkFrom } = value as Record<string, unknown>
      if (isTime(lightFrom) && isTime(darkFrom)) return { lightFrom, darkFrom }
    }
  } catch {
    // Valor dañado: se usa el horario por defecto.
  }
  return DEFAULT_SCHEDULE
}

const media = () => window.matchMedia('(prefers-color-scheme: dark)')

/** Milisegundos hasta el inicio del siguiente minuto: el modo automático cambia justo a la hora indicada. */
const untilNextMinute = () => 60_000 - (Date.now() % 60_000) + 50

export function ThemeProvider({ children }: { children: ReactNode }) {
  const [mode, setModeState] = useState<ThemeMode>(readMode)
  const [schedule, setScheduleState] = useState<ThemeSchedule>(readSchedule)
  const [systemDark, setSystemDark] = useState(() => media().matches)
  const [now, setNow] = useState(() => new Date())

  useEffect(() => {
    const query = media()
    const onChange = (event: MediaQueryListEvent) => setSystemDark(event.matches)
    query.addEventListener('change', onChange)
    return () => query.removeEventListener('change', onChange)
  }, [])

  // Reloj por minuto solo en modo automático; al volver a la pestaña se reevalúa de inmediato.
  useEffect(() => {
    if (mode !== 'auto') return
    let timer = 0
    const tick = () => {
      setNow(new Date())
      timer = window.setTimeout(tick, untilNextMinute())
    }
    timer = window.setTimeout(tick, untilNextMinute())
    const onVisible = () => document.visibilityState === 'visible' && setNow(new Date())
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      window.clearTimeout(timer)
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [mode])

  const resolved: 'light' | 'dark' =
    mode === 'auto' ? scheduledTheme(now, schedule) : mode === 'system' ? (systemDark ? 'dark' : 'light') : mode

  useEffect(() => {
    const root = document.documentElement
    // Transición suave también cuando el cambio lo hace el horario.
    root.classList.add('theme-transition')
    root.dataset.theme = resolved
    root.style.colorScheme = resolved
    document.querySelector('meta[name="theme-color"]')?.setAttribute('content', resolved === 'dark' ? '#070f1c' : '#1E3A8A')
    const timer = window.setTimeout(() => root.classList.remove('theme-transition'), 350)
    return () => window.clearTimeout(timer)
  }, [resolved])

  const setMode = useCallback((next: ThemeMode) => {
    setModeState(next)
    setNow(new Date())
    try {
      localStorage.setItem(STORAGE_KEY, next)
    } catch {
      // Almacenamiento no disponible (modo privado): el tema dura solo esta sesión.
    }
  }, [])

  const setSchedule = useCallback((next: ThemeSchedule) => {
    if (!isTime(next.lightFrom) || !isTime(next.darkFrom)) return
    setScheduleState(next)
    setNow(new Date())
    try {
      localStorage.setItem(SCHEDULE_KEY, JSON.stringify(next))
    } catch {
      // Sin almacenamiento: el horario dura solo esta sesión.
    }
  }, [])

  const nextChange = useMemo(() => {
    if (mode !== 'auto' || schedule.lightFrom === schedule.darkFrom) return null
    return resolved === 'light' ? { at: schedule.darkFrom, to: 'dark' as const } : { at: schedule.lightFrom, to: 'light' as const }
  }, [mode, resolved, schedule])

  const value = useMemo(
    () => ({ mode, resolved, setMode, schedule, setSchedule, nextChange }),
    [mode, resolved, setMode, schedule, setSchedule, nextChange],
  )
  return <ThemeContext.Provider value={value}>{children}</ThemeContext.Provider>
}

export function useTheme(): ThemeContextValue {
  const context = useContext(ThemeContext)
  if (!context) throw new Error('useTheme debe usarse dentro de ThemeProvider.')
  return context
}
