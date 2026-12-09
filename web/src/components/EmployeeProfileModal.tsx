import clsx from 'clsx'
import { Briefcase, Building2, CalendarDays, Camera, Clock3, Hash, Mail, MapPin, ShieldCheck, UserRound } from 'lucide-react'
import type { ReactNode } from 'react'
import type { Employee } from '../api/types'
import { formatDate } from '../lib/format'
import { EmployeeAvatar } from './EmployeeAvatar'
import { Modal } from './ui'

const roleText: Record<string, string> = { Admin: 'Administrador', Supervisor: 'Supervisor', Employee: 'Empleado' }

/** Antigüedad legible ("2 años 3 meses") hasta hoy o hasta la baja. */
function tenure(hiredOn: string, until: string | null): string {
  const from = new Date(`${hiredOn}T00:00:00`)
  const to = until ? new Date(`${until}T00:00:00`) : new Date()
  let months = (to.getFullYear() - from.getFullYear()) * 12 + (to.getMonth() - from.getMonth())
  if (to.getDate() < from.getDate()) months -= 1
  if (months < 1) return 'Menos de un mes'
  const years = Math.floor(months / 12)
  const rest = months % 12
  const parts = [years > 0 ? `${years} ${years === 1 ? 'año' : 'años'}` : '', rest > 0 ? `${rest} ${rest === 1 ? 'mes' : 'meses'}` : '']
  return parts.filter(Boolean).join(' ')
}

interface EmployeeProfileModalProps {
  employee: Employee | null
  policyName: string | null
  siteName: string | null
  /** Quien puede cambiar la foto (el administrador). */
  canChangePhoto: boolean
  onChangePhoto: () => void
  onClose: () => void
}

/** Ficha del empleado: foto grande con anillo luminoso y sus datos clave. */
export function EmployeeProfileModal({ employee, policyName, siteName, canChangePhoto, onChangePhoto, onClose }: EmployeeProfileModalProps) {
  return (
    <Modal open={employee !== null} title="Ficha del empleado" onClose={onClose}>
      {employee && (
        <div className="space-y-5">
          <div className="relative overflow-hidden rounded-2xl bg-brand-950 px-5 pb-6 pt-7 text-white">
            <div className="grid-tech absolute inset-0 opacity-70" aria-hidden="true" />
            <div className="absolute -right-12 -top-16 size-56 rounded-full bg-accent-500/30 blur-3xl" aria-hidden="true" />
            <div className="absolute -bottom-20 -left-10 size-48 rounded-full bg-violet-glow/25 blur-3xl" aria-hidden="true" />

            <div className="relative flex flex-col items-center gap-4 text-center sm:flex-row sm:text-left">
              <div className="relative">
                <EmployeeAvatar
                  employeeId={employee.id}
                  name={employee.fullName}
                  photoVersion={employee.photoVersion}
                  size="xl"
                  muted={!employee.isActive}
                  glow
                />
                {canChangePhoto && (
                  <button
                    type="button"
                    onClick={onChangePhoto}
                    aria-label={employee.photoVersion ? 'Cambiar foto' : 'Agregar foto'}
                    className="absolute -bottom-1 -right-1 grid size-10 place-items-center rounded-full bg-white text-brand-900 shadow-lg ring-2 ring-brand-950 transition-transform hover:scale-110 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-400"
                  >
                    <Camera className="size-5" aria-hidden="true" />
                  </button>
                )}
              </div>

              <div className="min-w-0">
                <p className="text-xs font-semibold uppercase tracking-[0.2em] text-accent-400">
                  {employee.account ? (roleText[employee.account.role] ?? 'Empleado') : 'Sin acceso al sistema'}
                </p>
                <h3 className="mt-1 text-2xl font-extrabold leading-tight">{employee.fullName}</h3>
                <p className="mt-1 text-sm text-white/75">
                  {[employee.jobTitle, employee.department].filter(Boolean).join(' · ') || 'Sin puesto asignado'}
                </p>
                <div className="mt-3 flex flex-wrap justify-center gap-2 sm:justify-start">
                  <span className="inline-flex items-center gap-1.5 rounded-full bg-white/10 px-2.5 py-1 font-mono text-xs ring-1 ring-white/15">
                    <Hash className="size-3" aria-hidden="true" />
                    {employee.employeeNumber}
                  </span>
                  <span
                    className={clsx(
                      'inline-flex items-center gap-1.5 rounded-full px-2.5 py-1 text-xs font-semibold ring-1',
                      employee.isActive ? 'bg-emerald-400/15 text-emerald-200 ring-emerald-300/30' : 'bg-white/10 text-white/70 ring-white/20',
                    )}
                  >
                    <span className={clsx('size-1.5 rounded-full', employee.isActive ? 'bg-emerald-300' : 'bg-white/50')} aria-hidden="true" />
                    {employee.isActive ? 'Activo' : 'Dado de baja'}
                  </span>
                </div>
              </div>
            </div>
          </div>

          <dl className="grid gap-3 sm:grid-cols-2">
            <Item icon={Mail} label="Correo" value={employee.email} />
            <Item
              icon={CalendarDays}
              label="Ingreso"
              value={`${formatDate(employee.hiredOn)} · ${tenure(employee.hiredOn, employee.terminatedOn)}`}
            />
            <Item icon={Clock3} label="Horario" value={policyName ?? 'Sin política asignada'} />
            <Item icon={Building2} label="Sede" value={siteName ?? 'Sin sede asignada'} />
            <Item icon={UserRound} label="Supervisor" value={employee.managerName ?? 'Sin supervisor'} />
            <Item
              icon={ShieldCheck}
              label="Acceso al sistema"
              value={
                employee.account
                  ? `${roleText[employee.account.role] ?? employee.account.role}${employee.account.isActive ? '' : ' · desactivado'}${employee.account.pendingPasswordChange ? ' · contraseña temporal' : ''}`
                  : 'Aún no tiene cuenta'
              }
            />
            {employee.terminatedOn && <Item icon={Briefcase} label="Baja" value={formatDate(employee.terminatedOn)} />}
            {employee.department && <Item icon={MapPin} label="Departamento" value={employee.department} />}
          </dl>
        </div>
      )}
    </Modal>
  )
}

function Item({ icon: Icon, label, value }: { icon: typeof Mail; label: string; value: ReactNode }) {
  return (
    <div className="flex items-start gap-3 rounded-2xl bg-slate-50 px-4 py-3 ring-1 ring-slate-100">
      <span className="mt-0.5 grid size-8 shrink-0 place-items-center rounded-xl bg-white text-accent-600 ring-1 ring-slate-200">
        <Icon className="size-4" aria-hidden="true" />
      </span>
      <div className="min-w-0">
        <dt className="text-[11px] font-semibold uppercase tracking-wide text-slate-500">{label}</dt>
        <dd className="break-words text-sm font-medium text-slate-800">{value}</dd>
      </div>
    </div>
  )
}
