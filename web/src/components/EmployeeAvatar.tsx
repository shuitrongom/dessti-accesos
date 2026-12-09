import clsx from 'clsx'
import { useEmployeePhotoUrl } from '../api/queries'

const sizes = {
  sm: 'size-8 text-xs',
  md: 'size-10 text-sm',
  lg: 'size-16 text-xl',
  xl: 'size-32 text-4xl sm:size-36',
} as const

export type AvatarSize = keyof typeof sizes

export function initialsOf(text: string): string {
  const parts = text.trim().split(/[\s@.]+/).filter(Boolean)
  return ((parts[0]?.[0] ?? '?') + (parts[1]?.[0] ?? '')).toUpperCase()
}

interface EmployeeAvatarProps {
  employeeId: string | null | undefined
  name: string
  photoVersion?: string | null
  size?: AvatarSize
  /** Empleado dado de baja: se apaga el color. */
  muted?: boolean
  /** Anillo luminoso giratorio (perfil). */
  glow?: boolean
  className?: string
}

/** Foto del empleado; si no tiene (o aún carga), sus iniciales sobre el degradado de la empresa. */
export function EmployeeAvatar({ employeeId, name, photoVersion, size = 'md', muted = false, glow = false, className }: EmployeeAvatarProps) {
  const url = useEmployeePhotoUrl(employeeId, photoVersion)

  const face = (
    <span
      className={clsx(
        'relative grid shrink-0 place-items-center overflow-hidden rounded-full font-bold text-white',
        sizes[size],
        muted ? 'bg-slate-300' : 'bg-gradient-to-br from-accent-500 to-violet-glow',
        muted && url && 'grayscale',
        !glow && className,
      )}
      role="img"
      aria-label={url ? `Foto de ${name}` : `Iniciales de ${name}`}
    >
      {url ? <img src={url} alt="" className="size-full object-cover" draggable={false} /> : initialsOf(name)}
    </span>
  )

  if (!glow) return face

  return (
    <span className={clsx('relative inline-grid shrink-0 place-items-center p-1', className)}>
      <span className="logo-ring absolute inset-0 rounded-full opacity-90" aria-hidden="true" />
      <span className="absolute inset-[3px] rounded-full bg-brand-950" aria-hidden="true" />
      <span className="relative rounded-full p-0.5">{face}</span>
    </span>
  )
}
