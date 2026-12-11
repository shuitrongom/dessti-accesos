import { ArrowLeftRight, Network } from 'lucide-react'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { ApiError } from '../api/client'
import { useGroupOverview } from '../api/queries'
import { useAuth } from '../auth/AuthContext'
import { Button, useToast } from './ui'

/**
 * Barra para el administrador de grupo cuando está dentro de una empresa: muestra en cuál trabaja, permite cambiar a
 * otra del grupo y volver a la vista del grupo. Al cambiar se descarta todo lo cacheado (los datos no se mezclan).
 */
export function CompanySwitcherBar() {
  const { user, switchCompany } = useAuth()
  const overview = useGroupOverview()
  const navigate = useNavigate()
  const toast = useToast()
  const [busy, setBusy] = useState(false)

  async function go(tenantId: string | null) {
    setBusy(true)
    try {
      await switchCompany(tenantId)
      navigate(tenantId ? '/' : '/grupo', { replace: true })
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo cambiar de empresa.')
    } finally {
      setBusy(false)
    }
  }

  const companies = (overview.data?.companyList ?? []).filter((c) => c.isActive)

  return (
    <div className="mb-5 flex flex-wrap items-center gap-3 rounded-2xl bg-violet-50 px-4 py-3 ring-1 ring-violet-200">
      <Network className="size-4 shrink-0 text-violet-700" aria-hidden="true" />
      <p className="min-w-0 flex-1 text-sm text-slate-700">
        Trabajas en <strong className="text-slate-900">{user?.tenantName}</strong>
        {overview.data && <span className="text-slate-500"> · grupo {overview.data.groupName}</span>}
      </p>
      <label className="flex items-center gap-2 text-sm">
        <ArrowLeftRight className="size-4 text-violet-700" aria-hidden="true" />
        <span className="sr-only">Cambiar de empresa</span>
        <select
          className="h-9 max-w-56 rounded-lg border border-violet-200 bg-white px-2 text-sm"
          value={user?.tenantId ?? ''}
          disabled={busy || companies.length === 0}
          onChange={(e) => void go(e.target.value)}
        >
          {companies.map((c) => (
            <option key={c.id} value={c.id}>
              {c.name}
            </option>
          ))}
        </select>
      </label>
      <Button variant="secondary" className="h-9" loading={busy} onClick={() => void go(null)}>
        Volver al grupo
      </Button>
    </div>
  )
}
