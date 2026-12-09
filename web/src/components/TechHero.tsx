import clsx from 'clsx'
import type { ReactNode } from 'react'
import { BrandWaves, CircuitGlobe } from './LoginVisuals'

/**
 * Encabezado inmersivo con la misma identidad del inicio de sesión: malla, auroras, globo de circuitos y ondas.
 * Siempre es oscuro: dentro usa texto blanco con transparencia (no tonos slate, que el tema oscuro remapea).
 */
export function TechHero({
  children,
  className,
  globe = true,
  compact = false,
  flush = false,
}: {
  children: ReactNode
  className?: string
  globe?: boolean
  /** Versión baja para encabezados de pantalla. */
  compact?: boolean
  /** Sin esquinas ni sombra: para la parte superior de una tarjeta. */
  flush?: boolean
}) {
  return (
    <section
      className={clsx(
        'relative isolate overflow-hidden bg-brand-950 text-white',
        flush ? '' : 'rounded-[1.75rem] shadow-lift ring-1 ring-white/10',
        className,
      )}
    >
      <div className="absolute inset-0 -z-10 bg-[radial-gradient(ellipse_at_top_right,rgb(255_255_255/0.08),transparent_55%)]" aria-hidden="true" />
      <div className="grid-tech absolute inset-0 -z-10" aria-hidden="true" />
      <div className="absolute -right-24 -top-28 -z-10 size-96 animate-aurora rounded-full bg-accent-500/25 blur-3xl" aria-hidden="true" />
      <div className="absolute -bottom-36 left-1/4 -z-10 size-96 animate-aurora rounded-full bg-violet-glow/25 blur-3xl [animation-delay:-9s]" aria-hidden="true" />
      {globe && (
        <CircuitGlobe
          className={clsx(
            'pointer-events-none absolute top-1/2 -z-10 hidden -translate-y-1/2 opacity-50 md:block',
            compact ? '-right-16 size-[22rem]' : '-right-28 size-[30rem]',
          )}
        />
      )}
      <BrandWaves className={clsx('absolute inset-x-0 bottom-0 -z-10 opacity-70', compact ? 'h-16' : 'h-28')} />
      <div className="scan-line pointer-events-none absolute inset-x-0 top-0 -z-10 h-px bg-gradient-to-r from-transparent via-accent-400/70 to-transparent" aria-hidden="true" />
      <div className={clsx('relative', compact ? 'px-6 py-5 sm:px-7 sm:py-6' : 'p-6 sm:p-8')}>{children}</div>
    </section>
  )
}

/** Indicador de estado con pulso (verde en línea, ámbar degradado, rojo caído). */
export function StatusDot({ tone, className }: { tone: 'ok' | 'warn' | 'down'; className?: string }) {
  const color = tone === 'ok' ? 'bg-emerald-400' : tone === 'warn' ? 'bg-amber-400' : 'bg-red-500'
  return (
    <span className={clsx('relative flex size-2.5 shrink-0', className)} aria-hidden="true">
      {tone !== 'down' && <span className={clsx('absolute inset-0 animate-ping rounded-full opacity-70', color)} />}
      <span className={clsx('relative size-2.5 rounded-full', color)} />
    </span>
  )
}
