import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { CheckCircle2, Copy, Download, ShieldCheck, ShieldOff } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { api, ApiError } from '../api/client'
import { QrCode } from './QrCode'
import { Button, Field, Modal, Spinner, useToast } from './ui'

const statusKey = ['auth', '2fa'] as const

/**
 * Verificación en dos pasos con app autenticadora (Google Authenticator, Microsoft Authenticator, 1Password…).
 * Recomendada para administradores: protege la cuenta aunque alguien conozca la contraseña.
 */
export function TwoFactorModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const client = useQueryClient()
  const toast = useToast()
  const status = useQuery({ queryKey: statusKey, queryFn: () => api<{ enabled: boolean }>('/api/auth/2fa'), enabled: open })
  const [setup, setSetup] = useState<{ sharedKey: string; authenticatorUri: string } | null>(null)
  const [recovery, setRecovery] = useState<string[] | null>(null)
  const [code, setCode] = useState('')
  const [error, setError] = useState<string | null>(null)

  const begin = useMutation({
    mutationFn: () => api<{ sharedKey: string; authenticatorUri: string }>('/api/auth/2fa/setup', { method: 'POST' }),
    onSuccess: setSetup,
  })
  const enable = useMutation({
    mutationFn: (value: string) => api<{ recoveryCodes: string[] }>('/api/auth/2fa/enable', { method: 'POST', body: { code: value } }),
  })
  const disable = useMutation({
    mutationFn: (value: string) => api<void>('/api/auth/2fa/disable', { method: 'POST', body: { code: value } }),
  })

  function close() {
    setSetup(null)
    setRecovery(null)
    setCode('')
    setError(null)
    onClose()
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      if (status.data?.enabled) {
        await disable.mutateAsync(code.trim())
        toast('success', 'Verificación en dos pasos desactivada.')
        await client.invalidateQueries({ queryKey: statusKey })
        close()
      } else {
        const result = await enable.mutateAsync(code.trim())
        setRecovery(result.recoveryCodes)
        toast('success', 'Verificación en dos pasos activada.')
        await client.invalidateQueries({ queryKey: statusKey })
      }
      setCode('')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo completar.')
    }
  }

  const downloadCodes = () => {
    if (!recovery) return
    const blob = new Blob([`Códigos de recuperación de Dessti Accesos (cada uno sirve una sola vez)\r\n\r\n${recovery.join('\r\n')}\r\n`], { type: 'text/plain' })
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'dessti-codigos-recuperacion.txt'
    link.click()
    setTimeout(() => URL.revokeObjectURL(url), 5000)
  }

  return (
    <Modal open={open} title="Verificación en dos pasos" onClose={close}>
      {status.isPending ? (
        <Spinner />
      ) : recovery ? (
        <div className="space-y-4">
          <p className="flex items-center gap-2 font-semibold text-emerald-700">
            <CheckCircle2 className="size-5" aria-hidden="true" />
            Activada. Cerramos tus otras sesiones.
          </p>
          <p className="text-sm text-slate-600">
            Guarda estos códigos de recuperación en un lugar seguro. Si pierdes tu celular, cada código te deja entrar <strong>una sola vez</strong>. No los
            volveremos a mostrar.
          </p>
          <ol className="grid grid-cols-2 gap-2 rounded-2xl bg-slate-50 p-4 font-mono text-sm">
            {recovery.map((c) => (
              <li key={c}>{c}</li>
            ))}
          </ol>
          <div className="flex justify-end gap-2">
            <Button
              variant="secondary"
              onClick={() =>
                void navigator.clipboard
                  .writeText(recovery.join('\n'))
                  .then(() => toast('success', 'Códigos copiados.'))
                  .catch(() => toast('error', 'No se pudo copiar.'))
              }
            >
              <Copy className="size-4" aria-hidden="true" />
              Copiar
            </Button>
            <Button variant="secondary" onClick={downloadCodes}>
              <Download className="size-4" aria-hidden="true" />
              Descargar
            </Button>
            <Button onClick={close}>Listo</Button>
          </div>
        </div>
      ) : status.data?.enabled ? (
        <form onSubmit={(e) => void submit(e)} className="space-y-4">
          <p className="flex items-center gap-2 font-semibold text-emerald-700">
            <ShieldCheck className="size-5" aria-hidden="true" />
            Tu cuenta está protegida con verificación en dos pasos.
          </p>
          <p className="text-sm text-slate-600">Para desactivarla escribe un código vigente de tu app (o un código de recuperación).</p>
          <Field label="Código" inputMode="numeric" autoComplete="one-time-code" value={code} maxLength={20} onChange={(e) => setCode(e.target.value)} />
          {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={close}>
              Cancelar
            </Button>
            <Button type="submit" variant="danger" loading={disable.isPending} disabled={code.trim().length < 6}>
              <ShieldOff className="size-4" aria-hidden="true" />
              Desactivar
            </Button>
          </div>
        </form>
      ) : !setup ? (
        <div className="space-y-4">
          <p className="text-sm text-slate-600">
            Además de tu contraseña te pediremos un código de 6 dígitos que genera una app en tu celular (Google Authenticator, Microsoft Authenticator u otra
            compatible). Así nadie puede entrar aunque conozca tu contraseña. Recomendado para administradores.
          </p>
          {begin.isError && <p role="alert" className="text-sm text-red-600">{begin.error instanceof ApiError ? begin.error.message : 'No se pudo iniciar.'}</p>}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={close}>
              Ahora no
            </Button>
            <Button loading={begin.isPending} onClick={() => begin.mutate()}>
              <ShieldCheck className="size-4" aria-hidden="true" />
              Configurar
            </Button>
          </div>
        </div>
      ) : (
        <form onSubmit={(e) => void submit(e)} className="space-y-4">
          <ol className="space-y-1 text-sm text-slate-600">
            <li>1. Abre tu app autenticadora y agrega una cuenta escaneando este código.</li>
            <li>2. Escribe el código de 6 dígitos que te muestra para confirmar.</li>
          </ol>
          <QrCode value={setup.authenticatorUri} label="Código QR para la app autenticadora" className="mx-auto size-48 rounded-2xl ring-1 ring-slate-200" />
          <p className="text-center text-xs text-slate-500">
            ¿No puedes escanear? Captura esta clave: <code className="select-all font-mono text-slate-800">{setup.sharedKey}</code>
          </p>
          <Field label="Código de la app" inputMode="numeric" autoComplete="one-time-code" value={code} maxLength={6} onChange={(e) => setCode(e.target.value)} />
          {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={close}>
              Cancelar
            </Button>
            <Button type="submit" loading={enable.isPending} disabled={code.trim().length !== 6}>
              Activar
            </Button>
          </div>
        </form>
      )}
    </Modal>
  )
}
