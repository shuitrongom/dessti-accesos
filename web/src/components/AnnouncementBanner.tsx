import clsx from 'clsx'
import { X } from 'lucide-react'
import { useState } from 'react'
import { useActiveAnnouncements } from '../api/queries'
import { announcementLook } from '../lib/platform'

const STORAGE_KEY = 'dessti:announcements-dismissed'
const MAX_REMEMBERED = 50

function readDismissed(): string[] {
  try {
    const value: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]')
    return Array.isArray(value) ? value.filter((v): v is string => typeof v === 'string') : []
  } catch {
    return []
  }
}

/** Anuncios de Dess-Ti para la empresa. Cada persona puede cerrarlos; se recuerda en este navegador. */
export function AnnouncementBanner({ enabled }: { enabled: boolean }) {
  const announcements = useActiveAnnouncements(enabled)
  const [dismissed, setDismissed] = useState<string[]>(readDismissed)

  const visible = (announcements.data ?? []).filter((a) => !dismissed.includes(a.id))
  if (visible.length === 0) return null

  function dismiss(id: string) {
    const next = [...dismissed, id].slice(-MAX_REMEMBERED)
    setDismissed(next)
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
    } catch {
      // Sin almacenamiento (modo privado): se oculta solo en esta sesión.
    }
  }

  return (
    <div className="mb-5 space-y-2" role="region" aria-label="Anuncios de Dess-Ti">
      {visible.map((a) => {
        const look = announcementLook[a.severity]
        const Icon = look.icon
        return (
          <div
            key={a.id}
            role={a.severity === 'Info' ? 'status' : 'alert'}
            className={clsx('flex animate-fade-up items-start gap-3 rounded-2xl bg-white bg-gradient-to-r to-transparent p-4 shadow-card ring-1', look.banner)}
          >
            <span className={clsx('grid size-9 shrink-0 place-items-center rounded-xl', look.chip)}>
              <Icon className="size-4" aria-hidden="true" />
            </span>
            <div className="min-w-0 flex-1">
              <p className="font-semibold text-slate-800">
                <span className={clsx('mr-2 rounded-full px-2 py-0.5 align-middle text-[10px] font-bold uppercase tracking-wide', look.chip)}>{look.label}</span>
                {a.title}
              </p>
              <p className="mt-1 whitespace-pre-line break-words text-sm text-slate-600">{a.message}</p>
              {a.endsAtUtc && (
                <p className="mt-1 text-xs text-slate-500">Vigente hasta el {new Date(a.endsAtUtc).toLocaleString('es-MX', { dateStyle: 'long', timeStyle: 'short' })}</p>
              )}
            </div>
            <button
              type="button"
              onClick={() => dismiss(a.id)}
              aria-label={`Cerrar anuncio: ${a.title}`}
              className="rounded-lg p-1.5 text-slate-500 transition-colors hover:bg-slate-100 hover:text-slate-800"
            >
              <X className="size-4" aria-hidden="true" />
            </button>
          </div>
        )
      })}
    </div>
  )
}
