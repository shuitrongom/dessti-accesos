import clsx from 'clsx'
import { useId } from 'react'

const R = 140

/** Pistas del circuito dentro del globo (eco del logo de Dess-Ti). */
const traces = [
  'M-130 -50 H-70 L-50 -30 H10',
  'M-110 10 H-40 L-20 30 H60 L80 10 H130',
  'M-90 70 H-20 L0 50 H50',
  'M-40 -110 V-70 L-20 -50 V-10',
  'M30 -120 V-80 L50 -60 H110',
  'M20 120 V90 L40 70 H100',
  'M-60 -90 L-30 -90 L-10 -70 H40',
]

const traceEnds: [number, number][] = [
  [10, -30],
  [130, 10],
  [50, 50],
  [-20, -10],
  [110, -60],
  [100, 70],
  [40, -70],
]

/** Globo de circuitos que gira lentamente, con pulsos de datos recorriendo sus pistas. */
export function CircuitGlobe({ className }: { className?: string }) {
  const id = useId().replace(/:/g, '')
  const latitudes = [-105, -70, -35, 0, 35, 70, 105]

  return (
    <svg viewBox="-200 -200 400 400" className={className} aria-hidden="true" focusable="false">
      <defs>
        <radialGradient id={`${id}-fill`} cx="35%" cy="30%" r="80%">
          <stop offset="0%" style={{ stopColor: 'var(--color-accent-400)', stopOpacity: 0.35 }} />
          <stop offset="60%" style={{ stopColor: 'var(--color-violet-glow)', stopOpacity: 0.12 }} />
          <stop offset="100%" style={{ stopColor: 'var(--color-brand-950)', stopOpacity: 0 }} />
        </radialGradient>
        <clipPath id={`${id}-clip`}>
          <circle r={R} />
        </clipPath>
      </defs>

      {/* Órbitas */}
      <g className="text-white/25" fill="none" stroke="currentColor">
        <ellipse rx="190" ry="54" transform="rotate(-18)" className="orbit-dash" strokeWidth="1.2" />
        <ellipse rx="175" ry="40" transform="rotate(24)" strokeOpacity="0.5" />
      </g>

      <circle r={R} fill={`url(#${id}-fill)`} />

      <g clipPath={`url(#${id}-clip)`} fill="none">
        <g className="text-white/15" stroke="currentColor" strokeWidth="1">
          {latitudes.map((y) => {
            const half = Math.sqrt(R * R - y * y)
            return <ellipse key={y} cy={y} rx={half} ry={half * 0.14} />
          })}
          {[0, 1, 2, 3, 4, 5].map((i) => (
            <ellipse key={i} rx={R} ry={R} className="globe-meridian" style={{ animationDelay: `${-i * 1.5}s` }} />
          ))}
        </g>

        <g className="text-accent-400/40" stroke="currentColor" strokeWidth="1.6" strokeLinejoin="round">
          {traces.map((d) => (
            <path key={d} d={d} />
          ))}
        </g>
        <g className="text-accent-400" stroke="currentColor" strokeWidth="2.6" strokeLinecap="round">
          {traces.map((d, i) => (
            <path key={d} d={d} pathLength={100} className="circuit-pulse" style={{ animationDelay: `${-i * 0.55}s` }} />
          ))}
        </g>
        <g className="text-accent-400">
          {traceEnds.map(([x, y]) => (
            <circle key={`${x},${y}`} cx={x} cy={y} r="3.2" fill="currentColor" />
          ))}
        </g>
      </g>

      <circle r={R} fill="none" className="text-white/30" stroke="currentColor" strokeWidth="1.2" />
    </svg>
  )
}

/** Un trazo de dos periodos exactos: al desplazarlo un periodo, el ciclo es continuo. */
function wavePath(y: number, a: number): string {
  return `M0 ${y} C240 ${y - a} 480 ${y - a} 720 ${y} S1200 ${y + a} 1440 ${y} S1920 ${y - a} 2160 ${y} S2640 ${y + a} 2880 ${y}`
}

const waves = [
  { y: 90, a: 34, width: 1.6, opacity: 0.55, duration: 26 },
  { y: 104, a: 28, width: 1.2, opacity: 0.4, duration: 20 },
  { y: 118, a: 40, width: 1, opacity: 0.3, duration: 32 },
  { y: 132, a: 22, width: 2.2, opacity: 0.22, duration: 17 },
  { y: 146, a: 30, width: 1, opacity: 0.18, duration: 38 },
]

/** Ondas fluidas de la identidad de Dess-Ti. */
export function BrandWaves({ className }: { className?: string }) {
  const id = useId().replace(/:/g, '')
  return (
    <div className={clsx('pointer-events-none overflow-hidden', className)} aria-hidden="true">
      {waves.map((wave, i) => (
        <svg
          key={i}
          viewBox="0 0 2880 200"
          preserveAspectRatio="none"
          className="wave-drift absolute inset-y-0 left-0 h-full w-[200%]"
          style={{ animationDuration: `${wave.duration}s`, animationDelay: `${-i * 3}s` }}
        >
          <defs>
            <linearGradient id={`${id}-${i}`} x1="0" x2="1">
              <stop offset="0%" stopColor="#ffffff" stopOpacity="0.9" />
              <stop offset="50%" style={{ stopColor: 'var(--color-accent-400)' }} />
              <stop offset="100%" stopColor="#ffffff" stopOpacity="0.9" />
            </linearGradient>
          </defs>
          {i === 0 && <path d={`${wavePath(wave.y, wave.a)} V200 H0 Z`} fill={`url(#${id}-${i})`} opacity="0.06" />}
          <path d={wavePath(wave.y, wave.a)} fill="none" stroke={`url(#${id}-${i})`} strokeWidth={wave.width} opacity={wave.opacity} vectorEffect="non-scaling-stroke" />
        </svg>
      ))}
    </div>
  )
}
