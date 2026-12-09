import clsx from 'clsx'
import { Archive, Building2, Clock, Globe2, Megaphone, Send } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useAnnouncements, useArchiveAnnouncement, useCreateAnnouncement, useTenants } from '../api/queries'
import type { Announcement, AnnouncementSeverity } from '../api/types'
import { TechHero } from '../components/TechHero'
import { Button, Card, ConfirmDialog, EmptyState, ErrorState, Field, SectionTitle, SelectField, Skeleton, useToast } from '../components/ui'
import { formatRelative } from '../lib/format'
import { announcementLook } from '../lib/platform'

const severities = Object.keys(announcementLook) as AnnouncementSeverity[]

/** "2026-11-09T18:30" (hora local del navegador) → ISO UTC; vacío → null. */
function localToUtc(value: string): string | null {
  if (!value) return null
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? null : date.toISOString()
}

function windowText(a: Announcement): string {
  const fmt = (iso: string) => new Date(iso).toLocaleString('es-MX', { dateStyle: 'medium', timeStyle: 'short' })
  return a.endsAtUtc ? `${fmt(a.startsAtUtc)} → ${fmt(a.endsAtUtc)}` : `Desde ${fmt(a.startsAtUtc)}, sin fecha de fin`
}

function status(a: Announcement): { label: string; chip: string } {
  if (a.archivedAtUtc) return { label: 'Archivado', chip: 'bg-slate-100 text-slate-600' }
  if (a.isVisible) return { label: 'Visible ahora', chip: 'bg-emerald-100 text-emerald-700' }
  if (new Date(a.startsAtUtc) > new Date()) return { label: 'Programado', chip: 'bg-sky-100 text-sky-700' }
  return { label: 'Terminado', chip: 'bg-slate-100 text-slate-600' }
}

export function PlatformAnnouncementsPage() {
  const announcements = useAnnouncements()
  const tenants = useTenants()
  const create = useCreateAnnouncement()
  const archive = useArchiveAnnouncement()
  const toast = useToast()

  const [title, setTitle] = useState('')
  const [message, setMessage] = useState('')
  const [severity, setSeverity] = useState<AnnouncementSeverity>('Info')
  const [tenantId, setTenantId] = useState('')
  const [startsAt, setStartsAt] = useState('')
  const [endsAt, setEndsAt] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [archiving, setArchiving] = useState<Announcement | null>(null)

  const look = announcementLook[severity]
  const PreviewIcon = look.icon

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await create.mutateAsync({
        title: title.trim(),
        message: message.trim(),
        severity,
        tenantId: tenantId || null,
        startsAtUtc: localToUtc(startsAt),
        endsAtUtc: localToUtc(endsAt),
      })
      toast('success', 'Anuncio publicado.')
      setTitle('')
      setMessage('')
      setStartsAt('')
      setEndsAt('')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo publicar el anuncio.')
    }
  }

  async function confirmArchive() {
    if (!archiving) return
    try {
      await archive.mutateAsync(archiving.id)
      toast('success', 'Anuncio archivado: ya no se muestra.')
      setArchiving(null)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo archivar.')
    }
  }

  return (
    <div className="space-y-6">
      <TechHero globe={false}>
        <p className="inline-flex items-center gap-2 rounded-full border border-accent-400/30 bg-accent-400/10 px-3 py-1 text-[11px] font-semibold uppercase tracking-[0.2em] text-accent-400">
          <Megaphone className="size-3.5" aria-hidden="true" />
          Anuncios
        </p>
        <h1 className="mt-3 text-2xl font-extrabold tracking-tight sm:text-3xl">Habla con todas tus empresas</h1>
        <p className="mt-2 max-w-xl text-sm text-white/70">
          Mantenimientos, novedades o avisos importantes. Aparecen arriba de la pantalla de cada usuario durante el periodo que elijas.
        </p>
      </TechHero>

      <div className="grid gap-6 lg:grid-cols-[1.2fr_1fr]">
        <Card className="p-5">
          <SectionTitle icon={Send} title="Nuevo anuncio" />
          <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
            <Field label="Título" required maxLength={120} value={title} onChange={(e) => setTitle(e.target.value)} placeholder="Ej. Mantenimiento programado" />
            <div>
              <label htmlFor="announcement-message" className="mb-1 block text-sm font-medium text-slate-700">
                Mensaje
              </label>
              <textarea
                id="announcement-message"
                rows={4}
                maxLength={1000}
                required
                value={message}
                onChange={(e) => setMessage(e.target.value)}
                className="block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-accent-500 focus:outline-none focus:ring-4 focus:ring-accent-500/15"
                placeholder="Ej. El sábado de 2:00 a 4:00 a. m. el sistema no estará disponible."
              />
              <p className="mt-1 text-right text-xs tabular-nums text-slate-500">{message.length}/1000</p>
            </div>
            <div className="grid gap-4 sm:grid-cols-2">
              <SelectField label="Tipo" value={severity} onChange={(e) => setSeverity(e.target.value as AnnouncementSeverity)}>
                {severities.map((s) => (
                  <option key={s} value={s}>
                    {announcementLook[s].label}
                  </option>
                ))}
              </SelectField>
              <SelectField label="Para" value={tenantId} onChange={(e) => setTenantId(e.target.value)}>
                <option value="">Todas las empresas</option>
                {tenants.data?.map((t) => (
                  <option key={t.id} value={t.id}>
                    {t.name}
                  </option>
                ))}
              </SelectField>
              <Field label="Desde (opcional)" type="datetime-local" value={startsAt} onChange={(e) => setStartsAt(e.target.value)} hint="Vacío: se publica ya." />
              <Field label="Hasta (opcional)" type="datetime-local" value={endsAt} onChange={(e) => setEndsAt(e.target.value)} hint="Vacío: hasta que lo archives." />
            </div>
            {error && (
              <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
                {error}
              </p>
            )}
            <div className="flex justify-end">
              <Button type="submit" loading={create.isPending} disabled={!title.trim() || !message.trim()}>
                <Send className="size-4" aria-hidden="true" />
                Publicar
              </Button>
            </div>
          </form>
        </Card>

        <Card className="p-5">
          <SectionTitle icon={Megaphone} title="Así lo verán" subtitle="Vista previa del aviso en la parte superior." />
          <div className={clsx('flex items-start gap-3 rounded-2xl bg-gradient-to-r to-transparent p-4 ring-1', look.banner)}>
            <span className={clsx('grid size-9 shrink-0 place-items-center rounded-xl', look.chip)}>
              <PreviewIcon className="size-4" aria-hidden="true" />
            </span>
            <div className="min-w-0">
              <p className="font-semibold text-slate-800">{title.trim() || 'Título del anuncio'}</p>
              <p className="mt-0.5 whitespace-pre-line break-words text-sm text-slate-600">{message.trim() || 'El mensaje aparecerá aquí.'}</p>
            </div>
          </div>
          <p className="mt-4 text-xs text-slate-500">Cada persona puede cerrarlo; si lo editas publicando uno nuevo, vuelve a aparecer.</p>
        </Card>
      </div>

      <Card className="p-5">
        <SectionTitle icon={Clock} title="Publicados" />
        {announcements.isPending && <Skeleton className="h-32 w-full" />}
        {announcements.isError && <ErrorState message="No se pudieron cargar los anuncios." onRetry={() => void announcements.refetch()} />}
        {announcements.data && announcements.data.length === 0 && <EmptyState title="Sin anuncios" description="Publica el primero con el formulario de arriba." />}
        <ul className="space-y-3">
          {announcements.data?.map((a, i) => {
            const item = announcementLook[a.severity]
            const Icon = item.icon
            const st = status(a)
            return (
              <li
                key={a.id}
                className={clsx('flex animate-fade-up flex-wrap items-start gap-3 rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200/70', a.archivedAtUtc && 'opacity-70')}
                style={{ animationDelay: `${Math.min(i, 10) * 40}ms` }}
              >
                <span className={clsx('grid size-9 shrink-0 place-items-center rounded-xl', item.chip)}>
                  <Icon className="size-4" aria-hidden="true" />
                </span>
                <div className="min-w-0 flex-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <p className="font-semibold text-slate-800">{a.title}</p>
                    <span className={clsx('rounded-full px-2 py-0.5 text-[11px] font-semibold', st.chip)}>{st.label}</span>
                  </div>
                  <p className="mt-0.5 whitespace-pre-line break-words text-sm text-slate-600">{a.message}</p>
                  <p className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs text-slate-500">
                    <span className="inline-flex items-center gap-1">
                      {a.tenantId ? <Building2 className="size-3.5" aria-hidden="true" /> : <Globe2 className="size-3.5" aria-hidden="true" />}
                      {a.tenantName ?? 'Todas las empresas'}
                    </span>
                    <span>{windowText(a)}</span>
                    <span>Creado {formatRelative(a.createdAtUtc)}</span>
                  </p>
                </div>
                {!a.archivedAtUtc && (
                  <Button variant="ghost" onClick={() => setArchiving(a)}>
                    <Archive className="size-4" aria-hidden="true" />
                    Archivar
                  </Button>
                )}
              </li>
            )
          })}
        </ul>
      </Card>

      <ConfirmDialog
        open={archiving !== null}
        title="Archivar anuncio"
        message={<p>«{archiving?.title}» dejará de mostrarse a todos. Queda en esta lista como archivado.</p>}
        confirmLabel="Archivar"
        loading={archive.isPending}
        onClose={() => setArchiving(null)}
        onConfirm={() => void confirmArchive()}
      />
    </div>
  )
}
