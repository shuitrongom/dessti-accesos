import clsx from 'clsx'
import { Building2, Home, MapPin, Navigation, Shuffle } from 'lucide-react'
import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { ApiError } from '../api/client'
import { reversePlace, useUpdateWorkModality, useWorkModality, type HomeLocation, type WorkMode } from '../api/queries'
import type { Employee, Place, Weekday } from '../api/types'
import { weekdayLabel, weekdays } from '../lib/format'
import { Button, Field, Modal, Skeleton, Spinner, useToast } from './ui'

const MapPicker = lazy(() => import('./MapPicker').then((m) => ({ default: m.MapPicker })))
const AddressSearch = lazy(() => import('./AddressSearch').then((m) => ({ default: m.AddressSearch })))

const modes: { value: WorkMode; label: string; icon: typeof Building2; tone: string }[] = [
  { value: 'Office', label: 'Oficina', icon: Building2, tone: 'bg-sky-100 text-sky-800 ring-sky-300' },
  { value: 'Home', label: 'Casa', icon: Home, tone: 'bg-violet-100 text-violet-800 ring-violet-300' },
  { value: 'Anywhere', label: 'Libre', icon: Shuffle, tone: 'bg-slate-100 text-slate-700 ring-slate-300' },
]

const presets: { label: string; build: (day: Weekday) => WorkMode }[] = [
  { label: 'Toda la semana en oficina', build: (d) => (d === 'Saturday' || d === 'Sunday' ? 'Anywhere' : 'Office') },
  { label: 'Toda la semana en casa', build: (d) => (d === 'Saturday' || d === 'Sunday' ? 'Anywhere' : 'Home') },
  { label: 'Híbrido 3 + 2', build: (d) => (d === 'Thursday' || d === 'Friday' ? 'Home' : d === 'Saturday' || d === 'Sunday' ? 'Anywhere' : 'Office') },
]

/** Modalidad de trabajo: qué días en oficina, en casa o libre, y el domicilio con su geocerca para el home office. */
export function WorkModalityModal({ employee, onClose }: { employee: Employee | null; onClose: () => void }) {
  return (
    <Modal open={employee !== null} title={employee ? `Modalidad de trabajo · ${employee.fullName}` : ''} onClose={onClose} wide>
      {employee && <ModalityForm key={employee.id} employee={employee} onClose={onClose} />}
    </Modal>
  )
}

function ModalityForm({ employee, onClose }: { employee: Employee; onClose: () => void }) {
  const query = useWorkModality(employee.id)
  if (query.isPending) return <Skeleton className="h-96 w-full" />
  if (query.isError || !query.data) return <p className="text-sm text-red-600">No se pudo cargar la modalidad.</p>
  return <ModalityEditor employee={employee} initial={query.data} onClose={onClose} />
}

function ModalityEditor({
  employee,
  initial,
  onClose,
}: {
  employee: Employee
  initial: { days: Record<Weekday, WorkMode>; home: HomeLocation | null; siteName: string | null; siteRequiresInside: boolean }
  onClose: () => void
}) {
  const update = useUpdateWorkModality()
  const toast = useToast()
  const [days, setDays] = useState<Record<Weekday, WorkMode>>(initial.days)
  const [home, setHome] = useState<HomeLocation | null>(initial.home)
  const [radius, setRadius] = useState(String(initial.home?.radiusMeters ?? 50))
  const [addressText, setAddressText] = useState(initial.home?.address ?? '')
  const [error, setError] = useState<string | null>(null)
  const reverse = useRef<AbortController | null>(null)
  useEffect(() => () => reverse.current?.abort(), [])

  const usesHome = Object.values(days).includes('Home')
  const usesOffice = Object.values(days).includes('Office')
  const radiusNumber = Number(radius)
  const radiusValid = Number.isInteger(radiusNumber) && radiusNumber >= 2 && radiusNumber <= 1000

  useEffect(() => {
    if (home && radiusValid && home.radiusMeters !== radiusNumber) setHome({ ...home, radiusMeters: radiusNumber })
  }, [radiusNumber, radiusValid, home])

  function pickPlace(place: Place) {
    reverse.current?.abort()
    setAddressText(place.label)
    setHome({ address: place.label, latitude: place.latitude, longitude: place.longitude, radiusMeters: radiusValid ? radiusNumber : 50 })
  }

  /** Al mover el pin se actualiza el punto y se busca la dirección real de ese lugar. */
  async function movePin(latitude: number, longitude: number) {
    const fallback = home?.address ?? 'Ubicación marcada en el mapa'
    setHome({ address: fallback, latitude, longitude, radiusMeters: radiusValid ? radiusNumber : 50 })
    reverse.current?.abort()
    const controller = new AbortController()
    reverse.current = controller
    try {
      const place = await reversePlace(latitude, longitude, controller.signal)
      if (!controller.signal.aborted && place) {
        setAddressText(place.label)
        setHome((current) => (current ? { ...current, address: place.label } : current))
      }
    } catch {
      // Sin dirección: se conserva el punto marcado.
    }
  }

  async function save() {
    setError(null)
    try {
      await update.mutateAsync({ id: employee.id, input: { days, home: usesHome || home ? home : null } })
      toast('success', `Modalidad de ${employee.fullName} guardada.`)
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar la modalidad.')
    }
  }

  const blocked = (usesHome && !home) || (home !== null && !radiusValid)

  return (
    <div className="space-y-6">
      <section>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <h3 className="text-sm font-semibold text-brand-900">¿Dónde trabaja cada día?</h3>
          <div className="flex flex-wrap gap-1.5">
            {presets.map((preset) => (
              <button
                key={preset.label}
                type="button"
                onClick={() => setDays(Object.fromEntries(weekdays.map(({ value }) => [value, preset.build(value)])) as Record<Weekday, WorkMode>)}
                className="rounded-full bg-slate-100 px-3 py-1 text-xs font-medium text-slate-700 transition-colors hover:bg-slate-200"
              >
                {preset.label}
              </button>
            ))}
          </div>
        </div>

        <ul className="grid gap-2 sm:grid-cols-7">
          {weekdays.map(({ value: day }) => (
            <li key={day} className="rounded-2xl border border-slate-200 p-2">
              <p className="mb-2 text-center text-xs font-semibold text-slate-600">{weekdayLabel(day)}</p>
              <div role="radiogroup" aria-label={`Modalidad del ${weekdayLabel(day)}`} className="grid gap-1">
                {modes.map(({ value, label, icon: Icon, tone }) => (
                  <button
                    key={value}
                    type="button"
                    role="radio"
                    aria-checked={days[day] === value}
                    onClick={() => setDays((current) => ({ ...current, [day]: value }))}
                    className={clsx(
                      'flex items-center justify-center gap-1 rounded-lg px-1.5 py-1.5 text-[11px] font-semibold transition-all',
                      days[day] === value ? `${tone} shadow-sm ring-1` : 'text-slate-500 hover:bg-slate-50',
                    )}
                  >
                    <Icon className="size-3.5" aria-hidden="true" />
                    {label}
                  </button>
                ))}
              </div>
            </li>
          ))}
        </ul>

        <ul className="mt-3 space-y-1 text-xs text-slate-500">
          {usesOffice && (
            <li className="flex items-center gap-1.5">
              <Building2 className="size-3.5" aria-hidden="true" />
              Oficina: {initial.siteName ? `${initial.siteName}${initial.siteRequiresInside ? ' (geocerca estricta)' : ' (se registra la ubicación)'}` : 'asígnale una sede en "Editar" para validar la ubicación.'}
            </li>
          )}
          <li className="flex items-center gap-1.5">
            <Home className="size-3.5" aria-hidden="true" />
            Casa: solo puede registrar dentro del radio de su domicilio; si está fuera verá un aviso y no se guardará.
          </li>
          <li className="flex items-center gap-1.5">
            <Shuffle className="size-3.5" aria-hidden="true" />
            Libre: registra desde cualquier lugar (trabajo de campo, viajes, fines de semana).
          </li>
        </ul>
      </section>

      <section className={clsx('space-y-3 rounded-2xl border p-4 transition-colors', usesHome ? 'border-violet-200 bg-violet-50/40' : 'border-slate-200')}>
        <div className="flex items-center justify-between gap-2">
          <h3 className="flex items-center gap-2 text-sm font-semibold text-brand-900">
            <MapPin className="size-4 text-violet-600" aria-hidden="true" />
            Domicilio para home office
          </h3>
          {!usesHome && <span className="text-xs text-slate-500">Opcional mientras no tenga días en casa</span>}
        </div>

        <Suspense fallback={<Spinner />}>
          <AddressSearch
            value={addressText}
            onTextChange={(text) => {
              setAddressText(text)
              if (home) setHome({ ...home, address: text })
            }}
            onSelect={pickPlace}
          />
          <MapPicker
            label={`Domicilio de ${employee.fullName}`}
            latitude={home?.latitude ?? null}
            longitude={home?.longitude ?? null}
            radiusMeters={radiusValid ? radiusNumber : 50}
            className="h-72 w-full overflow-hidden rounded-xl ring-1 ring-slate-200"
            onChange={(latitude, longitude) => void movePin(latitude, longitude)}
          />
        </Suspense>

        <div className="grid gap-3 sm:grid-cols-[1fr_10rem]">
          <p className="self-end rounded-lg bg-slate-50 px-3 py-2 text-xs text-slate-600">
            {home ? (
              <>
                <strong className="text-slate-800">{home.address}</strong>
                <span className="block tabular-nums text-slate-400">
                  {home.latitude.toFixed(6)}, {home.longitude.toFixed(6)}
                </span>
              </>
            ) : (
              'Busca la dirección o toca el mapa para marcar el domicilio. Puedes arrastrar el pin para ajustarlo.'
            )}
          </p>
          <Field
            label="Radio (metros)"
            type="number"
            min={2}
            max={1000}
            inputMode="numeric"
            value={radius}
            onChange={(e) => setRadius(e.target.value)}
            error={radiusValid ? undefined : 'Entre 2 y 1000 m.'}
          />
        </div>
        <p className="flex items-center gap-1.5 text-xs text-slate-500">
          <Navigation className="size-3.5" aria-hidden="true" />
          Recomendado 30–80 m: el GPS de un celular suele variar entre 5 y 20 m.
        </p>
      </section>

      {usesHome && !home && <p className="text-sm text-amber-700">Marca el domicilio para poder asignar días en casa.</p>}
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}

      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button loading={update.isPending} disabled={blocked} onClick={() => void save()}>
          Guardar modalidad
        </Button>
      </div>
    </div>
  )
}
