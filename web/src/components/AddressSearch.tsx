import clsx from 'clsx'
import { Loader2, MapPin, Search } from 'lucide-react'
import { useEffect, useId, useRef, useState } from 'react'
import { ApiError } from '../api/client'
import { searchPlaces } from '../api/queries'
import type { Place } from '../api/types'

interface AddressSearchProps {
  value: string
  onTextChange: (text: string) => void
  onSelect: (place: Place) => void
}

/** Campo de dirección con autocompletado (patrón combobox accesible). */
export function AddressSearch({ value, onTextChange, onSelect }: AddressSearchProps) {
  const listId = useId()
  const [results, setResults] = useState<Place[]>([])
  const [open, setOpen] = useState(false)
  const [loading, setLoading] = useState(false)
  const [message, setMessage] = useState<string | null>(null)
  const [active, setActive] = useState(-1)
  const selecting = useRef(false)

  // Búsqueda con retraso: espera a que termine de escribir y cancela la consulta anterior.
  useEffect(() => {
    if (selecting.current) {
      selecting.current = false
      return
    }
    const query = value.trim()
    if (query.length < 3) {
      setResults([])
      setMessage(null)
      return
    }

    const controller = new AbortController()
    const timer = window.setTimeout(() => {
      setLoading(true)
      setMessage(null)
      searchPlaces(query, controller.signal)
        .then((places) => {
          setResults(places)
          setOpen(true)
          setActive(-1)
          if (places.length === 0) setMessage('No encontramos esa dirección. Prueba con más detalle o mueve el pin en el mapa.')
        })
        .catch((error: unknown) => {
          if (controller.signal.aborted) return
          setResults([])
          setMessage(error instanceof ApiError ? error.message : 'No se pudo buscar la dirección.')
        })
        .finally(() => {
          if (!controller.signal.aborted) setLoading(false)
        })
    }, 400)

    return () => {
      window.clearTimeout(timer)
      controller.abort()
    }
  }, [value])

  function choose(place: Place) {
    selecting.current = true
    setOpen(false)
    setResults([])
    setMessage(null)
    onSelect(place)
  }

  function onKeyDown(event: React.KeyboardEvent) {
    if (!open || results.length === 0) return
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      setActive((index) => (index + 1) % results.length)
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      setActive((index) => (index <= 0 ? results.length - 1 : index - 1))
    } else if (event.key === 'Enter' && active >= 0) {
      event.preventDefault()
      const place = results[active]
      if (place) choose(place)
    } else if (event.key === 'Escape') {
      setOpen(false)
    }
  }

  return (
    <div className="relative">
      <label htmlFor={`${listId}-input`} className="mb-1 block text-sm font-medium text-slate-700">
        Dirección
      </label>
      <div className="relative">
        <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-slate-400" aria-hidden="true" />
        <input
          id={`${listId}-input`}
          type="text"
          role="combobox"
          aria-expanded={open && results.length > 0}
          aria-controls={listId}
          aria-autocomplete="list"
          aria-activedescendant={active >= 0 ? `${listId}-${active}` : undefined}
          autoComplete="off"
          value={value}
          onChange={(event) => onTextChange(event.target.value)}
          onFocus={() => results.length > 0 && setOpen(true)}
          onKeyDown={onKeyDown}
          placeholder="Calle, número, colonia o nombre del lugar"
          className="block min-h-11 w-full rounded-xl border border-slate-300 bg-white pl-9 pr-10 text-sm shadow-xs placeholder:text-slate-400 focus:border-accent-600"
        />
        {loading && <Loader2 className="absolute right-3 top-1/2 size-4 -translate-y-1/2 animate-spin text-slate-400" aria-hidden="true" />}
      </div>

      {open && results.length > 0 && (
        <ul
          id={listId}
          role="listbox"
          className="absolute inset-x-0 z-[1000] mt-1 max-h-64 animate-pop overflow-y-auto rounded-xl bg-white p-1 shadow-lift ring-1 ring-slate-900/10"
        >
          {results.map((place, index) => (
            <li key={`${place.latitude}-${place.longitude}-${index}`} role="option" id={`${listId}-${index}`} aria-selected={index === active}>
              <button
                type="button"
                tabIndex={-1}
                onClick={() => choose(place)}
                onMouseEnter={() => setActive(index)}
                className={clsx(
                  'flex w-full items-start gap-2 rounded-lg px-3 py-2 text-left text-sm',
                  index === active ? 'bg-accent-50 text-brand-900' : 'text-slate-700 hover:bg-slate-50',
                )}
              >
                <MapPin className="mt-0.5 size-4 shrink-0 text-accent-600" aria-hidden="true" />
                <span>{place.label}</span>
              </button>
            </li>
          ))}
        </ul>
      )}

      {message && (
        <p role="status" className="mt-1 text-xs text-slate-500">
          {message}
        </p>
      )}
    </div>
  )
}
