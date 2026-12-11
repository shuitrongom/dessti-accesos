import clsx from 'clsx'
import { CheckCircle2, Download, IdCard, ShieldCheck, ShieldX, XCircle } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError, downloadFile } from '../api/client'
import { ineLook, useEmployeeIne, useReviewIne, useSubmitEmployeeIne, type EmployeeFile } from '../api/hr'
import { formatDate } from '../lib/format'
import { Button, Field, Skeleton, useToast } from './ui'

async function toBase64(file: File): Promise<string> {
  const buffer = new Uint8Array(await file.arrayBuffer())
  let binary = ''
  for (let i = 0; i < buffer.length; i += 0x8000) binary += String.fromCharCode(...buffer.subarray(i, i + 0x8000))
  return btoa(binary)
}

/** INE del empleado: validación automática (sin consultar al INE), revisión de RH y captura desde la web. */
export function IneSection({ file }: { file: EmployeeFile }) {
  const ine = useEmployeeIne(file.employeeId)
  const review = useReviewIne()
  const toast = useToast()
  const [capturing, setCapturing] = useState(false)
  const [note, setNote] = useState('')
  const data = ine.data

  if (ine.isPending) return <Skeleton className="h-40 w-full" />

  return (
    <div className="space-y-4">
      <p className="rounded-xl bg-slate-50 p-3 text-xs text-slate-600">
        El sistema valida el formato y dígito verificador de la CURP, la clave de elector y su coherencia con la CURP, los dígitos verificadores del reverso (zona
        de lectura mecánica), la vigencia, que el nombre coincida y que la credencial no esté en otro empleado. No consulta al padrón del INE: eso requiere un
        convenio con el Instituto. Coteja la credencial física cuando el estado sea «Por revisar».
      </p>

      {!data ? (
        <p className="text-sm text-slate-500">El empleado aún no ha registrado su INE. Puede hacerlo desde la app, o captúrala aquí.</p>
      ) : (
        <div className="space-y-3 rounded-2xl p-4 ring-1 ring-slate-200">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="flex items-center gap-2">
              <IdCard className="size-5 text-accent-600" aria-hidden="true" />
              <span className="font-semibold text-slate-800">{data.fullName ?? file.fullName}</span>
              <span className={clsx('rounded-full px-2 py-0.5 text-xs font-semibold', ineLook[data.status].chip)}>{ineLook[data.status].label}</span>
            </div>
            <span className="text-xs text-slate-500">
              Capturada {formatDate(data.capturedAtUtc.slice(0, 10))} desde {data.source === 'App' ? 'la app' : 'la web'}
            </span>
          </div>
          <dl className="grid gap-2 text-sm sm:grid-cols-4">
            {[
              ['CURP', data.curp],
              ['Clave de elector', data.electorKey],
              ['CIC', data.cic],
              ['Vigencia', data.validUntilYear?.toString()],
            ].map(([k, v]) => (
              <div key={k}>
                <dt className="text-xs text-slate-500">{k}</dt>
                <dd className="font-mono text-xs font-semibold text-slate-800">{v ?? '—'}</dd>
              </div>
            ))}
          </dl>
          <ul className="space-y-1">
            {data.checks.map((c) => (
              <li key={c.code} className="flex items-start gap-2 text-sm">
                {c.passed ? <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-emerald-600" aria-hidden="true" /> : <XCircle className={clsx('mt-0.5 size-4 shrink-0', c.critical ? 'text-red-600' : 'text-amber-500')} aria-hidden="true" />}
                <span className={clsx(!c.passed && 'font-medium')}>
                  {c.label}
                  {c.detail && <span className="block text-xs text-slate-500">{c.detail}</span>}
                </span>
              </li>
            ))}
          </ul>
          <div className="flex flex-wrap gap-2">
            {data.frontDocumentId && (
              <Button variant="ghost" onClick={() => void downloadFile(`/api/hr/documents/${data.frontDocumentId}`, 'ine-frente.jpg')}>
                <Download className="size-4" aria-hidden="true" />
                Frente
              </Button>
            )}
            {data.backDocumentId && (
              <Button variant="ghost" onClick={() => void downloadFile(`/api/hr/documents/${data.backDocumentId}`, 'ine-reverso.jpg')}>
                <Download className="size-4" aria-hidden="true" />
                Reverso
              </Button>
            )}
          </div>
          {data.reviewedAtUtc && (
            <p className="text-xs text-slate-500">
              Revisada por RH el {formatDate(data.reviewedAtUtc.slice(0, 10))}
              {data.reviewNote && `: ${data.reviewNote}`}
            </p>
          )}
          {data.status !== 'Verified' && (
            <div className="flex flex-wrap items-end gap-2 border-t border-slate-100 pt-3">
              <Field label="Nota de revisión" className="min-w-64 flex-1" value={note} onChange={(e) => setNote(e.target.value)} placeholder="Ej. Cotejada contra la credencial física" />
              <Button
                variant="secondary"
                loading={review.isPending}
                onClick={() => void review.mutateAsync({ id: data.id, approve: true, note: note.trim() || null }).then(() => toast('success', 'INE marcada como verificada.'))}
              >
                <ShieldCheck className="size-4" aria-hidden="true" />
                Aprobar
              </Button>
              <Button
                variant="danger"
                loading={review.isPending}
                disabled={!note.trim()}
                onClick={() => void review.mutateAsync({ id: data.id, approve: false, note: note.trim() }).then(() => toast('success', 'INE rechazada.'))}
              >
                <ShieldX className="size-4" aria-hidden="true" />
                Rechazar
              </Button>
            </div>
          )}
        </div>
      )}

      {capturing ? (
        <IneCaptureForm employeeId={file.employeeId} defaultName={file.fullName} onClose={() => setCapturing(false)} />
      ) : (
        <Button variant="secondary" onClick={() => setCapturing(true)}>
          <IdCard className="size-4" aria-hidden="true" />
          {data ? 'Capturar una INE nueva' : 'Capturar INE'}
        </Button>
      )}
    </div>
  )
}

function IneCaptureForm({ employeeId, defaultName, onClose }: { employeeId: string; defaultName: string; onClose: () => void }) {
  const submit = useSubmitEmployeeIne()
  const toast = useToast()
  const [front, setFront] = useState<File | null>(null)
  const [back, setBack] = useState<File | null>(null)
  const [form, setForm] = useState({ fullName: defaultName, curp: '', electorKey: '', cic: '', validUntilYear: '', mrz1: '', mrz2: '', mrz3: '' })
  const [consent, setConsent] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const set = (k: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [k]: e.target.value }))

  async function send(event: FormEvent) {
    event.preventDefault()
    if (!front || !back) return
    setError(null)
    try {
      const result = await submit.mutateAsync({
        id: employeeId,
        input: {
          frontBase64: await toBase64(front),
          backBase64: await toBase64(back),
          fullName: form.fullName.trim() || null,
          curp: form.curp.trim() || null,
          electorKey: form.electorKey.trim() || null,
          cic: form.cic.trim() || null,
          citizenId: null,
          validUntilYear: form.validUntilYear ? Number(form.validUntilYear) : null,
          mrzLine1: form.mrz1.trim() || null,
          mrzLine2: form.mrz2.trim() || null,
          mrzLine3: form.mrz3.trim() || null,
          consent,
        },
      })
      toast(result.status === 'Verified' ? 'success' : 'error', `INE guardada: ${ineLook[result.status].label.toLowerCase()}.`)
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar la INE.')
    }
  }

  return (
    <form onSubmit={(event) => void send(event)} className="space-y-3 rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200" noValidate>
      <div className="grid gap-3 sm:grid-cols-2">
        {(
          [
            ['Frente (JPG)', setFront],
            ['Reverso (JPG)', setBack],
          ] as const
        ).map(([label, setter]) => (
          <label key={label} className="block text-sm font-medium text-slate-700">
            {label}
            <input
              type="file"
              accept="image/jpeg"
              onChange={(e) => setter(e.target.files?.[0] ?? null)}
              className="mt-1 block w-full text-xs file:mr-2 file:rounded-lg file:border-0 file:bg-brand-900 file:px-3 file:py-2 file:text-white"
            />
          </label>
        ))}
        <Field label="Nombre como aparece" value={form.fullName} onChange={set('fullName')} />
        <Field label="CURP" maxLength={18} value={form.curp} onChange={set('curp')} />
        <Field label="Clave de elector" maxLength={18} value={form.electorKey} onChange={set('electorKey')} />
        <Field label="CIC (9 dígitos del reverso)" maxLength={9} value={form.cic} onChange={set('cic')} />
        <Field label="Vigencia (año)" type="number" min={2000} max={2100} value={form.validUntilYear} onChange={set('validUntilYear')} />
      </div>
      <details className="text-sm">
        <summary className="cursor-pointer text-slate-600">Renglones del reverso (opcional, para validar los dígitos verificadores)</summary>
        <div className="mt-2 grid gap-2">
          <Field label="Renglón 1 (IDMEX…)" value={form.mrz1} onChange={set('mrz1')} className="font-mono" />
          <Field label="Renglón 2" value={form.mrz2} onChange={set('mrz2')} className="font-mono" />
          <Field label="Renglón 3 (apellidos y nombres)" value={form.mrz3} onChange={set('mrz3')} className="font-mono" />
        </div>
      </details>
      <label className="flex items-start gap-2 text-sm text-slate-700">
        <input type="checkbox" checked={consent} onChange={(e) => setConsent(e.target.checked)} className="mt-0.5 size-4 accent-accent-600" />
        El empleado otorgó su consentimiento para tratar su credencial conforme al aviso de privacidad.
      </label>
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={submit.isPending} disabled={!front || !back || !consent}>
          Validar y guardar
        </Button>
      </div>
    </form>
  )
}
