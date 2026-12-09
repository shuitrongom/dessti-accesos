import clsx from 'clsx'
import { LocateFixed, MapPin, Plus, ShieldAlert, ShieldCheck } from 'lucide-react'
import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { reversePlace, useCreateSite, useSetSiteActive, useSites } from '../api/queries'
import type { Place, WorkSite } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { AddressSearch } from '../components/AddressSearch'
import { MapPicker } from '../components/MapPicker'
import { Button, Card, EmptyState, ErrorState, Field, Modal, PageHeader, Skeleton, useToast } from '../components/ui'
import { getPosition } from '../lib/geo'

const radiusPresets = [2, 5, 10, 25, 50, 100, 250]
/** Por debajo de este radio la precisión normal del GPS de un celular (5 a 20 m) puede rechazar registros legítimos. */
const RECOMMENDED_MIN_RADIUS = 15

export function SitesPage() {
  const { hasRole } = useAuth()
  const isAdmin = hasRole('Admin')
  const sites = useSites()
  const setActive = useSetSiteActive()
  const toast = useToast()
  const [creating, setCreating] = useState(false)
  const [viewing, setViewing] = useState<WorkSite | null>(null)

  async function toggle(id: string, active: boolean) {
    try {
      await setActive.mutateAsync({ id, active })
      toast('success', active ? 'Sede activada.' : 'Sede desactivada.')
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo actualizar la sede.')
    }
  }

  return (
    <>
      <PageHeader
        title="Sedes"
        description="Define dónde se puede registrar la asistencia. Cada sede tiene una zona circular (geocerca)."
        actions={
          isAdmin && (
            <Button onClick={() => setCreating(true)}>
              <Plus className="size-4" aria-hidden="true" />
              Nueva sede
            </Button>
          )
        }
      />

      {sites.isPending && <Skeleton className="h-28 w-full" />}
      {sites.isError && (
        <Card>
          <ErrorState message="No se pudieron cargar las sedes." onRetry={() => void sites.refetch()} />
        </Card>
      )}
      {sites.data && sites.data.length === 0 && (
        <Card>
          <EmptyState
            title="Aún no hay sedes"
            description="Crea una sede y asígnala a tus empleados para validar que registren desde el lugar correcto."
            action={isAdmin ? <Button onClick={() => setCreating(true)}>Nueva sede</Button> : undefined}
          />
        </Card>
      )}

      <ul className="grid gap-4 md:grid-cols-2">
        {sites.data?.map((site) => (
          <li key={site.id} className="animate-fade-up">
            <Card className={clsx('p-5', !site.isActive && 'bg-slate-50')}>
              <div className="flex items-start gap-4">
                <span className={clsx('grid size-12 shrink-0 place-items-center rounded-2xl', site.isActive ? 'bg-accent-50 text-accent-700' : 'bg-slate-200 text-slate-500')}>
                  <MapPin className="size-6" aria-hidden="true" />
                </span>
                <div className="min-w-0 flex-1">
                  <h2 className="truncate font-bold text-brand-900">{site.name}</h2>
                  {site.address && <p className="text-sm text-slate-600">{site.address}</p>}
                  <p className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-slate-500">
                    <span>Radio de {site.radiusMeters} m</span>
                    <span className={clsx('inline-flex items-center gap-1 font-medium', site.requireInside ? 'text-amber-700' : 'text-slate-500')}>
                      {site.requireInside ? <ShieldAlert className="size-3.5" aria-hidden="true" /> : <ShieldCheck className="size-3.5" aria-hidden="true" />}
                      {site.requireInside ? 'Estricta: bloquea fuera de la zona' : 'Flexible: solo marca fuera de sede'}
                    </span>
                    <span>{site.isActive ? 'Activa' : 'Inactiva'}</span>
                  </p>
                </div>
              </div>
              <div className="mt-4 flex flex-wrap gap-2 border-t border-slate-100 pt-4">
                <Button variant="secondary" onClick={() => setViewing(site)}>
                  <MapPin className="size-4" aria-hidden="true" />
                  Ver mapa
                </Button>
                {isAdmin && (
                  <Button variant="ghost" onClick={() => void toggle(site.id, !site.isActive)} loading={setActive.isPending}>
                    {site.isActive ? 'Desactivar' : 'Activar'}
                  </Button>
                )}
              </div>
            </Card>
          </li>
        ))}
      </ul>

      <CreateSiteModal open={creating} onClose={() => setCreating(false)} />

      <Modal open={viewing !== null} title={viewing?.name ?? 'Sede'} onClose={() => setViewing(null)} wide>
        {viewing && (
          <div className="space-y-3">
            {viewing.address && <p className="text-sm text-slate-600">{viewing.address}</p>}
            <MapPicker
              latitude={viewing.latitude}
              longitude={viewing.longitude}
              radiusMeters={viewing.radiusMeters}
              readOnly
              label={`Mapa de la sede ${viewing.name}`}
              className="h-[min(60vh,28rem)] w-full rounded-2xl"
            />
            <p className="text-xs text-slate-500">
              Zona permitida: {viewing.radiusMeters} m alrededor del pin. Coordenadas {viewing.latitude.toFixed(6)}, {viewing.longitude.toFixed(6)}.
            </p>
          </div>
        )}
      </Modal>
    </>
  )
}

function CreateSiteModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  // El formulario se monta solo mientras el modal está abierto: así el mapa se crea con su tamaño real.
  return (
    <Modal open={open} title="Nueva sede" onClose={onClose} wide>
      {open && <CreateSiteForm onClose={onClose} />}
    </Modal>
  )
}

function CreateSiteForm({ onClose }: { onClose: () => void }) {
  const create = useCreateSite()
  const toast = useToast()
  const [name, setName] = useState('')
  const [address, setAddress] = useState('')
  const [point, setPoint] = useState<{ lat: number; lon: number } | null>(null)
  const [radius, setRadius] = useState('50')
  const [requireInside, setRequireInside] = useState(false)
  const [locating, setLocating] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const reverseController = useRef<AbortController | null>(null)

  const radiusNumber = Number(radius)
  const radiusValid = Number.isInteger(radiusNumber) && radiusNumber >= 2 && radiusNumber <= 5000
  const valid = name.trim() !== '' && point !== null && radiusValid

  // Al mover el pin se consulta la dirección de ese punto (la última consulta cancela a la anterior).
  const movePin = useCallback((lat: number, lon: number) => {
    setPoint({ lat, lon })
    reverseController.current?.abort()
    const controller = new AbortController()
    reverseController.current = controller
    reversePlace(lat, lon, controller.signal)
      .then((place) => {
        if (!controller.signal.aborted && place) setAddress(place.label)
      })
      .catch(() => {
        // Sin dirección disponible: el pin y las coordenadas siguen siendo válidos.
      })
  }, [])

  useEffect(() => () => reverseController.current?.abort(), [])

  function pickPlace(place: Place) {
    reverseController.current?.abort()
    setAddress(place.label)
    setPoint({ lat: place.latitude, lon: place.longitude })
  }

  async function useMyLocation() {
    setLocating(true)
    const position = await getPosition(10_000)
    setLocating(false)
    if (!position) {
      toast('error', 'No se pudo obtener tu ubicación. Revisa el permiso del navegador.')
      return
    }
    movePin(position.latitude, position.longitude)
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!point) return
    setError(null)
    try {
      await create.mutateAsync({
        name: name.trim(),
        address: address.trim() || null,
        latitude: point.lat,
        longitude: point.lon,
        radiusMeters: radiusNumber,
        requireInside,
      })
      toast('success', 'Sede creada.')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo crear la sede.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="grid gap-6 lg:grid-cols-[22rem_1fr]" noValidate>
      <div className="space-y-4">
        <Field label="Nombre de la sede" required value={name} onChange={(e) => setName(e.target.value)} placeholder="Ej. Matriz" />
        <AddressSearch value={address} onTextChange={setAddress} onSelect={pickPlace} />

        <Button variant="secondary" onClick={() => void useMyLocation()} loading={locating}>
          <LocateFixed className="size-4" aria-hidden="true" />
          Usar mi ubicación actual
        </Button>

        <div>
          <Field
            label="Radio permitido (metros)"
            type="number"
            min={2}
            max={5000}
            required
            value={radius}
            onChange={(e) => setRadius(e.target.value)}
            error={radius !== '' && !radiusValid ? 'Escribe un número entero entre 2 y 5000.' : undefined}
          />
          <div className="mt-2 flex flex-wrap gap-1.5" role="group" aria-label="Radios sugeridos">
            {radiusPresets.map((preset) => (
              <button
                key={preset}
                type="button"
                onClick={() => setRadius(String(preset))}
                aria-pressed={radiusNumber === preset}
                className={clsx(
                  'rounded-full px-3 py-1 text-xs font-semibold transition-colors',
                  radiusNumber === preset ? 'bg-brand-900 text-white' : 'bg-slate-100 text-slate-600 hover:bg-slate-200',
                )}
              >
                {preset} m
              </button>
            ))}
          </div>
          {radiusValid && radiusNumber < RECOMMENDED_MIN_RADIUS && (
            <p role="note" className="mt-2 rounded-lg bg-amber-50 px-3 py-2 text-xs text-amber-800 ring-1 ring-amber-200">
              Con menos de {RECOMMENDED_MIN_RADIUS} m puede rechazarse a empleados que sí están en la sede: el GPS de un celular suele tener entre 5 y 20 m de
              margen. Úsalo solo si lo necesitas.
            </p>
          )}
        </div>

        <label className="flex cursor-pointer items-start gap-3 rounded-xl border border-slate-200 p-3 has-[:checked]:border-amber-400 has-[:checked]:bg-amber-50">
          <input
            type="checkbox"
            checked={requireInside}
            onChange={(e) => setRequireInside(e.target.checked)}
            className="mt-0.5 size-5 accent-amber-600"
          />
          <span>
            <span className="block text-sm font-semibold text-brand-900">Modo estricto</span>
            <span className="block text-xs text-slate-600">
              Si el empleado está fuera del radio, no podrá registrar y verá a cuántos metros está. Si lo dejas apagado, el registro se guarda y se marca como
              «fuera de sede».
            </span>
          </span>
        </label>
      </div>

      <div className="space-y-3">
        <MapPicker
          latitude={point?.lat ?? null}
          longitude={point?.lon ?? null}
          radiusMeters={radiusValid ? radiusNumber : 2}
          onChange={movePin}
          label="Mapa para ubicar la sede. Arrastra el pin o haz clic para moverlo."
          className="h-[min(52vh,26rem)] w-full rounded-2xl"
        />
        {point ? (
          <p className="text-xs text-slate-500">
            Arrastra el pin para ajustar la ubicación exacta. Coordenadas {point.lat.toFixed(6)}, {point.lon.toFixed(6)}.
          </p>
        ) : (
          <p className="text-xs text-slate-500">Busca una dirección, usa tu ubicación o haz clic en el mapa para colocar el pin.</p>
        )}

        {error && (
          <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
            {error}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button type="submit" loading={create.isPending} disabled={!valid}>
            Guardar sede
          </Button>
        </div>
      </div>
    </form>
  )
}
