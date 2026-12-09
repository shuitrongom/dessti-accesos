import clsx from 'clsx'
import {
  Ban,
  CircleCheck,
  Coffee,
  FileCheck2,
  FileUp,
  QrCode,
  Globe,
  MapPin,
  MapPinOff,
  Monitor,
  ShieldAlert,
  Smartphone,
  Timer,
  UserCheck,
  UserCog,
  type LucideIcon,
} from 'lucide-react'
import { lazy, Suspense } from 'react'
import type { AccessKind, AccessMovement, AccessRejection, AccessSource } from '../api/types'
import { accessLabels, formatDate, formatDistance } from '../lib/format'
import { timeIn } from '../lib/history'
import { SelfiePanel } from './SelfiePanel'
import { Modal, Skeleton } from './ui'

// Leaflet solo se descarga si alguien abre el detalle de un movimiento con ubicación.
const EvidenceMap = lazy(() => import('./EvidenceMap').then((m) => ({ default: m.EvidenceMap })))

export const kindIcon: Record<AccessKind, LucideIcon> = {
  CheckIn: UserCheck,
  MealStart: Coffee,
  MealEnd: Timer,
  CheckOut: CircleCheck,
}

/** Color por tipo de movimiento: da ritmo visual a la bitácora. */
export const kindTone: Record<AccessKind, string> = {
  CheckIn: 'bg-emerald-100 text-emerald-700 ring-emerald-200',
  MealStart: 'bg-amber-100 text-amber-700 ring-amber-200',
  MealEnd: 'bg-sky-100 text-sky-700 ring-sky-200',
  CheckOut: 'bg-violet-100 text-violet-700 ring-violet-200',
}

export const rejectionLabels: Record<AccessRejection, string> = {
  OutsideGeofence: 'Fuera de la geocerca',
  LocationRequired: 'Sin ubicación',
  InvalidSequence: 'Fuera de orden',
  LowAccuracy: 'GPS impreciso',
  UnapprovedDevice: 'Equipo no autorizado',
  InvalidKioskCode: 'Código de kiosco inválido',
  MockedLocation: 'Ubicación simulada',
  SelfieRequired: 'Sin selfie vigente',
}

const rejectionHints: Record<AccessRejection, string> = {
  OutsideGeofence: 'Se intentó registrar lejos del punto permitido; no se guardó el registro.',
  LocationRequired: 'El navegador no compartió la ubicación y la zona la exige; no se guardó el registro.',
  InvalidSequence: 'El movimiento no correspondía al orden del día (por ejemplo, una salida sin entrada).',
  LowAccuracy: 'El GPS del equipo reportó una precisión peor que la permitida para la zona; no se guardó el registro.',
  UnapprovedDevice: 'La empresa exige equipos autorizados y este aún no lo estaba; no se guardó el registro.',
  InvalidKioskCode: 'El código del kiosco había vencido o no era válido; no se guardó el registro.',
  MockedLocation: 'El teléfono avisó que la ubicación era simulada (GPS falso); no se guardó el registro.',
  SelfieRequired: 'La app no envió una selfie vigente, o la de referencia venció; no se guardó el registro.',
}

const sourceCopy: Record<AccessSource, { label: string; icon: LucideIcon }> = {
  Web: { label: 'Web', icon: Globe },
  Mobile: { label: 'App móvil', icon: Smartphone },
  Import: { label: 'Carga masiva', icon: FileUp },
  Correction: { label: 'Incidencia aprobada', icon: FileCheck2 },
  Kiosk: { label: 'Kiosco QR', icon: QrCode },
}

function Chip({ icon: Icon, children, tone = 'bg-slate-100 text-slate-600' }: { icon?: LucideIcon; children: React.ReactNode; tone?: string }) {
  return (
    <span className={clsx('inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] font-medium', tone)}>
      {Icon && <Icon className="size-3" aria-hidden="true" />}
      {children}
    </span>
  )
}

/** Fila de la bitácora: ícono por tipo, hora exacta y chips de contexto. Es un botón que abre el detalle. */
export function MovementRow({
  movement,
  timeZone,
  showEmployee,
  onOpen,
}: {
  movement: AccessMovement
  timeZone: string
  showEmployee: boolean
  onOpen: (movement: AccessMovement) => void
}) {
  const rejected = movement.outcome === 'Rejected'
  const Icon = rejected ? Ban : kindIcon[movement.kind]
  const source = movement.source ? sourceCopy[movement.source] : null

  return (
    <li>
      <button
        type="button"
        onClick={() => onOpen(movement)}
        className={clsx(
          'group flex w-full items-center gap-3 rounded-2xl px-3 py-2.5 text-left transition-colors hover:bg-slate-50 focus-visible:bg-slate-50',
          rejected && 'bg-red-50/40 hover:bg-red-50',
        )}
      >
        <span
          className={clsx(
            'grid size-10 shrink-0 place-items-center rounded-xl ring-1',
            rejected ? 'bg-red-100 text-red-600 ring-red-200' : kindTone[movement.kind],
          )}
          aria-hidden="true"
        >
          <Icon className="size-5" />
        </span>

        <div className="min-w-0 flex-1">
          <p className="flex flex-wrap items-center gap-x-2 text-sm">
            <span className={clsx('font-semibold', rejected ? 'text-red-800' : 'text-slate-900')}>
              {rejected ? `Intento de ${accessLabels[movement.kind].toLowerCase()}` : accessLabels[movement.kind]}
            </span>
            {showEmployee && <span className="truncate text-slate-500">· {movement.employeeName}</span>}
          </p>
          <div className="mt-1 flex flex-wrap gap-1.5">
            {rejected && movement.rejectionReason && (
              <Chip icon={ShieldAlert} tone="bg-red-100 text-red-800">
                {rejectionLabels[movement.rejectionReason]}
                {movement.distanceMeters !== null && ` · a ${formatDistance(movement.distanceMeters)}`}
              </Chip>
            )}
            {movement.withinGeofence === true && (
              <Chip icon={MapPin} tone="bg-emerald-50 text-emerald-700">
                En zona
              </Chip>
            )}
            {movement.withinGeofence === false && (
              <Chip icon={MapPinOff} tone="bg-amber-50 text-amber-800">
                Fuera de zona
              </Chip>
            )}
            {source && <Chip icon={source.icon}>{source.label}</Chip>}
            {movement.device && (
              <Chip icon={movement.deviceKind === 'WebDesktop' ? Monitor : Smartphone}>{movement.device}</Chip>
            )}
            {movement.selfService === false && movement.source !== 'Import' && movement.source !== 'Correction' && (
              <Chip icon={UserCog} tone="bg-violet-50 text-violet-700">
                Capturado por administración
              </Chip>
            )}
          </div>
        </div>

        <time dateTime={movement.occurredAtUtc} className="shrink-0 text-right">
          <span className={clsx('block text-base font-bold tabular-nums', rejected ? 'text-red-700' : 'text-brand-900')}>
            {timeIn(movement.occurredAtUtc, timeZone, false)}
          </span>
          <span className="block text-[11px] tabular-nums text-slate-400">{timeIn(movement.occurredAtUtc, timeZone)}</span>
        </time>
      </button>
    </li>
  )
}

/** Detalle completo de un movimiento, con su ubicación en el mapa cuando existe. */
export function MovementDetailModal({
  movement,
  timeZone,
  onClose,
}: {
  movement: AccessMovement | null
  timeZone: string
  onClose: () => void
}) {
  const rejected = movement?.outcome === 'Rejected'
  const hasLocation = movement?.latitude != null && movement.longitude != null
  const zone = movement?.zone ?? null
  const distance = movement?.distanceMeters ?? null
  // Con zona y distancia se decide por la geometría (un intento rechazado por otro motivo pudo estar dentro).
  const outside = zone && distance !== null ? distance > zone.radiusMeters : rejected || movement?.withinGeofence === false
  // Cuánto se alejó del borde permitido (no del centro): es lo que importa para saber si fue error o intento de engaño.
  const beyondEdge = zone && distance !== null ? Math.max(0, distance - zone.radiusMeters) : null

  return (
    <Modal open={movement !== null} title={movement ? (rejected ? 'Intento rechazado' : accessLabels[movement.kind]) : ''} onClose={onClose} wide={hasLocation}>
      {movement && (
        <div className={clsx('grid gap-6', hasLocation && 'lg:grid-cols-[1fr_1.2fr]')}>
          <div className="space-y-4">
            <div
              className={clsx(
                'rounded-2xl px-4 py-3 ring-1',
                rejected ? 'bg-red-50 text-red-900 ring-red-200' : 'bg-emerald-50 text-emerald-900 ring-emerald-200',
              )}
            >
              <p className="text-sm font-semibold">{rejected ? 'No se registró' : 'Registro aceptado'}</p>
              <p className="text-xs opacity-90">
                {rejected && movement.rejectionReason ? rejectionHints[movement.rejectionReason] : 'Cuenta para el cálculo de la asistencia del día.'}
              </p>
            </div>

            {outside && hasLocation && zone && beyondEdge !== null && beyondEdge > 0 && (
              <div className="flex items-start gap-3 rounded-2xl bg-amber-50 px-4 py-3 text-amber-900 ring-1 ring-amber-200">
                <MapPinOff className="mt-0.5 size-5 shrink-0" aria-hidden="true" />
                <div>
                  <p className="text-sm font-semibold">
                    {rejected ? 'Quiso registrar' : 'Registró'} a {formatDistance(beyondEdge)} fuera de {zone.kind === 'Home' ? 'su domicilio' : zone.name}
                  </p>
                  <p className="text-xs opacity-90">
                    El punto rojo del mapa es donde estaba su equipo; el círculo azul es la zona permitida ({formatDistance(zone.radiusMeters)} de radio).
                    {movement.accuracyMeters != null && ` El GPS reportó ±${formatDistance(movement.accuracyMeters)} de precisión.`}
                  </p>
                </div>
              </div>
            )}

            {movement.source === 'Mobile' && <SelfiePanel movementId={movement.id} employeeId={movement.employeeId} />}

            <dl className="divide-y divide-slate-100 rounded-2xl ring-1 ring-slate-200">
              <DetailRow label="Empleado" value={`${movement.employeeName} · ${movement.employeeNumber}`} />
              <DetailRow label="Movimiento" value={accessLabels[movement.kind]} />
              <DetailRow
                label="Fecha y hora"
                value={`${formatDate(movement.localDate, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })} · ${timeIn(movement.occurredAtUtc, timeZone)}`}
              />
              {movement.rejectionReason && <DetailRow label="Motivo" value={rejectionLabels[movement.rejectionReason]} />}
              {zone && (
                <DetailRow label="Zona que aplicaba" value={`${zone.name} · radio ${formatDistance(zone.radiusMeters)}`} />
              )}
              {distance !== null && <DetailRow label="Distancia al centro de la zona" value={formatDistance(distance)} />}
              {movement.accuracyMeters != null && <DetailRow label="Precisión del GPS" value={`±${formatDistance(movement.accuracyMeters)}`} />}
              {movement.withinGeofence !== null && (
                <DetailRow label="Geocerca" value={movement.withinGeofence ? 'Dentro de la zona' : 'Fuera de la zona'} />
              )}
              {movement.source && <DetailRow label="Origen" value={sourceCopy[movement.source].label} />}
              <DetailRow
                label="Registró"
                value={
                  movement.selfService === null
                    ? 'Sin dato'
                    : movement.selfService
                      ? 'El propio empleado'
                      : movement.source === 'Import'
                        ? 'Carga masiva'
                        : movement.source === 'Correction'
                          ? 'Incidencia aprobada (olvido de checada)'
                          : 'Administración o supervisor'
                }
              />
              {movement.device && <DetailRow label="Equipo" value={movement.device} />}
              {movement.ipAddress && <DetailRow label="IP" value={movement.ipAddress} mono />}
              {hasLocation && (
                <DetailRow label="Coordenadas" value={`${movement.latitude?.toFixed(6)}, ${movement.longitude?.toFixed(6)}`} mono />
              )}
              <DetailRow label="Zona horaria" value={timeZone} />
            </dl>
          </div>

          {hasLocation && (
            <div>
              <p className="mb-2 text-sm font-semibold text-brand-900">{rejected ? 'Desde dónde quiso registrar' : 'Ubicación del registro'}</p>
              <Suspense fallback={<Skeleton className="h-80 w-full rounded-2xl" />}>
                <EvidenceMap
                  latitude={movement.latitude ?? 0}
                  longitude={movement.longitude ?? 0}
                  accuracyMeters={movement.accuracyMeters ?? null}
                  zone={zone}
                  inside={!outside}
                  distanceMeters={distance}
                  label={`${rejected ? 'Intento de ' : ''}${accessLabels[movement.kind].toLowerCase()} en el mapa`}
                  className="h-80 w-full rounded-2xl ring-1 ring-slate-200"
                />
              </Suspense>
              <ul className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs text-slate-500">
                <li className="flex items-center gap-1.5">
                  <span className={clsx('size-2.5 rounded-full', outside ? 'bg-red-600' : 'bg-emerald-600')} aria-hidden="true" />
                  {rejected ? 'Intento' : 'Registro'}
                </li>
                {zone && (
                  <li className="flex items-center gap-1.5">
                    <span className="size-2.5 rounded-full bg-[#60A5FA] ring-2 ring-[#2B4FB3]" aria-hidden="true" />
                    Zona permitida
                  </li>
                )}
                {movement.accuracyMeters != null && <li>Halo punteado: margen de error del GPS</li>}
                {!zone && <li>Sin zona guardada (registro anterior a este dato o día libre)</li>}
              </ul>
            </div>
          )}
        </div>
      )}
    </Modal>
  )
}

function DetailRow({ label, value, mono = false }: { label: string; value: string; mono?: boolean }) {
  return (
    <div className="flex items-start justify-between gap-4 px-4 py-2.5 text-sm">
      <dt className="shrink-0 text-slate-500">{label}</dt>
      <dd className={clsx('text-right font-medium text-slate-800', mono && 'font-mono text-xs')}>{value}</dd>
    </div>
  )
}
