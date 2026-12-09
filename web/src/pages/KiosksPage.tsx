import clsx from 'clsx'
import { Copy, Link2, MonitorSmartphone, Plus, Power, QrCode as QrIcon, RefreshCw } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useCreateKiosk, useKiosks, usePairKiosk, useSetKioskActive, useSites } from '../api/queries'
import { QrCode } from '../components/QrCode'
import { Button, Card, EmptyState, ErrorState, Field, Modal, PageHeader, SelectField, Skeleton, useToast } from '../components/ui'

export function KiosksPage() {
  const kiosks = useKiosks()
  const sites = useSites()
  const create = useCreateKiosk()
  const pair = usePairKiosk()
  const setActive = useSetKioskActive()
  const toast = useToast()
  const [creating, setCreating] = useState(false)
  const [name, setName] = useState('')
  const [siteId, setSiteId] = useState('')
  const [pairing, setPairing] = useState<{ name: string; url: string } | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    try {
      const result = await create.mutateAsync({ name: name.trim(), workSiteId: siteId || null })
      setCreating(false)
      setName('')
      setPairing({ name: result.kiosk.name, url: result.pairingUrl })
      toast('success', `Kiosco «${result.kiosk.name}» creado.`)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo crear el kiosco.')
    }
  }

  async function repair(id: string, kioskName: string) {
    try {
      const result = await pair.mutateAsync(id)
      setPairing({ name: kioskName, url: result.pairingUrl })
      toast('success', 'Enlace de vinculación actualizado.')
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo generar el enlace.')
    }
  }

  return (
    <>
      <PageHeader
        title="Kioscos"
        description="Una tableta en recepción muestra un código QR que cambia cada 20 segundos. El empleado lo escanea con su celular: prueba que está ahí, sin depender del GPS."
        actions={
          <Button onClick={() => setCreating(true)}>
            <Plus className="size-4" aria-hidden="true" />
            Nuevo kiosco
          </Button>
        }
      />

      <div className="mb-6 grid gap-4 md:grid-cols-3">
        {[
          ['1. Crea el kiosco', 'Ponle nombre y, si quieres, la sede donde estará.'],
          ['2. Vincula la tableta', 'Abre el enlace de vinculación en la tableta; queda lista para siempre.'],
          ['3. Escanean y listo', 'Cada persona escanea el QR con la cámara de su celular y registra con su sesión.'],
        ].map(([title, text]) => (
          <Card key={title} className="p-4">
            <p className="font-semibold text-brand-900">{title}</p>
            <p className="text-sm text-slate-500">{text}</p>
          </Card>
        ))}
      </div>

      <Card className="overflow-hidden">
        {kiosks.isPending && <Skeleton className="m-5 h-32" />}
        {kiosks.isError && <ErrorState message="No se pudieron cargar los kioscos." onRetry={() => void kiosks.refetch()} />}
        {kiosks.data && kiosks.data.length === 0 && (
          <EmptyState title="Aún no hay kioscos" description="Crea el primero para registrar con código QR en recepción." />
        )}
        {kiosks.data && kiosks.data.length > 0 && (
          <ul className="divide-y divide-slate-100">
            {kiosks.data.map((kiosk) => {
              const online = kiosk.lastSeenUtc !== null && Date.now() - new Date(kiosk.lastSeenUtc).getTime() < 3 * 60_000
              return (
                <li key={kiosk.id} className="flex flex-wrap items-center gap-4 px-5 py-4">
                  <span className={clsx('grid size-11 place-items-center rounded-2xl', kiosk.isActive ? 'bg-accent-100 text-accent-700' : 'bg-slate-100 text-slate-400')}>
                    <MonitorSmartphone className="size-5" aria-hidden="true" />
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="font-semibold text-brand-900">
                      {kiosk.name}
                      {!kiosk.isActive && <span className="ml-2 rounded-full bg-slate-100 px-2 py-0.5 text-[11px] text-slate-600">Desactivado</span>}
                    </p>
                    <p className="flex items-center gap-2 text-xs text-slate-500">
                      <span className={clsx('size-2 rounded-full', online ? 'bg-emerald-500' : 'bg-slate-300')} aria-hidden="true" />
                      {online ? 'En línea' : kiosk.lastSeenUtc ? `Última conexión ${new Date(kiosk.lastSeenUtc).toLocaleString('es-MX', { dateStyle: 'medium', timeStyle: 'short' })}` : 'Sin vincular'}
                      {kiosk.siteName && ` · ${kiosk.siteName}`}
                    </p>
                  </div>
                  <div className="flex gap-2">
                    <Button variant="secondary" loading={pair.isPending && pair.variables === kiosk.id} onClick={() => void repair(kiosk.id, kiosk.name)}>
                      <RefreshCw className="size-4" aria-hidden="true" />
                      Nuevo enlace
                    </Button>
                    <Button
                      variant="ghost"
                      onClick={() =>
                        void setActive
                          .mutateAsync({ id: kiosk.id, active: !kiosk.isActive })
                          .then(() => toast('success', kiosk.isActive ? `Kiosco «${kiosk.name}» desactivado.` : `Kiosco «${kiosk.name}» activado.`))
                          .catch((err: unknown) => toast('error', err instanceof ApiError ? err.message : 'No se pudo cambiar el estado.'))
                      }
                    >
                      <Power className="size-4" aria-hidden="true" />
                      {kiosk.isActive ? 'Desactivar' : 'Activar'}
                    </Button>
                  </div>
                </li>
              )
            })}
          </ul>
        )}
      </Card>

      <Modal open={creating} title="Nuevo kiosco" onClose={() => setCreating(false)}>
        <form onSubmit={(e) => void submit(e)} className="space-y-4">
          <Field label="Nombre" required maxLength={100} value={name} placeholder="Por ejemplo: Recepción planta norte" onChange={(e) => setName(e.target.value)} />
          <SelectField label="Sede (opcional)" value={siteId} onChange={(e) => setSiteId(e.target.value)}>
            <option value="">Sin sede</option>
            {sites.data?.filter((s) => s.isActive).map((s) => (
              <option key={s.id} value={s.id}>
                {s.name}
              </option>
            ))}
          </SelectField>
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={() => setCreating(false)}>
              Cancelar
            </Button>
            <Button type="submit" loading={create.isPending} disabled={name.trim() === ''}>
              Crear kiosco
            </Button>
          </div>
        </form>
      </Modal>

      <Modal open={pairing !== null} title={`Vincular «${pairing?.name ?? ''}»`} onClose={() => setPairing(null)}>
        {pairing && (
          <div className="space-y-4 text-center">
            <p className="text-sm text-slate-600">
              Escanea este código con la tableta o abre el enlace en su navegador. <strong>Se muestra una sola vez</strong>; si lo pierdes, genera uno nuevo
              (el anterior deja de funcionar).
            </p>
            <QrCode value={pairing.url} label="Código para vincular la tableta" className="mx-auto size-56 rounded-2xl ring-1 ring-slate-200" />
            <div className="flex items-center gap-2 rounded-xl bg-slate-50 px-3 py-2 text-left">
              <Link2 className="size-4 shrink-0 text-slate-400" aria-hidden="true" />
              <code className="min-w-0 flex-1 truncate text-xs">{pairing.url}</code>
              <Button
                variant="ghost"
                className="h-8 px-2 text-xs"
                onClick={() =>
                  void navigator.clipboard
                    .writeText(pairing.url)
                    .then(() => toast('success', 'Enlace copiado.'))
                    .catch(() => toast('error', 'No se pudo copiar.'))
                }
              >
                <Copy className="size-4" aria-hidden="true" />
                Copiar
              </Button>
            </div>
            <p className="flex items-center justify-center gap-1.5 text-xs text-slate-500">
              <QrIcon className="size-4" aria-hidden="true" />
              En la tableta, deja la pantalla encendida y en pantalla completa.
            </p>
          </div>
        )}
      </Modal>
    </>
  )
}
