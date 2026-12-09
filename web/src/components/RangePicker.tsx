import clsx from 'clsx'
import { CalendarRange } from 'lucide-react'
import { presetLabels, presetRange, type DateRange, type RangePreset } from '../lib/history'
import { Field } from './ui'

type Preset = Exclude<RangePreset, 'custom'>

const allPresets: Preset[] = ['today', 'week', 'month', 'lastMonth', 'quarter', 'year', 'all']

/**
 * Selector de periodo: atajos de un toque y fechas personalizadas. Los atajos son un grupo de radios accesible.
 * `presets` permite ocultar opciones que no aplican (por ejemplo, "Historial completo" para toda la empresa).
 */
export function RangePicker({
  preset,
  range,
  onChange,
  presets = allPresets,
}: {
  preset: RangePreset
  range: DateRange
  onChange: (preset: RangePreset, range: DateRange) => void
  presets?: Preset[] | undefined
}) {
  const invalid = range.from === '' || range.to === '' || range.from > range.to

  return (
    <div className="space-y-3">
      <div role="radiogroup" aria-label="Periodo" className="flex flex-wrap gap-2">
        {presets.map((key) => (
          <button
            key={key}
            type="button"
            role="radio"
            aria-checked={preset === key}
            onClick={() => onChange(key, presetRange(key))}
            className={clsx(
              'rounded-full px-3.5 py-1.5 text-sm font-medium ring-1 transition-all',
              preset === key
                ? 'bg-brand-900 text-white shadow-sm ring-brand-900'
                : 'bg-white text-slate-600 ring-slate-200 hover:bg-slate-50 hover:text-slate-900',
            )}
          >
            {presetLabels[key]}
          </button>
        ))}
        <button
          type="button"
          role="radio"
          aria-checked={preset === 'custom'}
          onClick={() => onChange('custom', range)}
          className={clsx(
            'inline-flex items-center gap-1.5 rounded-full px-3.5 py-1.5 text-sm font-medium ring-1 transition-all',
            preset === 'custom'
              ? 'bg-brand-900 text-white shadow-sm ring-brand-900'
              : 'bg-white text-slate-600 ring-slate-200 hover:bg-slate-50 hover:text-slate-900',
          )}
        >
          <CalendarRange className="size-4" aria-hidden="true" />
          Personalizado
        </button>
      </div>

      {preset === 'custom' && (
        <div className="grid animate-fade-up gap-4 sm:grid-cols-2 sm:max-w-md">
          <Field
            label="Desde"
            type="date"
            value={range.from}
            max={range.to || undefined}
            onChange={(e) => onChange('custom', { ...range, from: e.target.value })}
          />
          <Field
            label="Hasta"
            type="date"
            value={range.to}
            min={range.from || undefined}
            onChange={(e) => onChange('custom', { ...range, to: e.target.value })}
          />
        </div>
      )}
      {invalid && (
        <p role="alert" className="text-sm text-red-600">
          La fecha final no puede ser anterior a la inicial.
        </p>
      )}
    </div>
  )
}
