import clsx from 'clsx'
import { Check, ShieldCheck } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { passwordRules as rules } from '../lib/password'
import { Button, Field, Modal, useToast } from './ui'

/**
 * Cambio de contraseña. Con `forced` se usa en el primer acceso con contraseña temporal:
 * no se puede cerrar hasta completarlo.
 */
export function ChangePasswordModal({ open, forced = false, onClose }: { open: boolean; forced?: boolean; onClose: () => void }) {
  return (
    <Modal open={open} title={forced ? 'Crea tu contraseña' : 'Cambiar contraseña'} onClose={onClose} dismissible={!forced}>
      {open && <ChangePasswordForm forced={forced} onClose={onClose} />}
    </Modal>
  )
}

function ChangePasswordForm({ forced, onClose }: { forced: boolean; onClose: () => void }) {
  const { changePassword } = useAuth()
  const toast = useToast()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  const strong = rules.every((rule) => rule.test(next))
  const matches = next !== '' && next === confirm
  const different = next !== current

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setSaving(true)
    try {
      await changePassword(current, next)
      toast('success', 'Contraseña actualizada.')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo cambiar la contraseña.')
    } finally {
      setSaving(false)
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
      {forced && (
        <p className="flex items-start gap-2 rounded-xl bg-accent-50 px-4 py-3 text-sm text-accent-800">
          <ShieldCheck className="mt-0.5 size-5 shrink-0" aria-hidden="true" />
          Entraste con una contraseña temporal. Por seguridad, crea una propia para continuar.
        </p>
      )}
      <Field
        label={forced ? 'Contraseña temporal' : 'Contraseña actual'}
        type="password"
        autoComplete="current-password"
        required
        value={current}
        onChange={(e) => setCurrent(e.target.value)}
      />
      <Field label="Nueva contraseña" type="password" autoComplete="new-password" required value={next} onChange={(e) => setNext(e.target.value)} />

      <ul className="grid grid-cols-2 gap-x-4 gap-y-1 text-xs" aria-label="Requisitos de la contraseña">
        {rules.map((rule) => {
          const ok = rule.test(next)
          return (
            <li key={rule.label} className={clsx('flex items-center gap-1.5', ok ? 'text-emerald-700' : 'text-slate-500')}>
              <Check className={clsx('size-3.5', ok ? 'opacity-100' : 'opacity-30')} aria-hidden="true" />
              {rule.label}
              <span className="sr-only">{ok ? ': cumple' : ': falta'}</span>
            </li>
          )
        })}
      </ul>

      <Field
        label="Confirma la nueva contraseña"
        type="password"
        autoComplete="new-password"
        required
        value={confirm}
        onChange={(e) => setConfirm(e.target.value)}
        error={confirm !== '' && !matches ? 'Las contraseñas no coinciden.' : undefined}
      />
      {next !== '' && current !== '' && !different && <p className="text-xs text-red-600">La nueva contraseña debe ser distinta a la actual.</p>}

      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}

      <div className="flex justify-end gap-2">
        {!forced && (
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
        )}
        <Button type="submit" loading={saving} disabled={!current || !strong || !matches || !different}>
          Guardar contraseña
        </Button>
      </div>
    </form>
  )
}
