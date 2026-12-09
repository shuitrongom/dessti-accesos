import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import clsx from 'clsx'
import { BadgeCheck, Flag, ScanFace, ShieldAlert } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError, fetchBlob } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { Skeleton } from './ui'

type Review = 'NotEvaluated' | 'Verified' | 'NeedsReview' | 'Suspicious'

interface SelfieInfo {
  id: string
  takenAtUtc: string
  review: Review
  matchScore: number | null
  livenessPassed: boolean | null
}

const reviewCopy: Record<Review, { label: string; tone: string }> = {
  NotEvaluated: { label: 'Sin revisar', tone: 'bg-slate-100 text-slate-600 ring-slate-200' },
  Verified: { label: 'Verificada', tone: 'bg-emerald-50 text-emerald-700 ring-emerald-200' },
  NeedsReview: { label: 'Por revisar', tone: 'bg-amber-50 text-amber-800 ring-amber-200' },
  Suspicious: { label: 'Sospechosa', tone: 'bg-red-50 text-red-700 ring-red-200' },
}

/** Imagen protegida: se descarga con la sesión y se muestra como objeto temporal (nunca por una URL pública). */
function useProtectedImage(path: string, enabled: boolean) {
  const [url, setUrl] = useState<string | null>(null)
  const [state, setState] = useState<'loading' | 'ready' | 'missing'>('loading')
  useEffect(() => {
    if (!enabled) return
    let revoked = false
    let objectUrl: string | null = null
    setState('loading')
    fetchBlob(path)
      .then((blob) => {
        if (revoked) return
        objectUrl = URL.createObjectURL(blob)
        setUrl(objectUrl)
        setState('ready')
      })
      .catch(() => {
        if (!revoked) setState('missing')
      })
    return () => {
      revoked = true
      if (objectUrl) URL.revokeObjectURL(objectUrl)
    }
  }, [path, enabled])
  return { url, state }
}

function Photo({ title, path, enabled }: { title: string; path: string; enabled: boolean }) {
  const { url, state } = useProtectedImage(path, enabled)
  return (
    <figure className="space-y-1.5">
      <div className="aspect-square overflow-hidden rounded-2xl bg-slate-100 ring-1 ring-slate-200">
        {state === 'loading' && enabled ? (
          <Skeleton className="size-full" />
        ) : url ? (
          <img src={url} alt={title} className="size-full object-cover" />
        ) : (
          <div className="grid size-full place-items-center px-3 text-center text-xs text-slate-500">Sin imagen</div>
        )}
      </div>
      <figcaption className="text-center text-xs font-medium text-slate-600">{title}</figcaption>
    </figure>
  )
}

/** Verificación facial de un movimiento hecho desde la app: selfie del registro junto a la de referencia, con revisión del responsable. */
export function SelfiePanel({ movementId, employeeId }: { movementId: string; employeeId: string }) {
  const { hasRole } = useAuth()
  const client = useQueryClient()
  const canReview = hasRole('Admin') || hasRole('Supervisor')

  const info = useQuery({
    queryKey: ['selfie', movementId],
    queryFn: async () => {
      try {
        return await api<SelfieInfo>(`/api/selfies/movement/${movementId}`)
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) return null
        throw error
      }
    },
  })

  const review = useMutation({
    mutationFn: (value: Review) => api(`/api/selfies/${info.data?.id ?? ''}/review`, { method: 'PUT', body: { review: value } }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['selfie', movementId] }),
  })

  if (info.isLoading) return <Skeleton className="h-48 w-full rounded-2xl" />
  if (!info.data) {
    return (
      <div className="flex items-center gap-3 rounded-2xl bg-slate-50 px-4 py-3 text-sm text-slate-600 ring-1 ring-slate-200">
        <ScanFace className="size-5 shrink-0 text-slate-400" aria-hidden="true" />
        Este registro no tiene selfie (se hizo con una versión anterior de la app).
      </div>
    )
  }

  const current = reviewCopy[info.data.review]
  return (
    <section className="space-y-3 rounded-2xl p-4 ring-1 ring-slate-200" aria-label="Verificación facial">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="flex items-center gap-2 text-sm font-semibold text-brand-900">
          <ScanFace className="size-5 text-accent-600" aria-hidden="true" />
          Verificación facial
        </p>
        <span className={clsx('rounded-full px-2.5 py-0.5 text-xs font-semibold ring-1', current.tone)}>{current.label}</span>
      </div>

      <div className="grid grid-cols-2 gap-3">
        <Photo title="Selfie del registro" path={`/api/selfies/movement/${movementId}/image`} enabled />
        <Photo title="Selfie de referencia" path={`/api/face/enrollments/${employeeId}/image`} enabled />
      </div>

      <ul className="space-y-1 text-xs text-slate-600">
        <li>
          Prueba de vida en el teléfono:{' '}
          <strong>{info.data.livenessPassed === null ? 'no realizada' : info.data.livenessPassed ? 'superada' : 'no superada'}</strong>
        </li>
        <li>
          Comparación automática:{' '}
          <strong>{info.data.matchScore === null ? 'pendiente' : `${Math.round(info.data.matchScore * 100)} % de similitud`}</strong>
        </li>
      </ul>

      {canReview && (
        <div className="flex flex-wrap gap-2 pt-1">
          <button
            type="button"
            disabled={review.isPending}
            onClick={() => review.mutate('Verified')}
            className="inline-flex items-center gap-1.5 rounded-lg bg-emerald-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-emerald-700 disabled:opacity-60"
          >
            <BadgeCheck className="size-4" aria-hidden="true" /> Es la persona
          </button>
          <button
            type="button"
            disabled={review.isPending}
            onClick={() => review.mutate('NeedsReview')}
            className="inline-flex items-center gap-1.5 rounded-lg bg-amber-100 px-3 py-1.5 text-xs font-semibold text-amber-900 hover:bg-amber-200 disabled:opacity-60"
          >
            <Flag className="size-4" aria-hidden="true" /> Revisar después
          </button>
          <button
            type="button"
            disabled={review.isPending}
            onClick={() => review.mutate('Suspicious')}
            className="inline-flex items-center gap-1.5 rounded-lg bg-red-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-red-700 disabled:opacity-60"
          >
            <ShieldAlert className="size-4" aria-hidden="true" /> No coincide
          </button>
        </div>
      )}
      <p className="text-[11px] text-slate-400">La selfie se elimina a los 90 días. Solo la ve personal autorizado de tu empresa.</p>
    </section>
  )
}
