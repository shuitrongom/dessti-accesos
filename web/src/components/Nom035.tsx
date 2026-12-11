import clsx from 'clsx'
import { ClipboardCheck, Lock, Plus, ShieldAlert, XCircle } from 'lucide-react'
import { useMemo, useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import {
  guideLabels,
  levelLook,
  useCloseSurvey,
  useCreateSurvey,
  useSubmitSurvey,
  useSurveyForm,
  useSurveyResults,
  useSurveys,
  type Nom035Guide,
} from '../api/hr'
import { formatDate, toIsoDate } from '../lib/format'
import { Button, Card, EmptyState, Field, Modal, SelectField, Skeleton, useToast } from './ui'

/** Pestaña de RH para administrar los cuestionarios de la NOM-035 y ver sus resultados agregados. */
export function Nom035Admin({ activeEmployees }: { activeEmployees: number }) {
  const surveys = useSurveys()
  const close = useCloseSurvey()
  const toast = useToast()
  const [creating, setCreating] = useState(false)
  const [resultsFor, setResultsFor] = useState<string | null>(null)
  const recommended: Nom035Guide = activeEmployees > 50 ? 'III' : 'II'

  return (
    <div className="space-y-4">
      <Card className="flex flex-wrap items-center justify-between gap-3 p-5">
        <div className="max-w-2xl text-sm text-slate-600">
          <p className="font-semibold text-brand-900">NOM-035-STPS-2018 · Factores de riesgo psicosocial</p>
          <p className="mt-1">
            Con {activeEmployees} trabajadores te corresponde la <strong>{guideLabels[recommended]}</strong>, además de la Guía I para todos. Los cuestionarios son los
            oficiales del DOF (23/10/2018) y se califican con sus tablas. El personal los responde de forma confidencial desde su espacio; aquí solo ves resultados
            agregados, salvo la Guía I, que identifica a quién canalizar a atención clínica (numeral 5.5).
          </p>
        </div>
        <Button onClick={() => setCreating(true)}>
          <Plus className="size-4" aria-hidden="true" />
          Aplicar cuestionario
        </Button>
      </Card>

      {surveys.isPending && <Skeleton className="h-40 w-full" />}
      {surveys.data?.length === 0 && <EmptyState title="Sin cuestionarios" description="Aplica la Guía I y la guía que te corresponde para cumplir con la identificación de factores de riesgo." />}

      <ul className="grid gap-3 md:grid-cols-2">
        {surveys.data?.map((s) => {
          const percent = s.audience > 0 ? Math.round((s.responses / s.audience) * 100) : 0
          return (
            <li key={s.id}>
              <Card className="p-5">
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <p className="text-xs font-semibold uppercase tracking-wide text-accent-700">Guía {s.guide}</p>
                    <h3 className="font-bold text-brand-900">{s.title}</h3>
                    <p className="text-xs text-slate-500">
                      Desde {formatDate(s.startsOn)}
                      {s.endsOn && ` hasta ${formatDate(s.endsOn)}`} · {s.status === 'Open' ? 'abierto' : 'cerrado'}
                    </p>
                  </div>
                  <span className={clsx('rounded-full px-2 py-0.5 text-xs font-semibold', s.status === 'Open' ? 'bg-emerald-100 text-emerald-700' : 'bg-slate-100 text-slate-600')}>
                    {s.status === 'Open' ? 'Abierto' : 'Cerrado'}
                  </span>
                </div>
                <div className="mt-3">
                  <div className="flex justify-between text-xs text-slate-500">
                    <span>Respondieron</span>
                    <span className="tabular-nums">
                      {s.responses} de {s.audience} ({percent} %)
                    </span>
                  </div>
                  <div className="mt-1 h-2 overflow-hidden rounded-full bg-slate-100">
                    <div className="h-full rounded-full bg-gradient-to-r from-accent-400 to-violet-glow" style={{ width: `${percent}%` }} />
                  </div>
                </div>
                <div className="mt-4 flex flex-wrap justify-end gap-2">
                  {s.status === 'Open' && (
                    <Button
                      variant="ghost"
                      onClick={() =>
                        window.confirm('¿Cerrar el cuestionario? Ya nadie podrá responderlo.') &&
                        void close.mutateAsync(s.id).then(
                          () => toast('success', 'Cuestionario cerrado.'),
                          () => toast('error', 'No se pudo cerrar.'),
                        )
                      }
                    >
                      <XCircle className="size-4" aria-hidden="true" />
                      Cerrar
                    </Button>
                  )}
                  <Button variant="secondary" onClick={() => setResultsFor(s.id)}>
                    <ClipboardCheck className="size-4" aria-hidden="true" />
                    Resultados
                  </Button>
                </div>
              </Card>
            </li>
          )
        })}
      </ul>

      <Modal open={creating} title="Aplicar cuestionario NOM-035" onClose={() => setCreating(false)}>
        {creating && <CreateSurveyForm recommended={recommended} onClose={() => setCreating(false)} />}
      </Modal>
      <Modal open={resultsFor !== null} title="Resultados NOM-035" onClose={() => setResultsFor(null)} wide>
        {resultsFor && <SurveyResultsView id={resultsFor} />}
      </Modal>
    </div>
  )
}

function CreateSurveyForm({ recommended, onClose }: { recommended: Nom035Guide; onClose: () => void }) {
  const create = useCreateSurvey()
  const toast = useToast()
  const [guide, setGuide] = useState<Nom035Guide>(recommended)
  const [title, setTitle] = useState('')
  const [startsOn, setStartsOn] = useState(toIsoDate(new Date()))
  const [endsOn, setEndsOn] = useState('')
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await create.mutateAsync({ guide, title: title.trim() || null, startsOn, endsOn: endsOn || null })
      toast('success', 'Cuestionario publicado. El personal recibió el aviso en la app.')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo publicar.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
      <SelectField label="Guía de referencia" value={guide} onChange={(e) => setGuide(e.target.value as Nom035Guide)}>
        {(['I', 'II', 'III'] as Nom035Guide[]).map((g) => (
          <option key={g} value={g}>
            {guideLabels[g]}
            {g === recommended ? ' (recomendada)' : ''}
          </option>
        ))}
      </SelectField>
      <Field label="Nombre (opcional)" value={title} onChange={(e) => setTitle(e.target.value)} placeholder={`NOM-035 Guía ${guide} ${new Date().getFullYear()}`} />
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Inicia" type="date" value={startsOn} onChange={(e) => setStartsOn(e.target.value)} />
        <Field label="Cierra (opcional)" type="date" value={endsOn} onChange={(e) => setEndsOn(e.target.value)} />
      </div>
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={create.isPending}>
          Publicar
        </Button>
      </div>
    </form>
  )
}

function SurveyResultsView({ id }: { id: string }) {
  const results = useSurveyResults(id)
  const data = results.data
  if (!data) return <Skeleton className="h-80 w-full" />
  const total = data.distribution.reduce((sum, d) => sum + d.count, 0)

  return (
    <div className="space-y-5">
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200">
          <p className="text-xs text-slate-500">Participación</p>
          <p className="text-2xl font-extrabold text-brand-900">{data.participationPercent} %</p>
          <p className="text-xs text-slate-500">
            {data.survey.responses} de {data.survey.audience}
            {data.survey.guide === 'III' && ` · muestra mínima ${data.recommendedSample}`}
          </p>
        </div>
        {data.survey.guide !== 'I' && (
          <>
            <div className="rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200">
              <p className="text-xs text-slate-500">Calificación promedio</p>
              <p className="text-2xl font-extrabold text-brand-900">{data.averageFinalScore}</p>
            </div>
            <div className="rounded-2xl bg-slate-50 p-4 ring-1 ring-slate-200">
              <p className="text-xs text-slate-500">Nivel de riesgo</p>
              <span className={clsx('mt-1 inline-block rounded-full px-3 py-1 text-sm font-bold', levelLook[data.averageLevel].chip)}>{levelLook[data.averageLevel].label}</span>
            </div>
          </>
        )}
      </div>

      <p className="flex items-start gap-2 rounded-xl bg-accent-50 p-3 text-sm text-slate-700">
        <ShieldAlert className="mt-0.5 size-4 shrink-0 text-accent-700" aria-hidden="true" />
        {data.actionRequired}
      </p>

      {data.survey.guide === 'I' ? (
        <Card className="p-5">
          <h3 className="mb-2 text-sm font-semibold text-brand-900">Personas a canalizar ({data.clinicalReferrals.length})</h3>
          {data.clinicalReferrals.length === 0 ? (
            <p className="text-sm text-slate-500">Nadie por ahora.</p>
          ) : (
            <ul className="divide-y divide-slate-100 text-sm">
              {data.clinicalReferrals.map((p) => (
                <li key={p.employeeId} className="flex justify-between py-2">
                  <span className="font-medium text-slate-800">{p.fullName}</span>
                  <span className="text-xs text-slate-500">
                    {p.department ?? ''} · respondió {formatDate(p.date)}
                  </span>
                </li>
              ))}
            </ul>
          )}
          <p className="mt-3 flex items-center gap-1.5 text-xs text-slate-500">
            <Lock className="size-3" aria-hidden="true" />
            Información sensible: compártela solo con quien dará la atención.
          </p>
        </Card>
      ) : (
        <>
          <div>
            <h3 className="mb-2 text-sm font-semibold text-brand-900">Distribución por nivel</h3>
            <div className="flex h-4 overflow-hidden rounded-full bg-slate-100">
              {data.distribution
                .filter((d) => d.count > 0)
                .map((d) => (
                  <div key={d.level} className={levelLook[d.level].bar} style={{ width: `${(d.count / Math.max(1, total)) * 100}%` }} title={`${levelLook[d.level].label}: ${d.count}`} />
                ))}
            </div>
            <div className="mt-2 flex flex-wrap gap-3 text-xs text-slate-600">
              {data.distribution.map((d) => (
                <span key={d.level} className="flex items-center gap-1">
                  <span className={clsx('size-2.5 rounded-full', levelLook[d.level].bar)} />
                  {levelLook[d.level].label}: {d.count}
                </span>
              ))}
            </div>
          </div>
          <div className="grid gap-4 lg:grid-cols-2">
            <GroupTable title="Categorías" rows={data.categories} />
            <GroupTable title="Dominios" rows={data.domains} />
          </div>
        </>
      )}
    </div>
  )
}

function GroupTable({ title, rows }: { title: string; rows: { name: string; averageScore: number; level: keyof typeof levelLook }[] }) {
  return (
    <Card className="p-5">
      <h3 className="mb-2 text-sm font-semibold text-brand-900">{title}</h3>
      <ul className="divide-y divide-slate-100 text-sm">
        {rows.map((r) => (
          <li key={r.name} className="flex items-center justify-between gap-3 py-2">
            <span className="text-slate-700">{r.name}</span>
            <span className="flex items-center gap-2">
              <span className="tabular-nums text-xs text-slate-500">{r.averageScore}</span>
              <span className={clsx('rounded-full px-2 py-0.5 text-xs font-semibold', levelLook[r.level].chip)}>{levelLook[r.level].label}</span>
            </span>
          </li>
        ))}
      </ul>
    </Card>
  )
}

/** Cuestionario para que el empleado lo responda (confidencial). */
export function SurveyAnswerForm({ id, onDone }: { id: string; onDone: () => void }) {
  const form = useSurveyForm(id)
  const submit = useSubmitSurvey()
  const toast = useToast()
  const [yesNo, setYesNo] = useState<Record<number, boolean>>({})
  const [options, setOptions] = useState<Record<number, number>>({})
  const [servesCustomers, setServesCustomers] = useState<boolean | null>(null)
  const [isSupervisor, setIsSupervisor] = useState<boolean | null>(null)
  const [error, setError] = useState<string | null>(null)
  const data = form.data

  const visibleItems = useMemo(() => {
    if (!data) return []
    if (data.guide === 'I') {
      const anyEvent = [1, 2, 3, 4, 5, 6].some((n) => yesNo[n])
      return data.items.filter((i) => i.number <= 6 || anyEvent)
    }
    return data.items.filter((i) => (i.condition === 'Customers' ? servesCustomers === true : i.condition === 'Supervisor' ? isSupervisor === true : true))
  }, [data, yesNo, servesCustomers, isSupervisor])

  if (!data) return <Skeleton className="h-96 w-full" />

  const isGuideI = data.guide === 'I'
  const answered = visibleItems.filter((i) => (isGuideI ? yesNo[i.number] !== undefined : options[i.number] !== undefined)).length
  const complete = answered === visibleItems.length && (isGuideI || (servesCustomers !== null && isSupervisor !== null))
  const sections = visibleItems.reduce<Record<string, typeof visibleItems>>((acc, item) => {
    ;(acc[item.section] ??= []).push(item)
    return acc
  }, {})

  async function send() {
    if (!data) return
    setError(null)
    try {
      await submit.mutateAsync({
        id,
        input: isGuideI
          ? { yesNo: visibleItems.map((i) => yesNo[i.number] ?? false), options: null, servesCustomers: false, isSupervisor: false }
          : { yesNo: null, options, servesCustomers: servesCustomers ?? false, isSupervisor: isSupervisor ?? false },
      })
      toast('success', 'Gracias. Tus respuestas son confidenciales.')
      onDone()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo enviar.')
    }
  }

  return (
    <div className="space-y-5">
      <p className="flex items-start gap-2 rounded-xl bg-slate-50 p-3 text-sm text-slate-600">
        <Lock className="mt-0.5 size-4 shrink-0 text-accent-600" aria-hidden="true" />
        No hay respuestas correctas o incorrectas. Considera las condiciones de los dos últimos meses y contesta con sinceridad. Tus respuestas se usan solo para
        mejorar el ambiente de trabajo y se analizan de forma agregada.
      </p>

      {Object.entries(sections).map(([section, items]) => (
        <fieldset key={section} className="space-y-2">
          <legend className="mb-1 text-sm font-semibold text-brand-900">{section}</legend>
          {items.map((item) => (
            <div key={item.number} className="rounded-xl p-3 ring-1 ring-slate-200">
              <p className="text-sm text-slate-800">
                <span className="mr-1 font-semibold text-slate-500">{item.number}.</span>
                {item.text}
              </p>
              <div className="mt-2 flex flex-wrap gap-1.5" role="radiogroup" aria-label={`Pregunta ${item.number}`}>
                {data.scale.map((label, index) => {
                  const selected = isGuideI ? yesNo[item.number] === (index === 0) : options[item.number] === index
                  return (
                    <button
                      key={label}
                      type="button"
                      role="radio"
                      aria-checked={selected}
                      onClick={() =>
                        isGuideI ? setYesNo((s) => ({ ...s, [item.number]: index === 0 })) : setOptions((s) => ({ ...s, [item.number]: index }))
                      }
                      className={clsx(
                        'rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors',
                        selected ? 'bg-brand-900 text-white' : 'bg-slate-100 text-slate-600 hover:bg-slate-200',
                      )}
                    >
                      {label}
                    </button>
                  )
                })}
              </div>
            </div>
          ))}
        </fieldset>
      ))}

      {!isGuideI && (
        <div className="grid gap-3 sm:grid-cols-2">
          <YesNoQuestion label="En mi trabajo debo brindar servicio a clientes o usuarios" value={servesCustomers} onChange={setServesCustomers} />
          <YesNoQuestion label="Soy jefe de otros trabajadores" value={isSupervisor} onChange={setIsSupervisor} />
        </div>
      )}

      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex items-center justify-between gap-3">
        <span className="text-xs text-slate-500">
          {answered} de {visibleItems.length} respondidas
        </span>
        <Button loading={submit.isPending} disabled={!complete} onClick={() => void send()}>
          Enviar respuestas
        </Button>
      </div>
    </div>
  )
}

function YesNoQuestion({ label, value, onChange }: { label: string; value: boolean | null; onChange: (v: boolean) => void }) {
  return (
    <div className="rounded-xl p-3 ring-1 ring-slate-200">
      <p className="text-sm text-slate-800">{label}</p>
      <div className="mt-2 flex gap-1.5">
        {[true, false].map((v) => (
          <button
            key={String(v)}
            type="button"
            onClick={() => onChange(v)}
            className={clsx('rounded-lg px-3 py-1.5 text-xs font-semibold', value === v ? 'bg-brand-900 text-white' : 'bg-slate-100 text-slate-600 hover:bg-slate-200')}
          >
            {v ? 'Sí' : 'No'}
          </button>
        ))}
      </div>
    </div>
  )
}
