import clsx from 'clsx'
import { CheckCircle2, Circle, Download, GraduationCap, History, IdCard, ListChecks, Plus, Trash2, Upload, UserRound, UserX } from 'lucide-react'
import { IneSection } from './IneSection'
import { useState, type FormEvent } from 'react'
import { ApiError, downloadFile } from '../api/client'
import {
  contractLabels,
  documentLabels,
  isValidCurp,
  isValidNss,
  movementLabels,
  terminationLabels,
  useAddMovement,
  useAddTask,
  useAddTraining,
  useDeleteDocument,
  useDeleteTraining,
  useEmployeeFile,
  useHrTerminate,
  useSaveProfile,
  useStartChecklist,
  useToggleTask,
  useUploadDocument,
  validityLook,
  type ChecklistKind,
  type ContractType,
  type DocumentType,
  type EmployeeFile,
  type ProfileInput,
  type TerminationReason,
} from '../api/hr'
import { formatDate, toIsoDate } from '../lib/format'
import { Button, Field, Modal, SelectField, Skeleton, useToast } from './ui'

type Section = 'profile' | 'ine' | 'documents' | 'history' | 'checklist' | 'training'

const RFC_PATTERN = /^[A-ZÑ&]{3,4}\d{6}[A-Z\d]{3}$/

/** Expediente digital del empleado (solo administradores de la empresa). */
export function EmployeeFileModal({ employeeId, onClose }: { employeeId: string | null; onClose: () => void }) {
  const file = useEmployeeFile(employeeId)
  const [section, setSection] = useState<Section>('profile')
  const data = file.data

  return (
    <Modal open={employeeId !== null} title={data ? `Expediente de ${data.fullName}` : 'Expediente'} onClose={onClose} wide>
      {!data ? (
        <Skeleton className="h-96 w-full" />
      ) : (
        <div className="space-y-5">
          <div className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-2xl bg-slate-50 p-4 text-sm ring-1 ring-slate-200">
            <span className="font-semibold text-brand-900">{data.employeeNumber}</span>
            <span>{data.jobTitle ?? 'Sin puesto'}</span>
            <span className="text-slate-500">{data.department ?? 'Sin área'}</span>
            <span className="text-slate-500">Ingreso {formatDate(data.hiredOn)}</span>
            <span className="text-slate-500">
              {data.seniorityYears} {data.seniorityYears === 1 ? 'año' : 'años'} de antigüedad
            </span>
            {data.managerName && <span className="text-slate-500">Jefe: {data.managerName}</span>}
            {!data.isActive && <span className="rounded-full bg-red-100 px-2 py-0.5 text-xs font-semibold text-red-700">Baja {data.terminatedOn && formatDate(data.terminatedOn)}</span>}
            <span className="ml-auto text-xs text-slate-500">Expediente {data.profile.completenessPercent} %</span>
          </div>

          <div className="flex flex-wrap gap-2" role="tablist">
            {(
              [
                { id: 'profile', label: 'Datos', icon: UserRound },
                { id: 'ine', label: 'INE', icon: IdCard },
                { id: 'documents', label: `Documentos (${data.documents.length})`, icon: Upload },
                { id: 'history', label: 'Historial', icon: History },
                { id: 'checklist', label: 'Ingreso / salida', icon: ListChecks },
                { id: 'training', label: `Capacitación (${data.trainings.length})`, icon: GraduationCap },
              ] as const
            ).map((s) => (
              <button
                key={s.id}
                type="button"
                role="tab"
                aria-selected={section === s.id}
                onClick={() => setSection(s.id)}
                className={clsx(
                  'inline-flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-sm font-medium',
                  section === s.id ? 'bg-accent-100 text-accent-800' : 'text-slate-600 hover:bg-slate-100',
                )}
              >
                <s.icon className="size-4" aria-hidden="true" />
                {s.label}
              </button>
            ))}
          </div>

          {section === 'profile' && <ProfileForm key={data.employeeId} file={data} />}
          {section === 'ine' && <IneSection file={data} />}
          {section === 'documents' && <Documents file={data} />}
          {section === 'history' && <HistorySection file={data} />}
          {section === 'checklist' && <Checklist file={data} />}
          {section === 'training' && <Trainings file={data} />}
        </div>
      )}
    </Modal>
  )
}

function ErrorText({ message }: { message: string | null }) {
  return message ? (
    <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
      {message}
    </p>
  ) : null
}

function ProfileForm({ file }: { file: EmployeeFile }) {
  const save = useSaveProfile()
  const toast = useToast()
  const [form, setForm] = useState<ProfileInput>(() => {
    const { completenessPercent: _ignored, ...rest } = file.profile
    return rest
  })
  const [error, setError] = useState<string | null>(null)
  const set = (key: keyof ProfileInput) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [key]: e.target.value === '' ? null : e.target.value }))

  const curpError = form.curp && !isValidCurp(form.curp) ? 'CURP no válida (revisa el formato y el dígito verificador).' : undefined
  const rfcError = form.rfc && !RFC_PATTERN.test(form.rfc.trim().toUpperCase()) ? 'RFC no válido.' : undefined
  const nssError = form.nss && !isValidNss(form.nss) ? 'NSS no válido (11 dígitos con verificador).' : undefined

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await save.mutateAsync({ id: file.employeeId, input: form })
      toast('success', 'Expediente actualizado.')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-5" noValidate>
      <fieldset className="grid gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-brand-900">Identificación</legend>
        <Field label="CURP" maxLength={18} value={form.curp ?? ''} onChange={set('curp')} error={curpError} />
        <Field label="RFC" maxLength={13} value={form.rfc ?? ''} onChange={set('rfc')} error={rfcError} />
        <Field label="NSS (IMSS)" maxLength={11} inputMode="numeric" value={form.nss ?? ''} onChange={set('nss')} error={nssError} />
        <Field label="Fecha de nacimiento" type="date" value={form.birthDate ?? ''} onChange={set('birthDate')} />
        <SelectField label="Sexo" value={form.gender ?? ''} onChange={set('gender')}>
          <option value="">—</option>
          <option>Mujer</option>
          <option>Hombre</option>
          <option>Prefiere no decir</option>
        </SelectField>
        <SelectField label="Estado civil" value={form.maritalStatus ?? ''} onChange={set('maritalStatus')}>
          <option value="">—</option>
          <option>Soltero(a)</option>
          <option>Casado(a)</option>
          <option>Unión libre</option>
          <option>Divorciado(a)</option>
          <option>Viudo(a)</option>
        </SelectField>
      </fieldset>
      <fieldset className="grid gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-brand-900">Contacto</legend>
        <Field label="Teléfono" value={form.phone ?? ''} onChange={set('phone')} />
        <Field label="Correo personal" type="email" value={form.personalEmail ?? ''} onChange={set('personalEmail')} />
        <SelectField label="Tipo de sangre" value={form.bloodType ?? ''} onChange={set('bloodType')}>
          <option value="">—</option>
          {['O+', 'O-', 'A+', 'A-', 'B+', 'B-', 'AB+', 'AB-'].map((t) => (
            <option key={t}>{t}</option>
          ))}
        </SelectField>
        <Field label="Domicilio" className="sm:col-span-3" value={form.address ?? ''} onChange={set('address')} />
      </fieldset>
      <fieldset className="grid gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-brand-900">Contacto de emergencia</legend>
        <Field label="Nombre" value={form.emergencyName ?? ''} onChange={set('emergencyName')} />
        <Field label="Teléfono" value={form.emergencyPhone ?? ''} onChange={set('emergencyPhone')} />
        <Field label="Parentesco" value={form.emergencyRelation ?? ''} onChange={set('emergencyRelation')} />
      </fieldset>
      <fieldset className="grid gap-4 sm:grid-cols-3">
        <legend className="mb-2 text-sm font-semibold text-brand-900">Contrato</legend>
        <SelectField label="Tipo de contrato" value={form.contract ?? ''} onChange={set('contract')}>
          <option value="">—</option>
          {(Object.keys(contractLabels) as ContractType[]).map((c) => (
            <option key={c} value={c}>
              {contractLabels[c]}
            </option>
          ))}
        </SelectField>
        <Field
          label="Fin del contrato"
          type="date"
          disabled={form.contract === 'Indefinite'}
          value={form.contract === 'Indefinite' ? '' : (form.contractEndsOn ?? '')}
          onChange={set('contractEndsOn')}
        />
        <Field label="Notas internas de RH" value={form.notes ?? ''} onChange={set('notes')} hint="No las ve el empleado." />
      </fieldset>
      <ErrorText message={error} />
      <div className="flex justify-end">
        <Button type="submit" loading={save.isPending} disabled={Boolean(curpError || rfcError || nssError)}>
          Guardar expediente
        </Button>
      </div>
    </form>
  )
}

function Documents({ file }: { file: EmployeeFile }) {
  const upload = useUploadDocument()
  const remove = useDeleteDocument()
  const toast = useToast()
  const [type, setType] = useState<DocumentType>('Ine')
  const [expiresOn, setExpiresOn] = useState('')
  const [picked, setPicked] = useState<File | null>(null)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!picked) return
    setError(null)
    try {
      await upload.mutateAsync({ id: file.employeeId, file: picked, type, expiresOn: expiresOn || null, notes: null })
      toast('success', `${documentLabels[type]} guardado en el expediente.`)
      setPicked(null)
      setExpiresOn('')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo subir el documento.')
    }
  }

  return (
    <div className="space-y-4">
      <form onSubmit={(event) => void submit(event)} className="grid gap-3 rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200 sm:grid-cols-4" noValidate>
        <SelectField label="Tipo" value={type} onChange={(e) => setType(e.target.value as DocumentType)}>
          {(Object.keys(documentLabels) as DocumentType[]).map((d) => (
            <option key={d} value={d}>
              {documentLabels[d]}
            </option>
          ))}
        </SelectField>
        <Field label="Vence (opcional)" type="date" value={expiresOn} onChange={(e) => setExpiresOn(e.target.value)} />
        <label className="block text-sm font-medium text-slate-700">
          Archivo (PDF o imagen, 5 MB)
          <input
            type="file"
            accept="application/pdf,image/jpeg,image/png,image/webp"
            onChange={(e) => setPicked(e.target.files?.[0] ?? null)}
            className="mt-1 block w-full text-xs file:mr-2 file:rounded-lg file:border-0 file:bg-brand-900 file:px-3 file:py-2 file:text-white"
          />
        </label>
        <div className="flex items-end">
          <Button type="submit" loading={upload.isPending} disabled={!picked} className="w-full">
            <Upload className="size-4" aria-hidden="true" />
            Subir
          </Button>
        </div>
        <div className="sm:col-span-4">
          <ErrorText message={error} />
        </div>
      </form>

      {file.documents.length === 0 ? (
        <p className="text-sm text-slate-500">Aún no hay documentos en el expediente.</p>
      ) : (
        <ul className="divide-y divide-slate-100 rounded-2xl ring-1 ring-slate-200">
          {file.documents.map((d) => (
            <li key={d.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-sm">
              <div className="min-w-0">
                <p className="font-semibold text-slate-800">{documentLabels[d.type]}</p>
                <p className="truncate text-xs text-slate-500">
                  {d.fileName} · {(d.sizeBytes / 1024).toFixed(0)} KB · subido {formatDate(d.uploadedAtUtc.slice(0, 10))}
                  {d.expiresOn && ` · vence ${formatDate(d.expiresOn)}`}
                </p>
              </div>
              <div className="flex items-center gap-2">
                <span className={clsx('rounded-full px-2 py-0.5 text-xs font-semibold', validityLook[d.status].chip)}>{validityLook[d.status].label}</span>
                <Button variant="ghost" className="h-8 px-2" onClick={() => void downloadFile(`/api/hr/documents/${d.id}`, d.fileName)} aria-label={`Descargar ${d.fileName}`}>
                  <Download className="size-4" aria-hidden="true" />
                </Button>
                <Button
                  variant="ghost"
                  className="h-8 px-2 text-red-600"
                  onClick={() =>
                    window.confirm(`¿Eliminar ${documentLabels[d.type]} del expediente?`) &&
                    void remove.mutateAsync(d.id).then(
                      () => toast('success', 'Documento eliminado.'),
                      () => toast('error', 'No se pudo eliminar.'),
                    )
                  }
                  aria-label={`Eliminar ${d.fileName}`}
                >
                  <Trash2 className="size-4" aria-hidden="true" />
                </Button>
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

function HistorySection({ file }: { file: EmployeeFile }) {
  const add = useAddMovement()
  const terminate = useHrTerminate()
  const toast = useToast()
  const [kind, setKind] = useState<'PositionChange' | 'DepartmentChange' | 'Note'>('PositionChange')
  const [value, setValue] = useState('')
  const [comment, setComment] = useState('')
  const [date, setDate] = useState(toIsoDate(new Date()))
  const [terminating, setTerminating] = useState(false)
  const [reason, setReason] = useState<TerminationReason>('Resignation')
  const [rehireable, setRehireable] = useState(true)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await add.mutateAsync({ id: file.employeeId, input: { type: kind, effectiveOn: date, newValue: value.trim() || null, comment: comment.trim() || null } })
      toast('success', 'Movimiento registrado.')
      setValue('')
      setComment('')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo registrar.')
    }
  }

  async function confirmTermination() {
    setError(null)
    try {
      await terminate.mutateAsync({ id: file.employeeId, input: { date, reason, rehireable, comment: comment.trim() || null } })
      toast('success', 'Baja registrada. Se creó la lista de salida.')
      setTerminating(false)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo registrar la baja.')
    }
  }

  return (
    <div className="space-y-4">
      {file.isActive && !terminating && (
        <form onSubmit={(event) => void submit(event)} className="grid gap-3 rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200 sm:grid-cols-4" noValidate>
          <SelectField label="Movimiento" value={kind} onChange={(e) => setKind(e.target.value as typeof kind)}>
            <option value="PositionChange">Cambio de puesto</option>
            <option value="DepartmentChange">Cambio de área</option>
            <option value="Note">Nota</option>
          </SelectField>
          <Field label="Fecha" type="date" value={date} onChange={(e) => setDate(e.target.value)} />
          {kind !== 'Note' && <Field label={kind === 'PositionChange' ? 'Nuevo puesto' : 'Nueva área'} value={value} onChange={(e) => setValue(e.target.value)} />}
          <Field label="Comentario" className={kind === 'Note' ? 'sm:col-span-2' : ''} value={comment} onChange={(e) => setComment(e.target.value)} />
          <div className="flex flex-wrap justify-between gap-2 sm:col-span-4">
            <Button variant="ghost" className="text-red-600" onClick={() => setTerminating(true)}>
              <UserX className="size-4" aria-hidden="true" />
              Registrar baja
            </Button>
            <Button type="submit" loading={add.isPending}>
              <Plus className="size-4" aria-hidden="true" />
              Registrar movimiento
            </Button>
          </div>
        </form>
      )}

      {terminating && (
        <div className="space-y-3 rounded-2xl bg-red-50 p-4 ring-1 ring-red-200">
          <p className="text-sm font-semibold text-red-800">Baja de {file.fullName}</p>
          <div className="grid gap-3 sm:grid-cols-3">
            <Field label="Fecha de baja" type="date" value={date} onChange={(e) => setDate(e.target.value)} />
            <SelectField label="Causa" value={reason} onChange={(e) => setReason(e.target.value as TerminationReason)}>
              {(Object.keys(terminationLabels) as TerminationReason[]).map((r) => (
                <option key={r} value={r}>
                  {terminationLabels[r]}
                </option>
              ))}
            </SelectField>
            <label className="flex items-end gap-2 pb-3 text-sm text-slate-700">
              <input type="checkbox" checked={rehireable} onChange={(e) => setRehireable(e.target.checked)} className="size-4 accent-accent-600" />
              Recontratable
            </label>
            <Field label="Comentario" className="sm:col-span-3" value={comment} onChange={(e) => setComment(e.target.value)} />
          </div>
          <p className="text-xs text-slate-600">Deja de poder entrar y registrar asistencia. Su historial se conserva y se crea la lista de salida (finiquito, baja IMSS, equipo…).</p>
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={() => setTerminating(false)}>
              Cancelar
            </Button>
            <Button variant="danger" loading={terminate.isPending} onClick={() => void confirmTermination()}>
              Confirmar baja
            </Button>
          </div>
        </div>
      )}
      <ErrorText message={error} />

      <ol className="relative space-y-3 border-l-2 border-slate-200 pl-5">
        {file.movements.map((m) => (
          <li key={`${m.id}-${m.effectiveOn}`} className="relative">
            <span className={clsx('absolute -left-[27px] top-1 size-3 rounded-full ring-4 ring-white', m.type === 'Termination' ? 'bg-red-500' : m.type === 'Hire' ? 'bg-emerald-500' : 'bg-accent-500')} />
            <p className="text-sm font-semibold text-slate-800">
              {movementLabels[m.type]} · {formatDate(m.effectiveOn)}
            </p>
            <p className="text-xs text-slate-600">
              {m.fromValue || m.toValue ? `${m.fromValue ?? '—'} → ${m.toValue ?? '—'}` : null}
              {m.reason && `${terminationLabels[m.reason]}${m.rehireable === false ? ' · no recontratable' : ''}`}
              {m.comment && ` · ${m.comment}`}
            </p>
          </li>
        ))}
      </ol>
    </div>
  )
}

function Checklist({ file }: { file: EmployeeFile }) {
  const start = useStartChecklist()
  const toggle = useToggleTask()
  const addTask = useAddTask()
  const toast = useToast()
  const [titles, setTitles] = useState<Record<ChecklistKind, string>>({ Onboarding: '', Offboarding: '' })

  return (
    <div className="grid gap-4 lg:grid-cols-2">
      {(['Onboarding', 'Offboarding'] as ChecklistKind[]).map((kind) => {
        const tasks = file.checklist.filter((t) => t.kind === kind)
        const done = tasks.filter((t) => t.done).length
        return (
          <section key={kind} className="rounded-2xl p-4 ring-1 ring-slate-200">
            <div className="mb-3 flex items-center justify-between">
              <h3 className="text-sm font-semibold text-brand-900">{kind === 'Onboarding' ? 'Ingreso (onboarding)' : 'Salida (offboarding)'}</h3>
              {tasks.length > 0 && (
                <span className="text-xs text-slate-500">
                  {done}/{tasks.length}
                </span>
              )}
            </div>
            {tasks.length === 0 ? (
              <Button
                variant="secondary"
                loading={start.isPending}
                onClick={() => void start.mutateAsync({ id: file.employeeId, kind }).catch(() => toast('error', 'No se pudo crear la lista.'))}
              >
                <ListChecks className="size-4" aria-hidden="true" />
                Crear lista de {kind === 'Onboarding' ? 'ingreso' : 'salida'}
              </Button>
            ) : (
              <ul className="space-y-1">
                {tasks.map((t) => (
                  <li key={t.id}>
                    <button
                      type="button"
                      onClick={() => void toggle.mutateAsync({ id: t.id, done: !t.done })}
                      className="flex w-full items-start gap-2 rounded-lg px-2 py-1.5 text-left text-sm hover:bg-slate-50"
                    >
                      {t.done ? <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-emerald-600" aria-hidden="true" /> : <Circle className="mt-0.5 size-4 shrink-0 text-slate-400" aria-hidden="true" />}
                      <span className={clsx(t.done && 'text-slate-400 line-through')}>{t.title}</span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
            {tasks.length > 0 && (
              <form
                className="mt-3 flex gap-2"
                onSubmit={(event) => {
                  event.preventDefault()
                  const title = titles[kind].trim()
                  if (!title) return
                  void addTask.mutateAsync({ id: file.employeeId, kind, title }).then(() => setTitles((s) => ({ ...s, [kind]: '' })))
                }}
              >
                <input
                  value={titles[kind]}
                  onChange={(e) => setTitles((s) => ({ ...s, [kind]: e.target.value }))}
                  placeholder="Agregar tarea"
                  className="h-9 flex-1 rounded-lg border border-slate-200 px-3 text-sm"
                />
                <Button type="submit" variant="secondary" className="h-9">
                  <Plus className="size-4" aria-hidden="true" />
                </Button>
              </form>
            )}
          </section>
        )
      })}
    </div>
  )
}

function Trainings({ file }: { file: EmployeeFile }) {
  const add = useAddTraining()
  const remove = useDeleteTraining()
  const toast = useToast()
  const [form, setForm] = useState({ course: '', provider: '', area: '', hours: '8', completedOn: toIsoDate(new Date()), expiresOn: '', hasDc3: true })
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await add.mutateAsync({
        id: file.employeeId,
        input: {
          course: form.course.trim(),
          provider: form.provider.trim() || null,
          area: form.area.trim() || null,
          hours: Number(form.hours),
          completedOn: form.completedOn,
          expiresOn: form.expiresOn || null,
          hasDc3: form.hasDc3,
        },
      })
      toast('success', 'Capacitación registrada.')
      setForm((f) => ({ ...f, course: '', provider: '', expiresOn: '' }))
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo registrar.')
    }
  }

  return (
    <div className="space-y-4">
      <form onSubmit={(event) => void submit(event)} className="grid gap-3 rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200 sm:grid-cols-4" noValidate>
        <Field label="Curso" className="sm:col-span-2" value={form.course} onChange={(e) => setForm((f) => ({ ...f, course: e.target.value }))} />
        <Field label="Agente capacitador" value={form.provider} onChange={(e) => setForm((f) => ({ ...f, provider: e.target.value }))} />
        <Field label="Área temática" value={form.area} onChange={(e) => setForm((f) => ({ ...f, area: e.target.value }))} />
        <Field label="Horas" type="number" min={1} max={2000} value={form.hours} onChange={(e) => setForm((f) => ({ ...f, hours: e.target.value }))} />
        <Field label="Fecha" type="date" value={form.completedOn} onChange={(e) => setForm((f) => ({ ...f, completedOn: e.target.value }))} />
        <Field label="Vigencia (opcional)" type="date" value={form.expiresOn} onChange={(e) => setForm((f) => ({ ...f, expiresOn: e.target.value }))} />
        <label className="flex items-end gap-2 pb-3 text-sm text-slate-700">
          <input type="checkbox" checked={form.hasDc3} onChange={(e) => setForm((f) => ({ ...f, hasDc3: e.target.checked }))} className="size-4 accent-accent-600" />
          Tiene constancia DC-3
        </label>
        <div className="flex justify-end sm:col-span-4">
          <Button type="submit" loading={add.isPending} disabled={!form.course.trim()}>
            <Plus className="size-4" aria-hidden="true" />
            Registrar capacitación
          </Button>
        </div>
        <div className="sm:col-span-4">
          <ErrorText message={error} />
        </div>
      </form>
      {file.trainings.length === 0 ? (
        <p className="text-sm text-slate-500">Sin capacitaciones registradas.</p>
      ) : (
        <ul className="divide-y divide-slate-100 rounded-2xl ring-1 ring-slate-200">
          {file.trainings.map((t) => (
            <li key={t.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-sm">
              <div className="min-w-0">
                <p className="font-semibold text-slate-800">{t.course}</p>
                <p className="text-xs text-slate-500">
                  {formatDate(t.completedOn)} · {t.hours} h{t.provider && ` · ${t.provider}`}
                  {t.hasDc3 && ' · DC-3'}
                  {t.expiresOn && ` · vence ${formatDate(t.expiresOn)}`}
                </p>
              </div>
              <div className="flex items-center gap-2">
                <span className={clsx('rounded-full px-2 py-0.5 text-xs font-semibold', validityLook[t.status].chip)}>{validityLook[t.status].label}</span>
                <Button
                  variant="ghost"
                  className="h-8 px-2 text-red-600"
                  onClick={() => window.confirm('¿Eliminar esta capacitación?') && void remove.mutateAsync(t.id)}
                  aria-label={`Eliminar ${t.course}`}
                >
                  <Trash2 className="size-4" aria-hidden="true" />
                </Button>
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
