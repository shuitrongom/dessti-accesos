import clsx from 'clsx'
import { CheckCircle2, ClipboardList, Download, FileText, GraduationCap, Megaphone } from 'lucide-react'
import { useState } from 'react'
import { downloadFile } from '../api/client'
import { contractLabels, documentLabels, guideLabels, useAcknowledge, useCommunications, useMyFile, useSurveys, validityLook } from '../api/hr'
import { useAuth } from '../auth/AuthContext'
import { SurveyAnswerForm } from '../components/Nom035'
import { Button, Card, EmptyState, Modal, PageHeader, Skeleton, useToast } from '../components/ui'
import { formatDate } from '../lib/format'

/** Espacio del empleado: comunicados de RH, cuestionarios pendientes y su propio expediente. */
export function MySpacePage() {
  const { user } = useAuth()
  const isEmployee = Boolean(user?.employeeId)
  const communications = useCommunications()
  const surveys = useSurveys(isEmployee)
  const file = useMyFile(isEmployee)
  const ack = useAcknowledge()
  const toast = useToast()
  const [answering, setAnswering] = useState<string | null>(null)

  const pendingSurveys = (surveys.data ?? []).filter((s) => !s.answeredByMe)
  const unread = (communications.data ?? []).filter((c) => !c.readByMe && !c.archived)

  return (
    <>
      <PageHeader eyebrow="Recursos Humanos" title="Mi espacio" description="Comunicados de la empresa, cuestionarios pendientes y tu expediente." />

      <div className="grid gap-4 lg:grid-cols-3">
        <div className="space-y-4 lg:col-span-2">
          {pendingSurveys.length > 0 && (
            <Card className="p-5">
              <h2 className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
                <ClipboardList className="size-4 text-accent-600" aria-hidden="true" />
                Cuestionarios por responder
              </h2>
              <ul className="space-y-2">
                {pendingSurveys.map((s) => (
                  <li key={s.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl bg-amber-50 p-3 ring-1 ring-amber-200">
                    <div>
                      <p className="font-semibold text-slate-800">{s.title}</p>
                      <p className="text-xs text-slate-500">{guideLabels[s.guide]}</p>
                    </div>
                    <Button onClick={() => setAnswering(s.id)}>Responder</Button>
                  </li>
                ))}
              </ul>
            </Card>
          )}

          <Card className="p-5">
            <h2 className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
              <Megaphone className="size-4 text-accent-600" aria-hidden="true" />
              Comunicados {unread.length > 0 && <span className="rounded-full bg-accent-100 px-2 py-0.5 text-xs text-accent-800">{unread.length} nuevos</span>}
            </h2>
            {communications.isPending && <Skeleton className="h-32 w-full" />}
            {communications.data?.length === 0 && <p className="text-sm text-slate-500">Sin comunicados.</p>}
            <ul className="space-y-3">
              {communications.data?.map((c) => (
                <li key={c.id} className={clsx('rounded-xl p-4 ring-1', c.readByMe ? 'ring-slate-200' : 'bg-accent-50/50 ring-accent-200')}>
                  <p className="font-semibold text-slate-800">{c.title}</p>
                  <p className="text-xs text-slate-500">{formatDate(c.publishedAtUtc.slice(0, 10), { day: 'numeric', month: 'long', year: 'numeric' })}</p>
                  <p className="mt-2 whitespace-pre-line text-sm text-slate-700">{c.body}</p>
                  {isEmployee &&
                    (c.readByMe ? (
                      <p className="mt-2 flex items-center gap-1 text-xs font-medium text-emerald-700">
                        <CheckCircle2 className="size-3.5" aria-hidden="true" />
                        Leído
                      </p>
                    ) : (
                      <Button
                        variant="secondary"
                        className="mt-3 h-9"
                        loading={ack.isPending}
                        onClick={() => void ack.mutateAsync(c.id).then(() => toast('success', 'Gracias por confirmar.'))}
                      >
                        {c.requiresAcknowledgement ? 'Confirmo que lo leí' : 'Marcar como leído'}
                      </Button>
                    ))}
                </li>
              ))}
            </ul>
          </Card>
        </div>

        <div className="space-y-4">
          {!isEmployee ? (
            <EmptyState title="Sin expediente" description="Tu cuenta no está ligada a un empleado." />
          ) : !file.data ? (
            <Skeleton className="h-64 w-full" />
          ) : (
            <>
              <Card className="p-5 text-sm">
                <h2 className="mb-3 text-sm font-semibold text-brand-900">Mis datos</h2>
                <dl className="space-y-1.5">
                  {[
                    ['Número', file.data.employeeNumber],
                    ['Puesto', file.data.jobTitle ?? '—'],
                    ['Área', file.data.department ?? '—'],
                    ['Ingreso', formatDate(file.data.hiredOn)],
                    ['Antigüedad', `${file.data.seniorityYears} ${file.data.seniorityYears === 1 ? 'año' : 'años'}`],
                    ['Contrato', file.data.profile.contract ? contractLabels[file.data.profile.contract] : '—'],
                    ['CURP', file.data.profile.curp ?? '—'],
                    ['NSS', file.data.profile.nss ?? '—'],
                  ].map(([k, v]) => (
                    <div key={k} className="flex justify-between gap-3">
                      <dt className="text-slate-500">{k}</dt>
                      <dd className="text-right font-medium text-slate-800">{v}</dd>
                    </div>
                  ))}
                </dl>
                <p className="mt-3 text-xs text-slate-500">¿Algo está mal? Pide a Recursos Humanos que lo corrija.</p>
              </Card>
              <Card className="p-5">
                <h2 className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
                  <FileText className="size-4 text-accent-600" aria-hidden="true" />
                  Mis documentos
                </h2>
                {file.data.documents.length === 0 ? (
                  <p className="text-sm text-slate-500">Sin documentos.</p>
                ) : (
                  <ul className="space-y-2 text-sm">
                    {file.data.documents.map((d) => (
                      <li key={d.id} className="flex items-center justify-between gap-2">
                        <span className="min-w-0 truncate">{documentLabels[d.type]}</span>
                        <span className="flex items-center gap-1">
                          <span className={clsx('rounded-full px-2 py-0.5 text-[11px] font-semibold', validityLook[d.status].chip)}>{validityLook[d.status].label}</span>
                          <Button variant="ghost" className="h-8 px-2" onClick={() => void downloadFile(`/api/hr/documents/${d.id}`, d.fileName)} aria-label={`Descargar ${d.fileName}`}>
                            <Download className="size-4" aria-hidden="true" />
                          </Button>
                        </span>
                      </li>
                    ))}
                  </ul>
                )}
              </Card>
              <Card className="p-5">
                <h2 className="mb-3 flex items-center gap-2 text-sm font-semibold text-brand-900">
                  <GraduationCap className="size-4 text-accent-600" aria-hidden="true" />
                  Mis capacitaciones
                </h2>
                {file.data.trainings.length === 0 ? (
                  <p className="text-sm text-slate-500">Sin capacitaciones registradas.</p>
                ) : (
                  <ul className="space-y-2 text-sm">
                    {file.data.trainings.map((t) => (
                      <li key={t.id}>
                        <p className="font-medium text-slate-800">{t.course}</p>
                        <p className="text-xs text-slate-500">
                          {formatDate(t.completedOn)} · {t.hours} h{t.hasDc3 && ' · DC-3'}
                        </p>
                      </li>
                    ))}
                  </ul>
                )}
              </Card>
            </>
          )}
        </div>
      </div>

      <Modal open={answering !== null} title="Cuestionario NOM-035" onClose={() => setAnswering(null)} wide>
        {answering && <SurveyAnswerForm id={answering} onDone={() => setAnswering(null)} />}
      </Modal>
    </>
  )
}
