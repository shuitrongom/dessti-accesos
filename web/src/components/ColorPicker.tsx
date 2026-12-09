import clsx from 'clsx'
import { Check, Pipette } from 'lucide-react'
import { useCallback, useEffect, useId, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react'
import { isHex } from '../lib/branding'

/* ───────────── Conversión de color (HSV ↔ hex) ───────────── */

interface Hsv {
  h: number // 0–360
  s: number // 0–1
  v: number // 0–1
}

export function hexToHsv(hex: string): Hsv {
  const r = parseInt(hex.slice(1, 3), 16) / 255
  const g = parseInt(hex.slice(3, 5), 16) / 255
  const b = parseInt(hex.slice(5, 7), 16) / 255
  const max = Math.max(r, g, b)
  const min = Math.min(r, g, b)
  const d = max - min
  let h = 0
  if (d !== 0) {
    if (max === r) h = ((g - b) / d) % 6
    else if (max === g) h = (b - r) / d + 2
    else h = (r - g) / d + 4
    h *= 60
    if (h < 0) h += 360
  }
  return { h, s: max === 0 ? 0 : d / max, v: max }
}

export function hsvToHex({ h, s, v }: Hsv): string {
  const c = v * s
  const x = c * (1 - Math.abs(((h / 60) % 2) - 1))
  const m = v - c
  const [r, g, b] =
    h < 60 ? [c, x, 0] : h < 120 ? [x, c, 0] : h < 180 ? [0, c, x] : h < 240 ? [0, x, c] : h < 300 ? [x, 0, c] : [c, 0, x]
  const hex = (n: number) =>
    Math.round((n + m) * 255)
      .toString(16)
      .padStart(2, '0')
  return `#${hex(r)}${hex(g)}${hex(b)}`.toUpperCase()
}

const clamp = (n: number, min: number, max: number) => Math.min(max, Math.max(min, n))

const RECENT_KEY = 'dessti:recent-colors'

function readRecent(): string[] {
  try {
    const value = JSON.parse(localStorage.getItem(RECENT_KEY) ?? '[]') as unknown
    return Array.isArray(value) ? value.filter((c): c is string => typeof c === 'string' && isHex(c)).slice(0, 8) : []
  } catch {
    return []
  }
}

function rememberColor(hex: string) {
  try {
    const next = [hex, ...readRecent().filter((c) => c !== hex)].slice(0, 8)
    localStorage.setItem(RECENT_KEY, JSON.stringify(next))
  } catch {
    // Sin almacenamiento: los recientes no se guardan.
  }
}

interface EyeDropperResult {
  sRGBHex: string
}

declare global {
  interface Window {
    EyeDropper?: new () => { open: () => Promise<EyeDropperResult> }
  }
}

/* ───────────── Selector ───────────── */

/**
 * Selector de color premium: área de saturación y brillo, barra de tono, hexadecimal, gotero y recientes.
 * Accesible con teclado (flechas en el área y en el tono; Mayús para pasos largos).
 */
export function ColorPicker({
  label,
  value,
  onChange,
  swatches = [],
  invalid = false,
  describedBy,
}: {
  label: string
  value: string
  onChange: (hex: string) => void
  swatches?: string[]
  invalid?: boolean
  describedBy?: string
}) {
  const id = useId()
  const [open, setOpen] = useState(false)
  const [hsv, setHsv] = useState<Hsv>(() => hexToHsv(isHex(value) ? value : '#000000'))
  const [text, setText] = useState(value)
  const [recent, setRecent] = useState<string[]>(readRecent)
  const root = useRef<HTMLDivElement>(null)
  const area = useRef<HTMLDivElement>(null)
  const hueBar = useRef<HTMLDivElement>(null)

  // Si el valor cambia desde fuera (por ejemplo, una combinación sugerida), se sincroniza.
  useEffect(() => {
    setText(value)
    if (isHex(value) && hsvToHex(hsv) !== value.toUpperCase()) setHsv(hexToHsv(value))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [value])

  useEffect(() => {
    if (!open) return
    const close = (event: MouseEvent) => {
      if (root.current && !root.current.contains(event.target as Node)) setOpen(false)
    }
    const escape = (event: globalThis.KeyboardEvent) => event.key === 'Escape' && setOpen(false)
    document.addEventListener('mousedown', close)
    document.addEventListener('keydown', escape)
    return () => {
      document.removeEventListener('mousedown', close)
      document.removeEventListener('keydown', escape)
    }
  }, [open])

  const emit = useCallback(
    (next: Hsv) => {
      setHsv(next)
      const hex = hsvToHex(next)
      setText(hex)
      onChange(hex)
    },
    [onChange],
  )

  function dragArea(event: PointerEvent<HTMLDivElement>) {
    const rect = area.current?.getBoundingClientRect()
    if (!rect) return
    emit({ ...hsv, s: clamp((event.clientX - rect.left) / rect.width, 0, 1), v: clamp(1 - (event.clientY - rect.top) / rect.height, 0, 1) })
  }

  function dragHue(event: PointerEvent<HTMLDivElement>) {
    const rect = hueBar.current?.getBoundingClientRect()
    if (!rect) return
    emit({ ...hsv, h: clamp(((event.clientX - rect.left) / rect.width) * 360, 0, 359.9) })
  }

  function startDrag(handler: (e: PointerEvent<HTMLDivElement>) => void) {
    return (event: PointerEvent<HTMLDivElement>) => {
      event.currentTarget.setPointerCapture(event.pointerId)
      handler(event)
    }
  }

  function areaKeys(event: KeyboardEvent<HTMLDivElement>) {
    const step = event.shiftKey ? 0.1 : 0.02
    const moves: Record<string, Partial<Hsv>> = {
      ArrowLeft: { s: clamp(hsv.s - step, 0, 1) },
      ArrowRight: { s: clamp(hsv.s + step, 0, 1) },
      ArrowUp: { v: clamp(hsv.v + step, 0, 1) },
      ArrowDown: { v: clamp(hsv.v - step, 0, 1) },
    }
    const move = moves[event.key]
    if (move) {
      event.preventDefault()
      emit({ ...hsv, ...move })
    }
  }

  function hueKeys(event: KeyboardEvent<HTMLDivElement>) {
    const step = event.shiftKey ? 15 : 2
    if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      event.preventDefault()
      emit({ ...hsv, h: clamp(hsv.h + (event.key === 'ArrowRight' ? step : -step), 0, 359.9) })
    }
  }

  function commitText(next: string) {
    const normalized = (next.startsWith('#') ? next : `#${next}`).toUpperCase()
    setText(normalized)
    if (isHex(normalized)) {
      setHsv(hexToHsv(normalized))
      onChange(normalized)
    }
  }

  function pick(hex: string) {
    commitText(hex)
  }

  async function eyedrop() {
    if (!window.EyeDropper) return
    try {
      const result = await new window.EyeDropper().open()
      pick(result.sRGBHex)
    } catch {
      // El usuario canceló el gotero.
    }
  }

  function close() {
    setOpen(false)
    if (isHex(value)) {
      rememberColor(value.toUpperCase())
      setRecent(readRecent())
    }
  }

  const pure = hsvToHex({ h: hsv.h, s: 1, v: 1 })

  return (
    <div ref={root} className="relative">
      <span id={`${id}-label`} className="mb-1 block text-sm font-medium text-slate-700">
        {label}
      </span>
      <button
        type="button"
        aria-haspopup="dialog"
        aria-expanded={open}
        aria-labelledby={`${id}-label ${id}-value`}
        aria-describedby={describedBy}
        onClick={() => (open ? close() : setOpen(true))}
        className={clsx(
          'group flex w-full items-center gap-3 rounded-xl border bg-white p-2 pr-4 text-left shadow-xs transition-all hover:shadow-card',
          invalid ? 'border-red-400' : 'border-slate-300 focus-visible:border-accent-600',
        )}
      >
        <span className="size-10 shrink-0 rounded-lg shadow-inner ring-1 ring-black/10" style={{ backgroundColor: isHex(value) ? value : '#fff' }} />
        <span id={`${id}-value`} className="font-mono text-sm font-semibold uppercase text-slate-800">
          {value}
        </span>
        <span className="ml-auto text-xs text-slate-400 group-hover:text-slate-600">Cambiar</span>
      </button>

      {open && (
        <div role="dialog" aria-label={`Elegir ${label.toLowerCase()}`} className="absolute left-0 z-30 mt-2 w-72 animate-pop rounded-2xl bg-white p-3 shadow-lift ring-1 ring-slate-900/10">
          <div
            ref={area}
            role="slider"
            tabIndex={0}
            aria-label="Saturación y brillo"
            aria-valuetext={`Saturación ${Math.round(hsv.s * 100)}%, brillo ${Math.round(hsv.v * 100)}%`}
            onPointerDown={startDrag(dragArea)}
            onPointerMove={(e) => e.buttons === 1 && dragArea(e)}
            onKeyDown={areaKeys}
            className="relative h-40 w-full cursor-crosshair touch-none rounded-xl"
            style={{
              backgroundColor: pure,
              backgroundImage: 'linear-gradient(to top, #000, transparent), linear-gradient(to right, #fff, transparent)',
            }}
          >
            <span
              className="pointer-events-none absolute size-4 -translate-x-1/2 -translate-y-1/2 rounded-full border-2 border-white shadow-[0_0_0_1px_rgb(0_0_0/0.3),0_2px_6px_rgb(0_0_0/0.35)]"
              style={{ left: `${hsv.s * 100}%`, top: `${(1 - hsv.v) * 100}%`, backgroundColor: value }}
            />
          </div>

          <div
            ref={hueBar}
            role="slider"
            tabIndex={0}
            aria-label="Tono"
            aria-valuemin={0}
            aria-valuemax={360}
            aria-valuenow={Math.round(hsv.h)}
            onPointerDown={startDrag(dragHue)}
            onPointerMove={(e) => e.buttons === 1 && dragHue(e)}
            onKeyDown={hueKeys}
            className="relative mt-3 h-3.5 w-full cursor-pointer touch-none rounded-full"
            style={{ background: 'linear-gradient(to right, #f00, #ff0, #0f0, #0ff, #00f, #f0f, #f00)' }}
          >
            <span
              className="pointer-events-none absolute top-1/2 size-5 -translate-x-1/2 -translate-y-1/2 rounded-full border-2 border-white shadow-[0_0_0_1px_rgb(0_0_0/0.3),0_2px_6px_rgb(0_0_0/0.35)]"
              style={{ left: `${(hsv.h / 360) * 100}%`, backgroundColor: pure }}
            />
          </div>

          <div className="mt-3 flex items-center gap-2">
            <label className="sr-only" htmlFor={`${id}-hex`}>
              Código hexadecimal
            </label>
            <input
              id={`${id}-hex`}
              value={text}
              maxLength={7}
              spellCheck={false}
              onChange={(e) => commitText(e.target.value)}
              className={clsx(
                'min-h-9 w-full rounded-lg border px-2.5 font-mono text-sm uppercase',
                isHex(text) ? 'border-slate-300 focus:border-accent-600' : 'border-red-400',
              )}
            />
            {window.EyeDropper && (
              <button
                type="button"
                onClick={() => void eyedrop()}
                aria-label="Tomar un color de la pantalla"
                title="Tomar un color de la pantalla"
                className="grid size-9 shrink-0 place-items-center rounded-lg border border-slate-300 text-slate-600 hover:bg-slate-50"
              >
                <Pipette className="size-4" aria-hidden="true" />
              </button>
            )}
          </div>

          {[...new Set([...swatches, ...recent])].length > 0 && (
            <ul className="mt-3 grid grid-cols-8 gap-1.5" aria-label="Colores sugeridos y recientes">
              {[...new Set([...swatches, ...recent])].slice(0, 16).map((swatch) => (
                <li key={swatch}>
                  <button
                    type="button"
                    onClick={() => pick(swatch)}
                    aria-label={`Usar ${swatch}`}
                    title={swatch}
                    className="relative grid aspect-square w-full place-items-center rounded-md ring-1 ring-black/10 transition-transform hover:scale-110"
                    style={{ backgroundColor: swatch }}
                  >
                    {swatch.toUpperCase() === value.toUpperCase() && <Check className="size-3.5 text-white drop-shadow" aria-hidden="true" />}
                  </button>
                </li>
              ))}
            </ul>
          )}

          <div className="mt-3 flex justify-end">
            <button type="button" onClick={close} className="rounded-lg bg-brand-900 px-3 py-1.5 text-xs font-semibold text-white">
              Listo
            </button>
          </div>
        </div>
      )}
    </div>
  )
}
