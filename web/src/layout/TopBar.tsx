import { useIsMutating } from '@tanstack/react-query'
import clsx from 'clsx'
import { Bell, Camera, ChevronDown, KeyRound, LogOut, ShieldCheck, type LucideIcon } from 'lucide-react'
import { useEffect, useId, useRef, useState } from 'react'
import { Link } from 'react-router'
import { useEmployeePhotoUrl } from '../api/queries'
import { ThemeScheduleEditor, ThemeSegmented } from '../components/ThemeControls'
import { useNow } from '../lib/hooks'
import { useRealtime, type RealtimeStatus } from '../lib/realtime'

export function initials(text: string): string {
  const parts = text.trim().split(/[\s@.]+/).filter(Boolean)
  return ((parts[0]?.[0] ?? '?') + (parts[1]?.[0] ?? '')).toUpperCase()
}

export interface AccountInfo {
  displayName: string
  email: string
  roleText: string
  workspace: string
  /** Empleado de la cuenta (el super administrador no tiene); permite mostrar y cambiar su foto. */
  employeeId?: string | null
  photoVersion?: string | null
}

interface AccountMenuProps {
  account: AccountInfo
  onChangePhoto?: () => void
  onChangePassword: () => void
  onTwoFactor: () => void
  onLogout: () => void
  /** "bar": botón con nombre (escritorio). "avatar": solo el círculo (barra móvil oscura). */
  variant?: 'bar' | 'avatar'
}

/** Menú de la cuenta: identidad, seguridad, tema y salida. Se cierra con Escape o al hacer clic fuera. */
export function AccountMenu({ account, onChangePhoto, onChangePassword, onTwoFactor, onLogout, variant = 'bar' }: AccountMenuProps) {
  const [open, setOpen] = useState(false)
  const photoUrl = useEmployeePhotoUrl(account.employeeId, account.photoVersion)
  const rootRef = useRef<HTMLDivElement>(null)
  const triggerRef = useRef<HTMLButtonElement>(null)
  const menuId = useId()

  useEffect(() => {
    if (!open) return
    const onPointer = (event: PointerEvent) => {
      if (rootRef.current && !rootRef.current.contains(event.target as Node)) setOpen(false)
    }
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpen(false)
        triggerRef.current?.focus()
      }
    }
    document.addEventListener('pointerdown', onPointer)
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('pointerdown', onPointer)
      document.removeEventListener('keydown', onKey)
    }
  }, [open])

  const run = (action: () => void) => () => {
    setOpen(false)
    action()
  }

  const avatar = (size: string) => (
    <span
      className={clsx(
        'relative grid shrink-0 place-items-center rounded-full bg-gradient-to-br from-accent-500 to-violet-glow font-bold text-white shadow-[0_0_0_2px_rgb(255_255_255/0.15)]',
        size,
      )}
      aria-hidden="true"
    >
      {photoUrl ? <img src={photoUrl} alt="" className="size-full rounded-full object-cover" draggable={false} /> : initials(account.displayName)}
      <span className="absolute -bottom-0.5 -right-0.5 size-3 rounded-full bg-emerald-400 ring-2 ring-white" />
    </span>
  )

  return (
    <div ref={rootRef} className="relative">
      <button
        ref={triggerRef}
        type="button"
        onClick={() => setOpen((value) => !value)}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        aria-label={`Cuenta de ${account.displayName}`}
        className={clsx(
          'flex items-center gap-2.5 rounded-full transition-all focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent-500',
          variant === 'bar' && 'py-1 pl-1 pr-3 ring-1 ring-slate-200 hover:bg-slate-50 hover:ring-slate-300',
        )}
      >
        {avatar(variant === 'bar' ? 'size-9 text-xs' : 'size-9 text-xs')}
        {variant === 'bar' && (
          <>
            <span className="hidden min-w-0 text-left xl:block">
              <span className="block max-w-40 truncate text-sm font-semibold text-slate-900">{account.displayName}</span>
              <span className="block max-w-40 truncate text-xs text-slate-500">{account.roleText}</span>
            </span>
            <ChevronDown className={clsx('size-4 text-slate-500 transition-transform duration-300', open && 'rotate-180')} aria-hidden="true" />
          </>
        )}
      </button>

      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label="Opciones de la cuenta"
          className="menu-in absolute right-0 top-[calc(100%+0.6rem)] z-50 w-72 overflow-hidden rounded-2xl bg-white text-slate-800 shadow-[0_24px_60px_-12px_rgb(2_6_23/0.35)] ring-1 ring-slate-200"
        >
          {/* Encabezado con el degradado de la empresa. */}
          <div className="relative overflow-hidden bg-brand-950 px-4 py-4 text-white">
            <div className="grid-tech absolute inset-0 opacity-60" aria-hidden="true" />
            <div className="absolute -right-10 -top-10 size-32 rounded-full bg-accent-500/30 blur-2xl" aria-hidden="true" />
            <div className="relative flex items-center gap-3">
              {avatar('size-11 text-sm')}
              <div className="min-w-0">
                <p className="truncate text-sm font-semibold" title={account.displayName}>
                  {account.displayName}
                </p>
                {account.email !== account.displayName && <p className="truncate text-xs text-white/70">{account.email}</p>}
                <p className="mt-1 inline-flex items-center gap-1.5 rounded-full bg-white/10 px-2 py-0.5 text-[11px] font-medium text-white/85">
                  {account.roleText}
                  <span className="text-slate-400">·</span>
                  <span className="max-w-28 truncate">{account.workspace}</span>
                </p>
              </div>
            </div>
          </div>

          <div className="p-2">
            {account.employeeId && onChangePhoto && <MenuItem icon={Camera} label="Mi foto de perfil" onClick={run(onChangePhoto)} />}
            <MenuItem icon={KeyRound} label="Cambiar contraseña" onClick={run(onChangePassword)} />
            <MenuItem icon={ShieldCheck} label="Verificación en dos pasos" onClick={run(onTwoFactor)} />
          </div>

          <div className="border-t border-slate-200 px-4 py-3">
            <p className="mb-2 text-[11px] font-semibold uppercase tracking-wider text-slate-500">Tema</p>
            <ThemeSegmented />
            <ThemeScheduleEditor className="mt-2" />
          </div>

          <div className="border-t border-slate-200 p-2">
            <MenuItem icon={LogOut} label="Cerrar sesión" onClick={run(onLogout)} danger />
          </div>
        </div>
      )}
    </div>
  )
}

function MenuItem({ icon: Icon, label, onClick, danger }: { icon: LucideIcon; label: string; onClick: () => void; danger?: boolean }) {
  return (
    <button
      type="button"
      role="menuitem"
      onClick={onClick}
      className={clsx(
        'group flex w-full items-center gap-3 rounded-xl px-3 py-2.5 text-sm font-medium transition-colors',
        danger ? 'text-red-600 hover:bg-red-50' : 'text-slate-700 hover:bg-slate-100',
      )}
    >
      <span
        className={clsx(
          'grid size-8 place-items-center rounded-lg transition-transform group-hover:scale-110',
          danger ? 'bg-red-50 text-red-600' : 'bg-slate-100 text-slate-600 group-hover:text-accent-700',
        )}
        aria-hidden="true"
      >
        <Icon className="size-4" />
      </span>
      {label}
    </button>
  )
}

const statusLook: Record<RealtimeStatus, { label: string; dot: string }> = {
  live: { label: 'En vivo', dot: 'bg-emerald-400' },
  connecting: { label: 'Conectando', dot: 'bg-amber-400' },
  reconnecting: { label: 'Reconectando', dot: 'bg-amber-400' },
  offline: { label: 'Sin conexión en vivo', dot: 'bg-slate-400' },
}

/** Campana: a dónde lleva y cuántos pendientes tiene (incidencias para la empresa, avisos para la plataforma). */
export interface BellInfo {
  href: string
  count: number
  /** Texto accesible con el número, por ejemplo "3 incidencias por aprobar". */
  label: (count: number) => string
  emptyLabel: string
}

interface TopBarProps extends Omit<AccountMenuProps, 'variant'> {
  title: string
  bell: BellInfo | null
  showRealtime: boolean
}

/** Barra superior del área de trabajo (escritorio): contexto de la pantalla a la izquierda, cuenta a la derecha. */
export function TopBar({ title, bell, showRealtime, ...account }: TopBarProps) {
  const pendingCount = bell?.count ?? 0
  const now = useNow(30_000)
  const { status } = useRealtime()
  const look = statusLook[status]
  const today = now.toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'long' })

  return (
    <header className="sticky top-0 z-30 hidden h-16 items-center gap-4 border-b border-slate-200 bg-white/80 px-10 backdrop-blur-xl lg:flex">
      <div className="min-w-0 flex-1">
        <p className="truncate text-sm font-semibold text-slate-900" key={title}>
          <span className="animate-page inline-block">{title}</span>
        </p>
        <p className="truncate text-xs capitalize text-slate-500">{today}</p>
      </div>

      {showRealtime && (
        <span className="hidden items-center gap-2 rounded-full px-3 py-1.5 text-xs font-medium text-slate-600 ring-1 ring-slate-200 md:inline-flex" title="Estado del canal en tiempo real">
          <span className="relative flex size-2">
            {status === 'live' && <span className={clsx('absolute inset-0 animate-ping rounded-full opacity-75', look.dot)} />}
            <span className={clsx('relative size-2 rounded-full', look.dot)} />
          </span>
          {look.label}
        </span>
      )}

      {bell && (
        <Link
          to={bell.href}
          className="relative grid size-10 place-items-center rounded-full text-slate-600 ring-1 ring-slate-200 transition-colors hover:bg-slate-50 hover:text-slate-900"
          aria-label={pendingCount > 0 ? bell.label(pendingCount) : bell.emptyLabel}
          title={pendingCount > 0 ? bell.label(pendingCount) : bell.emptyLabel}
        >
          <Bell className={clsx('size-5', pendingCount > 0 && 'origin-top animate-[bell_2.4s_ease-in-out_infinite]')} aria-hidden="true" />
          {pendingCount > 0 && (
            <span className="absolute -right-1 -top-1 grid min-w-5 animate-pop place-items-center rounded-full bg-red-500 px-1 text-[11px] font-bold text-white ring-2 ring-white">
              {pendingCount > 99 ? '99+' : pendingCount}
            </span>
          )}
        </Link>
      )}

      <AccountMenu {...account} variant="bar" />
    </header>
  )
}

/** Haz de luz en el borde superior mientras se guarda, actualiza o borra algo. */
export function MutationActivityBar() {
  const mutating = useIsMutating()
  if (mutating === 0) return null
  return (
    <div className="pointer-events-none fixed inset-x-0 top-0 z-[60] h-0.5 overflow-hidden" role="progressbar" aria-label="Guardando cambios">
      <div className="activity-beam h-full w-1/2 bg-gradient-to-r from-transparent via-accent-400 to-transparent shadow-[0_0_12px_2px_var(--color-accent-400)]" />
    </div>
  )
}
