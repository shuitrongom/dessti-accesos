import clsx from 'clsx'
import { useId, type ReactNode } from 'react'

/* Gráficos SVG propios: sin dependencias externas, accesibles y ligeros. */

export interface DonutSegment {
  label: string
  value: number
  color: string
}

export function Donut({
  segments,
  size = 168,
  thickness = 18,
  center,
  caption,
}: {
  segments: DonutSegment[]
  size?: number
  thickness?: number
  center?: ReactNode
  caption: string
}) {
  const total = segments.reduce((sum, s) => sum + s.value, 0)
  const radius = (size - thickness) / 2
  const circumference = 2 * Math.PI * radius
  const description = segments.map((s) => `${s.label}: ${s.value}`).join(', ')

  let offset = 0
  return (
    <div className="relative inline-grid place-items-center" style={{ width: size, height: size }}>
      <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`} role="img" aria-label={`${caption}. ${description}`} className="-rotate-90">
        {/* Pista con el gris de la paleta (el tema oscuro lo remapea); un color fijo se vería blanco. */}
        <circle cx={size / 2} cy={size / 2} r={radius} fill="none" strokeWidth={thickness} style={{ stroke: 'var(--color-slate-200)' }} />
        {total > 0 &&
          segments.map((segment) => {
            const length = (segment.value / total) * circumference
            const gap = segments.filter((s) => s.value > 0).length > 1 ? 3 : 0
            const node = (
              <circle
                key={segment.label}
                cx={size / 2}
                cy={size / 2}
                r={radius}
                fill="none"
                stroke={segment.color}
                strokeWidth={thickness}
                strokeLinecap="butt"
                strokeDasharray={`${Math.max(0, length - gap)} ${circumference}`}
                strokeDashoffset={-offset}
                className="transition-[stroke-dasharray] duration-700"
                style={{ filter: `drop-shadow(0 0 6px ${segment.color})` }}
              >
                <title>{`${segment.label}: ${segment.value}`}</title>
              </circle>
            )
            offset += length
            return node
          })}
      </svg>
      {center && <div className="absolute inset-0 grid place-items-center text-center">{center}</div>}
    </div>
  )
}

export interface StackedBar {
  label: string
  title: string
  parts: { value: number; color: string }[]
}

/** Barras apiladas verticales (por ejemplo, asistencia por día). */
export function StackedBars({ data, height = 160, caption }: { data: StackedBar[]; height?: number; caption: string }) {
  const max = Math.max(1, ...data.map((d) => d.parts.reduce((sum, p) => sum + p.value, 0)))
  return (
    <div role="img" aria-label={caption} className="flex items-end gap-1.5" style={{ height }}>
      {data.map((bar) => {
        const total = bar.parts.reduce((sum, p) => sum + p.value, 0)
        return (
          <div key={bar.title} className="group flex h-full min-w-0 flex-1 flex-col justify-end gap-1" title={bar.title}>
            <div
              className="flex flex-col-reverse overflow-hidden rounded-md bg-slate-100 transition-all group-hover:brightness-110"
              style={{ height: `${(total / max) * 100}%`, minHeight: total > 0 ? 4 : 2, boxShadow: total > 0 ? '0 0 14px -6px var(--color-accent-400)' : undefined }}
            >
              {bar.parts.map((part, index) =>
                part.value > 0 ? (
                  <div
                    key={index}
                    className="origin-bottom animate-pop"
                    style={{ height: `${(part.value / total) * 100}%`, backgroundColor: part.color }}
                  />
                ) : null,
              )}
            </div>
            <span className="truncate text-center text-[10px] text-slate-400 group-hover:text-slate-700">{bar.label}</span>
          </div>
        )
      })}
    </div>
  )
}

/** Barras simples con un solo color (por ejemplo, altas por mes). */
export function SimpleBars({
  data,
  height = 140,
  color = 'var(--color-accent-500)',
  caption,
}: {
  data: { label: string; value: number; title: string }[]
  height?: number
  color?: string
  caption: string
}) {
  const max = Math.max(1, ...data.map((d) => d.value))
  return (
    <div role="img" aria-label={caption} className="flex items-end gap-1.5" style={{ height }}>
      {data.map((bar) => (
        <div key={bar.title} className="group flex h-full min-w-0 flex-1 flex-col justify-end gap-1" title={bar.title}>
          <div
            className="animate-pop rounded-t-md transition-all group-hover:brightness-110"
            style={{
              height: `${(bar.value / max) * 100}%`,
              minHeight: bar.value > 0 ? 4 : 2,
              // Vacías: el gris de la paleta, que el tema oscuro remapea (un color fijo quedaría blanco).
              background: bar.value > 0 ? `linear-gradient(to top, color-mix(in oklab, ${color} 55%, transparent), ${color})` : 'var(--color-slate-200)',
              boxShadow: bar.value > 0 ? `0 0 16px -4px ${color}` : undefined,
            }}
          />
          <span className="truncate text-center text-[10px] text-slate-400 group-hover:text-slate-700">{bar.label}</span>
        </div>
      ))}
    </div>
  )
}

/** Anillo de progreso 0..1 con contenido central. */
export function ProgressRing({
  value,
  size = 220,
  thickness = 14,
  children,
  label,
  tone = 'accent',
}: {
  value: number
  size?: number
  thickness?: number
  children?: ReactNode
  label: string
  tone?: 'accent' | 'amber' | 'slate'
}) {
  const clamped = Math.min(1, Math.max(0, value))
  const radius = (size - thickness) / 2
  const circumference = 2 * Math.PI * radius
  const gradientId = `ring-${useId().replace(/:/g, '')}`
  const stroke = tone === 'accent' ? `url(#${gradientId})` : tone === 'amber' ? '#f59e0b' : '#94a3b8'
  return (
    <div className="relative inline-grid place-items-center" style={{ width: size, height: size }}>
      <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`} role="progressbar" aria-label={label} aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(clamped * 100)} className="-rotate-90">
        <defs>
          {/* Acento vigente (Dess-Ti o la empresa) hacia el violeta. */}
          <linearGradient id={gradientId} x1="0" y1="0" x2="1" y2="1">
            <stop offset="0%" style={{ stopColor: 'var(--color-accent-400)' }} />
            <stop offset="100%" style={{ stopColor: 'var(--color-violet-glow)' }} />
          </linearGradient>
        </defs>
        <circle cx={size / 2} cy={size / 2} r={radius} fill="none" strokeWidth={thickness} style={{ stroke: 'var(--color-slate-200)' }} />
        {/* Marcas de reloj alrededor del anillo. */}
        <circle
          cx={size / 2}
          cy={size / 2}
          r={radius + thickness / 2 + 6}
          fill="none"
          strokeWidth={2}
          strokeDasharray={`2 ${(2 * Math.PI * (radius + thickness / 2 + 6)) / 60 - 2}`}
          style={{ stroke: 'var(--color-slate-300)' }}
          aria-hidden="true"
        />
        <circle
          cx={size / 2}
          cy={size / 2}
          r={radius}
          fill="none"
          stroke={stroke}
          strokeWidth={thickness}
          strokeLinecap="round"
          strokeDasharray={circumference}
          strokeDashoffset={circumference * (1 - clamped)}
          className="transition-[stroke-dashoffset] duration-1000 ease-out"
          style={{ filter: 'drop-shadow(0 0 8px var(--color-accent-400))' }}
        />
      </svg>
      <div className="absolute inset-0 grid place-items-center text-center">{children}</div>
    </div>
  )
}

/** Fila con barra de proporción (para desgloses). */
export function MeterRow({ label, value, total, color, trailing }: { label: string; value: number; total: number; color: string; trailing?: ReactNode }) {
  const pct = total === 0 ? 0 : Math.round((value / total) * 100)
  return (
    <div>
      <div className="mb-1 flex items-center justify-between text-sm">
        <span className="font-medium text-slate-700">{label}</span>
        <span className="tabular-nums text-slate-500">{trailing ?? `${value} · ${pct}%`}</span>
      </div>
      <div className="h-2 overflow-hidden rounded-full bg-slate-100">
        <div className={clsx('h-full rounded-full transition-[width] duration-700')} style={{ width: `${pct}%`, backgroundColor: color }} />
      </div>
    </div>
  )
}

/** Curva suave (Catmull-Rom → Bézier) que pasa por todos los puntos sin sobrepasarlos demasiado. */
function smoothPath(points: [number, number][]): string {
  if (points.length === 0) return ''
  const [first] = points
  if (!first) return ''
  let d = `M${first[0]},${first[1]}`
  for (let i = 0; i < points.length - 1; i++) {
    const p0 = points[i - 1] ?? points[i]!
    const p1 = points[i]!
    const p2 = points[i + 1]!
    const p3 = points[i + 2] ?? p2
    const c1x = p1[0] + (p2[0] - p0[0]) / 6
    const c1y = p1[1] + (p2[1] - p0[1]) / 6
    const c2x = p2[0] - (p3[0] - p1[0]) / 6
    const c2y = p2[1] - (p3[1] - p1[1]) / 6
    d += ` C${c1x},${c1y} ${c2x},${c2y} ${p2[0]},${p2[1]}`
  }
  return d
}

/**
 * Gráfica de área con la línea que se dibuja al aparecer y puntos con su valor al pasar el mouse.
 * `labels` se muestran debajo (primero, centro y último para no saturar).
 */
export function AreaChart({
  data,
  height = 180,
  color = 'var(--color-accent-400)',
  caption,
}: {
  data: { label: string; value: number; title: string }[]
  height?: number
  color?: string
  caption: string
}) {
  const id = useId().replace(/:/g, '')
  const width = 600
  const pad = 8
  const max = Math.max(1, ...data.map((d) => d.value))
  const step = data.length > 1 ? (width - pad * 2) / (data.length - 1) : 0
  const points: [number, number][] = data.map((d, i) => [pad + i * step, pad + (1 - d.value / max) * (height - pad * 2)])
  const line = smoothPath(points)
  const last = points[points.length - 1]
  const area = last ? `${line} L${last[0]},${height} L${pad},${height} Z` : ''
  const ticks = data.length > 2 ? [0, Math.floor((data.length - 1) / 2), data.length - 1] : data.map((_, i) => i)

  return (
    <figure className="w-full">
      <div className="relative" style={{ height }}>
        <svg viewBox={`0 0 ${width} ${height}`} preserveAspectRatio="none" className="absolute inset-0 size-full overflow-visible" role="img" aria-label={caption}>
          <defs>
            <linearGradient id={`${id}-fill`} x1="0" x2="0" y1="0" y2="1">
              <stop offset="0%" style={{ stopColor: color, stopOpacity: 0.35 }} />
              <stop offset="100%" style={{ stopColor: color, stopOpacity: 0 }} />
            </linearGradient>
          </defs>
          {[0.25, 0.5, 0.75].map((f) => (
            <line key={f} x1="0" x2={width} y1={height * f} y2={height * f} strokeDasharray="4 6" vectorEffect="non-scaling-stroke" style={{ stroke: 'var(--color-slate-200)' }} />
          ))}
          <path d={area} fill={`url(#${id}-fill)`} className="chart-fill" />
          <path
            d={line}
            fill="none"
            strokeWidth="2.5"
            strokeLinecap="round"
            pathLength={1}
            className="chart-draw"
            style={{ stroke: color, filter: `drop-shadow(0 0 6px ${color})` }}
          />
        </svg>
        {/* Puntos en HTML para que no se deformen con el escalado del SVG. */}
        {points.map(([x, y], i) => (
          <span
            key={data[i]?.title ?? i}
            title={data[i]?.title}
            className="group absolute -translate-x-1/2 -translate-y-1/2 p-2"
            style={{ left: `${(x / width) * 100}%`, top: `${(y / height) * 100}%` }}
          >
            <span
              className={clsx(
                'block size-2 rounded-full ring-2 ring-white transition-transform group-hover:scale-150',
                i === points.length - 1 ? 'animate-pulse-ring' : 'opacity-0 group-hover:opacity-100',
              )}
              style={{ background: color }}
            />
          </span>
        ))}
      </div>
      <figcaption className="mt-2 flex justify-between text-[11px] text-slate-500">
        {ticks.map((i) => (
          <span key={i}>{data[i]?.label}</span>
        ))}
      </figcaption>
    </figure>
  )
}

/** Mini línea de tendencia para tarjetas (sin ejes). */
export function Sparkline({ values, color = 'var(--color-accent-400)', height = 40, label }: { values: number[]; color?: string; height?: number; label: string }) {
  const width = 160
  const max = Math.max(1, ...values)
  const min = Math.min(0, ...values)
  const step = values.length > 1 ? width / (values.length - 1) : 0
  const points: [number, number][] = values.map((v, i) => [i * step, 3 + (1 - (v - min) / (max - min || 1)) * (height - 6)])
  return (
    <svg viewBox={`0 0 ${width} ${height}`} preserveAspectRatio="none" className="w-full" style={{ height }} role="img" aria-label={label}>
      <path d={smoothPath(points)} fill="none" strokeWidth="2" strokeLinecap="round" vectorEffect="non-scaling-stroke" style={{ stroke: color, filter: `drop-shadow(0 0 4px ${color})` }} />
    </svg>
  )
}
