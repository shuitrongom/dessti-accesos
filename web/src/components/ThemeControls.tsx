import clsx from 'clsx'
import { Monitor, Moon, Sun, SunMoon, type LucideIcon } from 'lucide-react'
import { useId } from 'react'
import { DEFAULT_SCHEDULE, useTheme, type ThemeMode } from '../lib/theme'

export const themeOptions: { value: ThemeMode; label: string; short: string; hint: string; icon: LucideIcon }[] = [
  { value: 'light', label: 'Claro', short: 'Claro', hint: 'Siempre claro', icon: Sun },
  { value: 'dark', label: 'Oscuro', short: 'Oscuro', hint: 'Siempre oscuro', icon: Moon },
  { value: 'auto', label: 'Automático', short: 'Auto', hint: 'Claro de día, oscuro de noche', icon: SunMoon },
  { value: 'system', label: 'Sistema', short: 'Sistema', hint: 'Igual que tu equipo', icon: Monitor },
]

/** Selector compacto de tema (menús y barras). */
export function ThemeSegmented({ iconsOnly = false, className }: { iconsOnly?: boolean; className?: string }) {
  const { mode, setMode } = useTheme()
  return (
    <div role="radiogroup" aria-label="Tema de la interfaz" className={clsx('grid grid-cols-4 gap-1 rounded-xl bg-slate-100 p-1', className)}>
      {themeOptions.map(({ value, label, short, hint, icon: Icon }) => (
        <button
          key={value}
          type="button"
          role="radio"
          aria-checked={mode === value}
          aria-label={`${label}: ${hint}`}
          title={`${label}: ${hint}`}
          onClick={() => setMode(value)}
          className={clsx(
            'flex items-center justify-center gap-1 rounded-lg py-1.5 text-[11px] font-medium transition-all',
            mode === value ? 'bg-white text-slate-900 shadow-sm' : 'text-slate-500 hover:text-slate-900',
          )}
        >
          <Icon className="size-3.5 shrink-0" aria-hidden="true" />
          {!iconsOnly && <span className="truncate">{short}</span>}
        </button>
      ))}
    </div>
  )
}

/** Horario del modo automático: a qué hora pasa a claro y a qué hora a oscuro. */
export function ThemeScheduleEditor({ className }: { className?: string }) {
  const { mode, schedule, setSchedule, nextChange, resolved } = useTheme()
  const lightId = useId()
  const darkId = useId()
  if (mode !== 'auto') return null

  const isDefault = schedule.lightFrom === DEFAULT_SCHEDULE.lightFrom && schedule.darkFrom === DEFAULT_SCHEDULE.darkFrom

  return (
    <div className={clsx('animate-fade-up rounded-xl bg-slate-50 p-3 ring-1 ring-slate-200', className)}>
      <div className="grid grid-cols-2 gap-2">
        <label htmlFor={lightId} className="text-[11px] font-medium text-slate-500">
          <span className="mb-1 flex items-center gap-1">
            <Sun className="size-3" aria-hidden="true" /> Claro desde
          </span>
          <input
            id={lightId}
            type="time"
            value={schedule.lightFrom}
            onChange={(e) => e.target.value && setSchedule({ ...schedule, lightFrom: e.target.value })}
            className="block h-9 w-full rounded-lg border border-slate-300 bg-white px-2 text-sm text-slate-900 focus:border-accent-500 focus:outline-none focus:ring-2 focus:ring-accent-500/20"
          />
        </label>
        <label htmlFor={darkId} className="text-[11px] font-medium text-slate-500">
          <span className="mb-1 flex items-center gap-1">
            <Moon className="size-3" aria-hidden="true" /> Oscuro desde
          </span>
          <input
            id={darkId}
            type="time"
            value={schedule.darkFrom}
            onChange={(e) => e.target.value && setSchedule({ ...schedule, darkFrom: e.target.value })}
            className="block h-9 w-full rounded-lg border border-slate-300 bg-white px-2 text-sm text-slate-900 focus:border-accent-500 focus:outline-none focus:ring-2 focus:ring-accent-500/20"
          />
        </label>
      </div>
      <p className="mt-2 flex items-center justify-between gap-2 text-[11px] text-slate-500" aria-live="polite">
        <span>
          Ahora: {resolved === 'dark' ? 'oscuro' : 'claro'}
          {nextChange && ` · cambia a ${nextChange.to === 'dark' ? 'oscuro' : 'claro'} a las ${nextChange.at}`}
        </span>
        {!isDefault && (
          <button type="button" onClick={() => setSchedule(DEFAULT_SCHEDULE)} className="font-medium text-accent-700 hover:underline">
            Restablecer
          </button>
        )}
      </p>
    </div>
  )
}
