import clsx from 'clsx'
import { Loader2, Search, UserRound, X } from 'lucide-react'
import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'
import { useEmployees } from '../api/queries'

const MAX_RESULTS = 20

/** Valor que cambia solo cuando el usuario deja de escribir (evita una consulta por tecla). */
export function useDebounced<T>(value: T, delayMs = 300): T {
  const [debounced, setDebounced] = useState(value)
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delayMs)
    return () => window.clearTimeout(timer)
  }, [value, delayMs])
  return debounced
}

export interface PickedEmployee {
  id: string
  name: string
}

/**
 * Selector de empleado con búsqueda en el servidor (nombre, número o correo). Sirve para equipos de cualquier
 * tamaño: nunca descarga la lista completa. Combobox accesible: flechas, Enter y Escape.
 */
export function EmployeePicker({
  label,
  value,
  onChange,
  placeholder = 'Buscar por nombre, número o correo',
  activeOnly = false,
  allLabel = 'Todo el personal',
  className,
}: {
  label: string
  value: PickedEmployee | null
  onChange: (value: PickedEmployee | null) => void
  placeholder?: string
  activeOnly?: boolean
  /** Texto cuando no hay nadie elegido. */
  allLabel?: string
  className?: string
}) {
  const [text, setText] = useState('')
  const [open, setOpen] = useState(false)
  const [highlight, setHighlight] = useState(0)
  const rootRef = useRef<HTMLDivElement>(null)
  const inputId = useId()
  const listId = useId()
  const query = useDebounced(text.trim())
  const results = useEmployees({ q: query || undefined, page: 1, pageSize: MAX_RESULTS, active: activeOnly ? true : undefined }, open)
  const items = results.data?.items ?? []

  useEffect(() => setHighlight(0), [query])

  useEffect(() => {
    if (!open) return
    const onPointer = (event: PointerEvent) => {
      if (rootRef.current && !rootRef.current.contains(event.target as Node)) setOpen(false)
    }
    document.addEventListener('pointerdown', onPointer)
    return () => document.removeEventListener('pointerdown', onPointer)
  }, [open])

  function pick(item: { id: string; fullName: string } | null) {
    onChange(item ? { id: item.id, name: item.fullName } : null)
    setText('')
    setOpen(false)
  }

  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      setOpen(true)
      setHighlight((h) => Math.min(items.length - 1, h + 1))
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      setHighlight((h) => Math.max(0, h - 1))
    } else if (event.key === 'Enter' && open && items[highlight]) {
      event.preventDefault()
      pick(items[highlight])
    } else if (event.key === 'Escape') {
      setOpen(false)
    }
  }

  return (
    <div ref={rootRef} className={clsx('relative', className)}>
      <label htmlFor={inputId} className="mb-1.5 block text-sm font-medium text-slate-700">
        {label}
      </label>
      {value && !open ? (
        <div className="flex h-10 items-center gap-2 rounded-lg border border-accent-500/60 bg-accent-50 px-3 text-sm ring-2 ring-accent-500/10">
          <UserRound className="size-4 shrink-0 text-accent-700" aria-hidden="true" />
          <button type="button" onClick={() => setOpen(true)} className="min-w-0 flex-1 truncate text-left font-medium text-slate-800">
            {value.name}
          </button>
          <button type="button" onClick={() => pick(null)} aria-label={`Quitar a ${value.name} y ver ${allLabel.toLowerCase()}`} className="rounded p-1 text-slate-500 hover:bg-slate-100">
            <X className="size-4" aria-hidden="true" />
          </button>
        </div>
      ) : (
        <div className="relative">
          <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-slate-400" aria-hidden="true" />
          <input
            id={inputId}
            role="combobox"
            aria-expanded={open}
            aria-controls={listId}
            aria-autocomplete="list"
            aria-activedescendant={open && items[highlight] ? `${listId}-${items[highlight].id}` : undefined}
            autoComplete="off"
            value={text}
            placeholder={value ? value.name : placeholder}
            onFocus={() => setOpen(true)}
            onChange={(e) => {
              setText(e.target.value)
              setOpen(true)
            }}
            onKeyDown={onKeyDown}
            className="block h-10 w-full rounded-lg border border-slate-300 bg-white pl-9 pr-9 text-sm text-slate-900 placeholder:text-slate-400 focus:border-accent-500 focus:outline-none focus:ring-4 focus:ring-accent-500/15"
          />
          {results.isFetching && open && <Loader2 className="absolute right-3 top-1/2 size-4 -translate-y-1/2 animate-spin text-slate-400" aria-hidden="true" />}
        </div>
      )}

      {open && (
        <ul
          id={listId}
          role="listbox"
          aria-label={`Resultados de ${label.toLowerCase()}`}
          className="menu-in absolute inset-x-0 top-full z-40 mt-1 max-h-72 overflow-y-auto rounded-xl bg-white p-1 shadow-lift ring-1 ring-slate-200"
        >
          <li role="option" aria-selected={value === null}>
            <button type="button" onClick={() => pick(null)} className="w-full rounded-lg px-3 py-2 text-left text-sm font-medium text-slate-700 hover:bg-slate-100">
              {allLabel}
            </button>
          </li>
          {results.isError && <li className="px-3 py-2 text-sm text-red-700">No se pudo buscar. Intenta de nuevo.</li>}
          {results.data && items.length === 0 && <li className="px-3 py-2 text-sm text-slate-500">Nadie coincide con «{query}».</li>}
          {items.map((employee, index) => (
            <li key={employee.id} id={`${listId}-${employee.id}`} role="option" aria-selected={value?.id === employee.id}>
              <button
                type="button"
                onMouseEnter={() => setHighlight(index)}
                onClick={() => pick(employee)}
                className={clsx(
                  'flex w-full items-center gap-3 rounded-lg px-3 py-2 text-left text-sm',
                  index === highlight ? 'bg-slate-100' : 'hover:bg-slate-50',
                )}
              >
                <span className="grid size-8 shrink-0 place-items-center rounded-full bg-gradient-to-br from-accent-500 to-violet-glow text-xs font-bold text-white" aria-hidden="true">
                  {employee.fullName.slice(0, 1).toUpperCase()}
                </span>
                <span className="min-w-0">
                  <span className="block truncate font-medium text-slate-800">{employee.fullName}</span>
                  <span className="block truncate text-xs text-slate-500">
                    {employee.employeeNumber}
                    {employee.department && ` · ${employee.department}`}
                    {!employee.isActive && ' · baja'}
                  </span>
                </span>
              </button>
            </li>
          ))}
          {results.data && results.data.total > items.length && (
            <li className="px-3 py-2 text-xs text-slate-500">
              Hay {results.data.total.toLocaleString('es-MX')} coincidencias; escribe más para acotar.
            </li>
          )}
        </ul>
      )}
    </div>
  )
}
