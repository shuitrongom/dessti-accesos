import clsx from 'clsx'
import { useState } from 'react'
import { DESSTI_LOGO } from '../lib/branding'

/**
 * Logo de Dess-Ti. Usa la imagen oficial de public/brand; si aún no está, muestra el logotipo tipográfico
 * para que la pantalla nunca se vea rota.
 */
export function BrandLogo({ className, tone = 'dark' }: { className?: string; tone?: 'dark' | 'light' }) {
  const [failed, setFailed] = useState(false)

  if (!failed) {
    return <img src={DESSTI_LOGO} alt="Dess-Ti · Soluciones tecnológicas a la medida" className={clsx('object-contain', className)} onError={() => setFailed(true)} />
  }

  return (
    <span className={clsx('inline-flex flex-col leading-none', className)} role="img" aria-label="Dess-Ti · Soluciones tecnológicas a la medida">
      <span className={clsx('text-4xl font-black tracking-[0.18em]', tone === 'dark' ? 'text-slate-600' : 'text-white')}>
        DESS-<span className="text-accent-500">TI</span>
      </span>
      <span className={clsx('mt-1.5 text-[0.62rem] font-semibold uppercase tracking-[0.32em]', tone === 'dark' ? 'text-slate-500' : 'text-white/70')}>
        Soluciones tecnológicas a la medida
      </span>
    </span>
  )
}
