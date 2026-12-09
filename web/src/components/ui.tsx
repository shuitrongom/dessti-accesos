import clsx from 'clsx'
import { AlertCircle, Eye, EyeOff, Loader2, X } from 'lucide-react'
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useId,
  useMemo,
  useRef,
  useState,
  type ButtonHTMLAttributes,
  type ComponentType,
  type CSSProperties,
  type InputHTMLAttributes,
  type ReactNode,
  type SelectHTMLAttributes,
} from 'react'
import type { AttendanceStatus } from '../api/types'
import { statusLabels } from '../lib/format'
import { inferToastAction, toastTitles, type ToastAction } from '../lib/toastAction'
import { TechHero } from './TechHero'

/* ───────────── Botón ───────────── */

type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger'

interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant
  loading?: boolean
}

const buttonStyles: Record<ButtonVariant, string> = {
  primary: 'bg-brand-900 text-white hover:bg-brand-700 disabled:bg-slate-300',
  secondary: 'border border-slate-300 bg-white text-slate-700 hover:bg-slate-50 disabled:text-slate-400',
  ghost: 'text-slate-600 hover:bg-slate-100',
  danger: 'bg-red-600 text-white hover:bg-red-700 disabled:bg-slate-300',
}

export function Button({ variant = 'primary', loading = false, className, children, disabled, ...rest }: ButtonProps) {
  return (
    <button
      type="button"
      className={clsx(
        'inline-flex min-h-10 items-center justify-center gap-2 rounded-lg px-4 text-sm font-semibold transition-colors disabled:cursor-not-allowed',
        buttonStyles[variant],
        className,
      )}
      disabled={disabled || loading}
      aria-busy={loading || undefined}
      {...rest}
    >
      {loading && <Loader2 className="size-4 animate-spin" aria-hidden="true" />}
      {children}
    </button>
  )
}

/* ───────────── Campos de formulario ───────────── */

const fieldBase =
  'block min-h-10 w-full rounded-lg border bg-white px-3 text-sm text-slate-900 shadow-xs placeholder:text-slate-400 focus:border-accent-600 disabled:bg-slate-100'

interface FieldProps extends InputHTMLAttributes<HTMLInputElement> {
  label: string
  error?: string | undefined
  hint?: string | undefined
}

export function Field({ label, error, hint, className, id, ...rest }: FieldProps) {
  const generated = useId()
  const inputId = id ?? generated
  const describedBy = error ? `${inputId}-error` : hint ? `${inputId}-hint` : undefined
  const [visible, setVisible] = useState(false)
  const isPassword = rest.type === 'password'
  const { type, ...inputProps } = rest
  return (
    <div className={className}>
      <label htmlFor={inputId} className="mb-1 block text-sm font-medium text-slate-700">
        {label}
      </label>
      <div className="relative">
        <input
          id={inputId}
          type={isPassword && visible ? 'text' : type}
          className={clsx(fieldBase, isPassword && 'pr-11', error ? 'border-red-500' : 'border-slate-300')}
          aria-invalid={error ? true : undefined}
          aria-describedby={describedBy}
          {...inputProps}
        />
        {isPassword && (
          <button
            type="button"
            onClick={() => setVisible((v) => !v)}
            aria-label={visible ? 'Ocultar contraseña' : 'Mostrar contraseña'}
            aria-pressed={visible}
            className="absolute right-1 top-1/2 grid size-8 -translate-y-1/2 place-items-center rounded-md text-slate-500 hover:bg-slate-100"
          >
            {visible ? <EyeOff className="size-4" aria-hidden="true" /> : <Eye className="size-4" aria-hidden="true" />}
          </button>
        )}
      </div>
      {error ? (
        <p id={`${inputId}-error`} className="mt-1 text-xs text-red-600">
          {error}
        </p>
      ) : hint ? (
        <p id={`${inputId}-hint`} className="mt-1 text-xs text-slate-500">
          {hint}
        </p>
      ) : null}
    </div>
  )
}

interface SelectFieldProps extends SelectHTMLAttributes<HTMLSelectElement> {
  label: string
  error?: string | undefined
}

export function SelectField({ label, error, className, id, children, ...rest }: SelectFieldProps) {
  const generated = useId()
  const selectId = id ?? generated
  return (
    <div className={className}>
      <label htmlFor={selectId} className="mb-1 block text-sm font-medium text-slate-700">
        {label}
      </label>
      <select
        id={selectId}
        className={clsx(fieldBase, error ? 'border-red-500' : 'border-slate-300')}
        aria-invalid={error ? true : undefined}
        {...rest}
      >
        {children}
      </select>
      {error && <p className="mt-1 text-xs text-red-600">{error}</p>}
    </div>
  )
}

/* ───────────── Contenedores y estados ───────────── */

export function Card({ className, children }: { className?: string; children: ReactNode }) {
  return <section className={clsx('tech-card rounded-card bg-white shadow-card ring-1 ring-slate-900/5', className)}>{children}</section>
}

/** Encabezado de tarjeta con ícono, título, subtítulo y una acción opcional a la derecha. */
export function SectionTitle({
  icon: Icon,
  title,
  subtitle,
  action,
}: {
  icon: ComponentType<{ className?: string }>
  title: string
  subtitle?: string
  action?: ReactNode
}) {
  return (
    <div className="mb-4 flex items-start justify-between gap-3">
      <div className="flex items-start gap-3">
        <span className="grid size-9 shrink-0 place-items-center rounded-xl bg-accent-50 text-accent-700 ring-1 ring-accent-500/20">
          <Icon className="size-4" aria-hidden="true" />
        </span>
        <div>
          <h2 className="font-semibold text-brand-900">{title}</h2>
          {subtitle && <p className="text-sm text-slate-500">{subtitle}</p>}
        </div>
      </div>
      {action}
    </div>
  )
}

/**
 * Encabezado de cada pantalla con la identidad tecnológica (malla, auroras, globo de circuitos y ondas).
 * Las acciones van en `.on-dark`, que adapta los botones para leerse sobre el fondo oscuro.
 */
export function PageHeader({ title, description, actions, eyebrow }: { title: string; description?: string; actions?: ReactNode; eyebrow?: string }) {
  return (
    <TechHero compact className="mb-6">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div className="min-w-0 max-w-3xl">
          {eyebrow && (
            <p className="mb-2 inline-flex items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-[11px] font-semibold uppercase tracking-[0.2em] text-accent-400">
              <span className="size-1.5 rounded-full bg-accent-400" aria-hidden="true" />
              {eyebrow}
            </p>
          )}
          <h1 className="flex items-center gap-3 text-2xl font-extrabold tracking-tight text-white sm:text-3xl">
            <span className="h-7 w-1.5 shrink-0 rounded-full bg-gradient-to-b from-accent-400 to-violet-glow shadow-[0_0_12px_var(--color-accent-400)]" aria-hidden="true" />
            {title}
          </h1>
          {description && <p className="mt-2 text-sm leading-relaxed text-white/70">{description}</p>}
        </div>
        {actions && <div className="on-dark flex flex-wrap gap-2">{actions}</div>}
      </div>
    </TechHero>
  )
}

export function Spinner({ label = 'Cargando' }: { label?: string }) {
  return (
    <div role="status" className="flex items-center justify-center gap-2 py-10 text-sm text-slate-500">
      <Loader2 className="size-5 animate-spin" aria-hidden="true" />
      <span>{label}…</span>
    </div>
  )
}

export function EmptyState({ title, description, action }: { title: string; description?: string; action?: ReactNode }) {
  return (
    <div className="px-6 py-12 text-center">
      <p className="font-semibold text-slate-700">{title}</p>
      {description && <p className="mx-auto mt-1 max-w-sm text-sm text-slate-500">{description}</p>}
      {action && <div className="mt-4">{action}</div>}
    </div>
  )
}

export function ErrorState({ message, onRetry }: { message: string; onRetry?: () => void }) {
  return (
    <div role="alert" className="flex flex-col items-center gap-3 px-6 py-10 text-center">
      <AlertCircle className="size-8 text-red-500" aria-hidden="true" />
      <p className="text-sm text-slate-700">{message}</p>
      {onRetry && (
        <Button variant="secondary" onClick={onRetry}>
          Reintentar
        </Button>
      )}
    </div>
  )
}

const statusStyles: Record<AttendanceStatus, string> = {
  NoSchedule: 'bg-orange-100 text-orange-800',
  Pending: 'bg-slate-100 text-slate-700',
  OnTime: 'bg-emerald-100 text-emerald-800',
  Late: 'bg-amber-100 text-amber-800',
  Absent: 'bg-red-100 text-red-800',
  Holiday: 'bg-sky-100 text-sky-800',
  RestDay: 'bg-violet-100 text-violet-800',
  Justified: 'bg-teal-100 text-teal-800',
}

export function StatusBadge({ status }: { status: AttendanceStatus }) {
  return (
    <span className={clsx('inline-flex items-center rounded-full px-2.5 py-0.5 text-xs font-semibold', statusStyles[status])}>
      {statusLabels[status]}
    </span>
  )
}

/* ───────────── Modal (elemento <dialog> nativo: foco atrapado y cierre con Esc) ───────────── */

export function Modal({
  open,
  title,
  onClose,
  children,
  wide = false,
  dismissible = true,
}: {
  open: boolean
  title: string
  onClose: () => void
  children: ReactNode
  /** Modal ancho, por ejemplo para mapas. */
  wide?: boolean
  /** Si es falso, no se cierra con Esc, clic fuera ni botón de cerrar (por ejemplo, cambio de contraseña obligatorio). */
  dismissible?: boolean
}) {
  const ref = useRef<HTMLDialogElement>(null)
  const titleId = useId()

  useEffect(() => {
    const dialog = ref.current
    if (!dialog) return
    if (open && !dialog.open) dialog.showModal()
    if (!open && dialog.open) dialog.close()
  }, [open])

  return (
    <dialog
      ref={ref}
      aria-labelledby={titleId}
      onClose={onClose}
      onCancel={(event) => {
        if (!dismissible) event.preventDefault()
      }}
      onClick={(event) => {
        if (dismissible && event.target === ref.current) onClose()
      }}
      className={clsx(
        'm-auto max-w-[calc(100vw-1.5rem)] rounded-3xl bg-white p-0 shadow-[0_30px_80px_-20px_rgb(6_22_41/0.55)] ring-1 ring-slate-900/10',
        wide ? 'w-[min(96vw,64rem)]' : 'w-[min(92vw,40rem)]',
      )}
    >
      {open && (
        <div className="max-h-[85vh] overflow-y-auto p-6">
          <div className="mb-4 flex items-start justify-between gap-4">
            <h2 id={titleId} className="text-lg font-bold text-brand-900">
              {title}
            </h2>
            {dismissible && (
              <button type="button" onClick={onClose} aria-label="Cerrar" className="rounded-lg p-1.5 text-slate-500 transition-colors hover:bg-slate-100">
                <X className="size-5" aria-hidden="true" />
              </button>
            )}
          </div>
          {children}
        </div>
      )}
    </dialog>
  )
}

/* ───────────── Avisos (toasts) ───────────── */

type ToastKind = 'success' | 'error' | 'info'
interface ToastItem {
  id: number
  action: ToastAction
  message: string
  leaving: boolean
}

const MAX_TOASTS = 4

/** Ícono, color y trazo animado de cada acción. Los trazos se "dibujan" al aparecer. */
const toastLook: Record<ToastAction, { color: string; paths: string[]; sparks: boolean }> = {
  created: { color: '#10b981', paths: ['M5 12.5l4.5 4.5L19 7.5'], sparks: true },
  updated: { color: '#38bdf8', paths: ['M4 20h4L18.5 9.5a2.12 2.12 0 0 0-3-3L5 17v3', 'M13.5 6.5l3 3'], sparks: true },
  deleted: { color: '#f43f5e', paths: ['M4 7h16', 'M6 7l1 13h10l1-13', 'M9.5 7V4.5h5V7', 'M10 11v5.5M14 11v5.5'], sparks: false },
  done: { color: 'var(--color-accent-500)', paths: ['M5 12.5l4.5 4.5L19 7.5'], sparks: true },
  error: { color: '#ef4444', paths: ['M12 7.5v6', 'M12 16.8v.2'], sparks: false },
  info: { color: '#a78bfa', paths: ['M12 11v6', 'M12 7.2v.2'], sparks: false },
}

const SPARKS = Array.from({ length: 8 }, (_, i) => {
  const angle = (i / 8) * Math.PI * 2
  return { dx: `${Math.cos(angle) * 26}px`, dy: `${Math.sin(angle) * 26}px` }
})

const ToastContext = createContext<((kind: ToastKind, message: string) => void) | null>(null)

/**
 * Avisos del sistema, arriba a la derecha: cada alta, cambio o baja aparece con su ícono animado, partículas y una
 * barra con el tiempo restante (se pausa con el mouse encima). Los errores duran más y se anuncian como alerta.
 */
export function ToastProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<ToastItem[]>([])
  const counter = useRef(0)

  const dismiss = useCallback((id: number) => {
    setItems((current) => current.map((t) => (t.id === id ? { ...t, leaving: true } : t)))
    window.setTimeout(() => setItems((current) => current.filter((t) => t.id !== id)), 320)
  }, [])

  const push = useCallback((kind: ToastKind, message: string) => {
    const id = ++counter.current
    setItems((current) => [...current.slice(-(MAX_TOASTS - 1)), { id, action: inferToastAction(kind, message), message, leaving: false }])
  }, [])

  const value = useMemo(() => push, [push])

  return (
    <ToastContext.Provider value={value}>
      {children}
      <div
        aria-live="polite"
        className="pointer-events-none fixed right-3 top-[4.25rem] z-[60] flex w-[min(92vw,24rem)] flex-col gap-3 sm:right-5 lg:top-20"
      >
        {items.map((item) => (
          <ToastCard key={item.id} item={item} onDismiss={dismiss} />
        ))}
      </div>
    </ToastContext.Provider>
  )
}

function ToastCard({ item, onDismiss }: { item: ToastItem; onDismiss: (id: number) => void }) {
  const look = toastLook[item.action]
  const duration = item.action === 'error' ? 7000 : 4500
  const [paused, setPaused] = useState(false)
  const remaining = useRef(duration)
  const startedAt = useRef(0)

  // Temporizador con pausa: al salir el mouse se reanuda con el tiempo que faltaba.
  useEffect(() => {
    if (paused || item.leaving) return
    startedAt.current = Date.now()
    const timer = window.setTimeout(() => onDismiss(item.id), remaining.current)
    return () => {
      window.clearTimeout(timer)
      remaining.current -= Date.now() - startedAt.current
    }
  }, [paused, item.id, item.leaving, onDismiss])

  return (
    <div
      role={item.action === 'error' ? 'alert' : 'status'}
      onMouseEnter={() => setPaused(true)}
      onMouseLeave={() => setPaused(false)}
      className={clsx(
        'pointer-events-auto relative overflow-hidden rounded-2xl bg-brand-950/92 text-white shadow-[0_24px_60px_-18px_rgb(0_0_0/0.65)] ring-1 ring-white/12 backdrop-blur-xl',
        item.leaving ? 'toast-out' : 'toast-in',
        paused && 'toast-paused',
      )}
      style={{ '--toast-color': look.color } as CSSProperties}
    >
      {/* Resplandor y filo de color de la acción. */}
      <div className="absolute inset-y-0 left-0 w-1" style={{ background: look.color, boxShadow: `0 0 18px 2px ${look.color}` }} aria-hidden="true" />
      <div className="absolute -left-10 -top-10 size-32 rounded-full opacity-25 blur-2xl" style={{ background: look.color }} aria-hidden="true" />
      <div className="grid-tech absolute inset-0 opacity-30" aria-hidden="true" />

      <div className="relative flex items-start gap-3 py-3.5 pl-5 pr-3">
        <span className="relative mt-0.5 grid size-10 shrink-0 place-items-center">
          <span className="ring-burst absolute inset-0 rounded-full" style={{ boxShadow: `0 0 0 2px ${look.color}` }} aria-hidden="true" />
          {look.sparks &&
            SPARKS.map((s, i) => (
              <span
                key={i}
                className="spark absolute size-1.5 rounded-full"
                style={{ background: look.color, '--dx': s.dx, '--dy': s.dy } as CSSProperties}
                aria-hidden="true"
              />
            ))}
          <span className="absolute inset-0 animate-pop rounded-full" style={{ background: `color-mix(in oklab, ${look.color} 22%, transparent)` }} aria-hidden="true" />
          <svg viewBox="0 0 24 24" className="relative size-5" fill="none" stroke={look.color} strokeWidth={2.4} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
            {look.paths.map((d) => (
              <path key={d} d={d} className="draw-stroke" />
            ))}
          </svg>
        </span>
        <div className="min-w-0 flex-1">
          <p className="text-[11px] font-bold uppercase tracking-[0.16em]" style={{ color: look.color }}>
            {toastTitles[item.action]}
          </p>
          <p className="mt-0.5 text-sm font-medium leading-snug text-white/90">{item.message}</p>
        </div>
        <button
          type="button"
          onClick={() => onDismiss(item.id)}
          aria-label="Cerrar aviso"
          className="rounded-lg p-1 text-white/50 transition-colors hover:bg-white/10 hover:text-white"
        >
          <X className="size-4" aria-hidden="true" />
        </button>
      </div>
      <div className="relative h-0.5 bg-white/10">
        <div className="toast-progress h-full" style={{ background: look.color, animationDuration: `${duration}ms` }} />
      </div>
    </div>
  )
}

export function useToast(): (kind: ToastKind, message: string) => void {
  const context = useContext(ToastContext)
  if (!context) throw new Error('useToast debe usarse dentro de <ToastProvider>.')
  return context
}

/* ───────────── Confirmación ───────────── */

export function ConfirmDialog({
  open,
  title,
  message,
  confirmLabel,
  danger = false,
  loading = false,
  onConfirm,
  onClose,
}: {
  open: boolean
  title: string
  message: ReactNode
  confirmLabel: string
  danger?: boolean
  loading?: boolean
  onConfirm: () => void
  onClose: () => void
}) {
  return (
    <Modal open={open} title={title} onClose={onClose}>
      <div className="text-sm text-slate-600">{message}</div>
      <div className="mt-6 flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button variant={danger ? 'danger' : 'primary'} loading={loading} onClick={onConfirm}>
          {confirmLabel}
        </Button>
      </div>
    </Modal>
  )
}

/* ───────────── Indicadores ───────────── */

export function Kpi({
  label,
  value,
  hint,
  icon,
  tone = 'brand',
  className,
}: {
  label: string
  value: ReactNode
  hint?: ReactNode
  icon?: ReactNode
  tone?: 'brand' | 'good' | 'warn' | 'bad' | 'violet'
  className?: string
}) {
  const tones = {
    brand: 'bg-brand-50 text-brand-700 ring-brand-600/20',
    good: 'bg-emerald-100 text-emerald-700 ring-emerald-500/25',
    warn: 'bg-amber-100 text-amber-700 ring-amber-500/25',
    bad: 'bg-red-100 text-red-700 ring-red-500/25',
    violet: 'bg-violet-100 text-violet-700 ring-violet-500/25',
  } as const
  return (
    <div
      className={clsx(
        'tech-card group animate-fade-up rounded-card bg-white p-5 shadow-card ring-1 ring-slate-900/5 transition-all duration-300 hover:-translate-y-0.5 hover:shadow-lift',
        className,
      )}
    >
      <div className="flex items-start justify-between gap-3">
        <p className="text-sm font-medium text-slate-500">{label}</p>
        {icon && (
          <span className={clsx('grid size-10 place-items-center rounded-xl ring-1 transition-transform duration-300 group-hover:scale-110 group-hover:rotate-3', tones[tone])}>
            {icon}
          </span>
        )}
      </div>
      <p className="mt-3 text-3xl font-extrabold tracking-tight tabular-nums text-brand-900">{value}</p>
      {hint && <p className="mt-1 text-xs text-slate-500">{hint}</p>}
    </div>
  )
}

/** Opciones en forma de tarjetas seleccionables (grupo de radios accesible). */
export function ChoiceCards<T extends string>({
  legend,
  value,
  options,
  onChange,
}: {
  legend: string
  value: T
  options: { value: T; label: string; hint?: string }[]
  onChange: (value: T) => void
}) {
  const name = useId()
  return (
    <fieldset>
      <legend className="mb-2 block text-sm font-medium text-slate-700">{legend}</legend>
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
        {options.map((option) => (
          <label
            key={option.value}
            className={clsx(
              'cursor-pointer rounded-xl border p-3 transition-all has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-offset-2 has-[:focus-visible]:outline-accent-600',
              value === option.value
                ? 'border-accent-600 bg-accent-50 shadow-sm ring-1 ring-accent-600'
                : 'border-slate-200 bg-white hover:border-slate-300 hover:bg-slate-50',
            )}
          >
            <input
              type="radio"
              name={name}
              value={option.value}
              checked={value === option.value}
              onChange={() => onChange(option.value)}
              className="sr-only"
            />
            <span className="block text-sm font-semibold text-brand-900">{option.label}</span>
            {option.hint && <span className="mt-0.5 block text-xs text-slate-500">{option.hint}</span>}
          </label>
        ))}
      </div>
    </fieldset>
  )
}

export function Skeleton({ className }: { className?: string }) {
  return <div aria-hidden="true" className={clsx('skeleton', className)} />
}

/** Texto de apoyo para campos monetarios (el valor se captura en número). */
export function MoneyField(
  props: InputHTMLAttributes<HTMLInputElement> & { label: string; error?: string | undefined; hint?: string | undefined; currency: string },
) {
  const { currency, ...rest } = props
  return (
    <div className="relative">
      <Field {...rest} type="number" inputMode="decimal" min={0} step="0.01" className="[&_input]:pr-14" />
      <span className="pointer-events-none absolute bottom-0 right-3 flex h-10 items-center text-xs font-semibold text-slate-400">{currency}</span>
    </div>
  )
}
