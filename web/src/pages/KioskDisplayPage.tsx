import { CircleCheck, Coffee, Maximize2, MonitorSmartphone, ScanLine, Timer, UserCheck } from 'lucide-react'
import { useEffect, useState } from 'react'
import { parseError } from '../api/client'
import type { AccessKind, KioskDisplay } from '../api/types'
import { QrCode } from '../components/QrCode'
import { useNow } from '../lib/hooks'

const TOKEN_KEY = 'dessti.kiosk.token'
const POLL_MS = 4000

const kindCopy: Record<AccessKind, { text: string; icon: typeof UserCheck }> = {
  CheckIn: { text: 'registró su entrada', icon: UserCheck },
  MealStart: { text: 'salió a comer', icon: Coffee },
  MealEnd: { text: 'regresó de comer', icon: Timer },
  CheckOut: { text: 'registró su salida', icon: CircleCheck },
}

/** Lee el token del enlace de vinculación (#t=…), lo guarda en la tableta y lo quita de la barra de direcciones. */
function readToken(): string | null {
  const match = /[#&]t=([^&]+)/.exec(window.location.hash)
  if (match?.[1]) {
    const token = decodeURIComponent(match[1])
    localStorage.setItem(TOKEN_KEY, token)
    history.replaceState(null, '', window.location.pathname)
    return token
  }

  return localStorage.getItem(TOKEN_KEY)
}

/**
 * Pantalla de la tableta del kiosco. Sin usuario: se autentica con el token de vinculación (en un encabezado, nunca en
 * la URL). Muestra un QR que cambia cada 20 segundos y confirma en pantalla quién acaba de registrar.
 */
export function KioskDisplayPage() {
  const [token] = useState(readToken)
  const [display, setDisplay] = useState<KioskDisplay | null>(null)
  const [error, setError] = useState<string | null>(null)
  const now = useNow(250)

  useEffect(() => {
    if (!token) return
    let cancelled = false
    let timer: number | undefined

    const load = async () => {
      try {
        const response = await fetch('/api/kiosk/display', {
          headers: { Accept: 'application/json', 'X-Kiosk-Token': token },
          cache: 'no-store',
        })
        if (!response.ok) throw await parseError(response)
        const data = (await response.json()) as KioskDisplay
        if (!cancelled) {
          setDisplay(data)
          setError(null)
        }
      } catch (err) {
        if (!cancelled) setError(err instanceof Error ? err.message : 'Sin conexión con el servidor.')
      } finally {
        if (!cancelled) timer = window.setTimeout(() => void load(), POLL_MS)
      }
    }

    void load()
    return () => {
      cancelled = true
      window.clearTimeout(timer)
    }
  }, [token])

  // La pantalla no debe apagarse mientras el kiosco está abierto.
  useEffect(() => {
    let lock: { release: () => Promise<void> } | null = null
    const nav = navigator as Navigator & { wakeLock?: { request: (type: 'screen') => Promise<{ release: () => Promise<void> }> } }
    void nav.wakeLock?.request('screen').then((l) => (lock = l)).catch(() => undefined)
    return () => void lock?.release()
  }, [])

  if (!token) {
    return (
      <Shell>
        <div className="max-w-lg text-center">
          <MonitorSmartphone className="mx-auto size-16 text-accent-400" aria-hidden="true" />
          <h1 className="mt-4 text-3xl font-extrabold">Kiosco sin vincular</h1>
          <p className="mt-2 text-white/70">Abre en esta tableta el enlace de vinculación que genera el administrador en Parámetros › Kioscos.</p>
        </div>
      </Shell>
    )
  }

  const remaining = display ? Math.max(0, new Date(display.expiresAtUtc).getTime() - now.getTime()) : 0
  const progress = display ? remaining / (display.slotSeconds * 1000) : 0

  return (
    <Shell primary={display?.primaryColor} accent={display?.accentColor}>
      <button
        type="button"
        onClick={() => void document.documentElement.requestFullscreen?.().catch(() => undefined)}
        className="absolute right-5 top-5 rounded-xl bg-white/10 p-2.5 text-white/80 hover:bg-white/20"
        aria-label="Pantalla completa"
      >
        <Maximize2 className="size-5" aria-hidden="true" />
      </button>

      <div className="grid w-full max-w-6xl items-center gap-10 px-6 lg:grid-cols-[1fr_auto]">
        <div>
          <p className="text-sm font-semibold uppercase tracking-[0.2em] text-white/60">{display?.companyName ?? 'Dessti Accesos'}</p>
          <h1 className="mt-2 text-4xl font-extrabold tracking-tight sm:text-5xl">{display?.kioskName ?? 'Kiosco'}</h1>
          {display?.siteName && <p className="mt-1 text-lg text-white/70">{display.siteName}</p>}
          <p className="mt-8 text-7xl font-extrabold tabular-nums tracking-tight sm:text-8xl">
            {now.toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', hour12: false })}
          </p>
          <p className="mt-1 text-lg capitalize text-white/70">{now.toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'long' })}</p>

          <div className="mt-10 flex items-start gap-3 rounded-3xl bg-white/10 p-5 backdrop-blur">
            <ScanLine className="mt-1 size-7 shrink-0" style={{ color: display?.accentColor }} aria-hidden="true" />
            <div>
              <p className="text-xl font-bold">Escanea con la cámara de tu celular</p>
              <p className="text-white/70">Se abre tu sesión de Dessti Accesos y eliges entrada, comida o salida. El código cambia cada {display?.slotSeconds ?? 20} segundos.</p>
            </div>
          </div>

          <ul aria-live="polite" className="mt-6 space-y-2">
            {display?.recent.map((r) => {
              const { text, icon: Icon } = kindCopy[r.kind]
              return (
                <li key={`${r.firstName}-${r.occurredAtUtc}`} className="flex animate-fade-up items-center gap-3 rounded-2xl bg-emerald-500/15 px-4 py-3 text-lg">
                  <Icon className="size-6 text-emerald-300" aria-hidden="true" />
                  <span>
                    <strong>{r.firstName}</strong> {text}
                  </span>
                  <span className="ml-auto tabular-nums text-white/60">
                    {new Date(r.occurredAtUtc).toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', hour12: false })}
                  </span>
                </li>
              )
            })}
          </ul>
        </div>

        <div className="mx-auto flex flex-col items-center">
          <div className="relative rounded-[2.5rem] bg-white p-5 shadow-[0_40px_120px_-30px_rgba(0,0,0,0.6)]">
            {display ? (
              <QrCode value={display.checkUrl} label="Código QR para registrar asistencia" className="size-[min(70vw,24rem)]" />
            ) : (
              <div className="grid size-[min(70vw,24rem)] place-items-center text-slate-400">Cargando…</div>
            )}
          </div>
          <div className="mt-5 h-2 w-64 overflow-hidden rounded-full bg-white/15" aria-hidden="true">
            <div className="h-full rounded-full transition-[width] duration-200" style={{ width: `${progress * 100}%`, backgroundColor: display?.accentColor ?? '#60A5FA' }} />
          </div>
          <p className="mt-2 text-sm tabular-nums text-white/60">Nuevo código en {Math.ceil(remaining / 1000)} s</p>
          {error && <p role="alert" className="mt-4 max-w-sm rounded-xl bg-red-500/20 px-4 py-2 text-center text-sm text-red-100">{error}</p>}
        </div>
      </div>
    </Shell>
  )
}

function Shell({ children, primary, accent }: { children: React.ReactNode; primary?: string | undefined; accent?: string | undefined }) {
  return (
    <main
      className="relative grid min-h-dvh place-items-center overflow-hidden text-white"
      style={{ background: `radial-gradient(circle at 20% 10%, ${accent ?? '#60A5FA'}33, transparent 45%), ${primary ?? '#1E3A8A'}` }}
    >
      <div className="grid-tech absolute inset-0 opacity-40" aria-hidden="true" />
      <div className="relative w-full py-10">{children}</div>
    </main>
  )
}
