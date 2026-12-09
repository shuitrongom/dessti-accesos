import clsx from 'clsx'
import { BellRing, CalendarCheck2, Mail, PartyPopper, RotateCcw, ShieldCheck } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router'
import { ApiError } from '../api/client'
import {
  useEmailTexts,
  useHolidays,
  usePolicies,
  useSecuritySettings,
  useUpdateEmailTexts,
  useUpdateSecuritySettings,
  type EmailTexts,
} from '../api/queries'
import type { SecuritySettings } from '../api/types'
import { shortTime, weekdayLabel, weekdays } from '../lib/format'
import { Button, Card, ErrorState, Skeleton, useToast } from './ui'

const MAX = 1000

const emailKinds: { key: keyof EmailTexts; title: string; when: string; standard: string; includes: string }[] = [
  {
    key: 'welcome',
    title: 'Bienvenida',
    when: 'Cuando registras a un empleado, lo das de alta en una carga masiva o le habilitas el acceso.',
    standard: 'Se creó tu cuenta en {empresa} dentro de Dessti Accesos.',
    includes: 'Siempre incluye su correo, la contraseña temporal y el botón para entrar.',
  },
  {
    key: 'passwordIssued',
    title: 'Contraseña restablecida / acceso reactivado',
    when: 'Cuando restableces su contraseña o vuelves a activar su acceso.',
    standard: 'Un administrador de {empresa} restableció tu contraseña. Por seguridad cerramos tus sesiones abiertas.',
    includes: 'Siempre incluye la nueva contraseña temporal y el botón para entrar.',
  },
  {
    key: 'accessSuspended',
    title: 'Acceso dado de baja',
    when: 'Cuando das de baja el acceso de un empleado desde Dispositivos.',
    standard: 'Te informamos que tu acceso para el registro de asistencia en {empresa} fue dado de baja. Si necesitas volver a registrar, comunícate con tu jefe directo.',
    includes: 'No incluye enlaces ni contraseñas.',
  },
]

/** Textos propios de la empresa en los correos que el sistema envía automáticamente. */
export function EmailTextsTab({ companyName }: { companyName: string }) {
  const query = useEmailTexts()
  if (query.isPending) return <Skeleton className="h-96 w-full" />
  if (query.isError || !query.data) return <ErrorState message="No se pudieron cargar los correos." onRetry={() => void query.refetch()} />
  return <EmailTextsEditor key={JSON.stringify(query.data)} initial={query.data} companyName={companyName} />
}

function EmailTextsEditor({ initial, companyName }: { initial: EmailTexts; companyName: string }) {
  const update = useUpdateEmailTexts()
  const toast = useToast()
  const [texts, setTexts] = useState<EmailTexts>(initial)
  const [selected, setSelected] = useState<keyof EmailTexts>('welcome')
  const dirty = JSON.stringify(texts) !== JSON.stringify(initial)
  const tooLong = Object.values(texts).some((t) => (t ?? '').length > MAX)
  const current = emailKinds.find((k) => k.key === selected)!
  const body = texts[selected]?.trim() || current.standard.replace('{empresa}', companyName)

  async function save() {
    try {
      await update.mutateAsync({
        welcome: texts.welcome?.trim() || null,
        passwordIssued: texts.passwordIssued?.trim() || null,
        accessSuspended: texts.accessSuspended?.trim() || null,
      })
      toast('success', 'Correos actualizados. Los próximos envíos ya usan tus textos.')
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudieron guardar los correos.')
    }
  }

  return (
    <div className="grid gap-6 lg:grid-cols-[1fr_1fr]">
      <Card className="space-y-4 p-5">
        <div>
          <h2 className="flex items-center gap-2 text-base font-bold text-brand-900">
            <Mail className="size-5 text-accent-600" aria-hidden="true" />
            Correos automáticos
          </h2>
          <p className="text-sm text-slate-500">Escribe el mensaje con el que tu empresa saluda. Déjalo vacío para usar el texto estándar.</p>
        </div>

        <div role="tablist" aria-label="Correo a editar" className="grid gap-2">
          {emailKinds.map((kind) => (
            <button
              key={kind.key}
              type="button"
              role="tab"
              aria-selected={selected === kind.key}
              onClick={() => setSelected(kind.key)}
              className={clsx(
                'rounded-xl border px-4 py-3 text-left transition-colors',
                selected === kind.key ? 'border-accent-600 bg-accent-50 ring-1 ring-accent-600' : 'border-slate-200 hover:bg-slate-50',
              )}
            >
              <span className="flex items-center justify-between gap-2 text-sm font-semibold text-slate-900">
                {kind.title}
                <span className={clsx('rounded-full px-2 py-0.5 text-[11px] font-semibold', texts[kind.key] ? 'bg-violet-100 text-violet-800' : 'bg-slate-100 text-slate-500')}>
                  {texts[kind.key] ? 'Personalizado' : 'Estándar'}
                </span>
              </span>
              <span className="mt-0.5 block text-xs text-slate-500">{kind.when}</span>
            </button>
          ))}
        </div>

        <div>
          <label htmlFor="email-text" className="mb-1 block text-sm font-medium text-slate-700">
            Mensaje · {current.title}
          </label>
          <textarea
            id="email-text"
            rows={6}
            value={texts[selected] ?? ''}
            placeholder={current.standard.replace('{empresa}', companyName)}
            onChange={(e) => setTexts((t) => ({ ...t, [selected]: e.target.value }))}
            className="block w-full rounded-xl border border-slate-300 bg-white px-3 py-2 text-sm focus:border-accent-600"
          />
          <div className="mt-1 flex items-center justify-between text-xs">
            <span className="text-slate-500">{current.includes} Texto plano: una línea en blanco separa párrafos.</span>
            <span className={clsx('tabular-nums', (texts[selected] ?? '').length > MAX ? 'text-red-600' : 'text-slate-400')}>
              {(texts[selected] ?? '').length}/{MAX}
            </span>
          </div>
        </div>

        <div className="flex flex-wrap justify-end gap-2">
          {texts[selected] && (
            <Button variant="ghost" onClick={() => setTexts((t) => ({ ...t, [selected]: null }))}>
              <RotateCcw className="size-4" aria-hidden="true" />
              Usar texto estándar
            </Button>
          )}
          <Button loading={update.isPending} disabled={!dirty || tooLong} onClick={() => void save()}>
            Guardar correos
          </Button>
        </div>
      </Card>

      <div>
        <p className="mb-2 text-sm font-semibold text-slate-600">Vista previa</p>
        <div className="overflow-hidden rounded-card shadow-lift ring-1 ring-slate-900/10" aria-label="Vista previa del correo">
          <div className="bg-brand-900 px-6 py-5">
            <span className="text-lg font-bold text-white">
              Dessti<span className="text-accent-400">Accesos</span>
            </span>
          </div>
          <div className="space-y-3 bg-white p-6 text-sm text-slate-700">
            <h3 className="text-lg font-bold text-brand-900">{current.title}</h3>
            <p>Hola Ana López,</p>
            {body.split(/\n\s*\n/).map((paragraph, index) => (
              <p key={index} className="whitespace-pre-line">
                {paragraph}
              </p>
            ))}
            {selected !== 'accessSuspended' && (
              <>
                <div className="rounded-lg bg-slate-50 p-3 text-xs">
                  <p>
                    Correo: <strong>ana.lopez@empresa.com</strong>
                  </p>
                  <p>
                    Contraseña temporal: <strong className="font-mono">Kx7#mP2q9Lw!</strong>
                  </p>
                </div>
                <span className="inline-block rounded-lg bg-accent-500 px-5 py-2 font-bold text-brand-950">Entrar</span>
              </>
            )}
          </div>
        </div>
      </div>
    </div>
  )
}

/** Días hábiles: semana laboral de cada política y días festivos del año, en un solo lugar. */
export function WorkdaysTab() {
  const policies = usePolicies()
  const year = new Date().getFullYear()
  const holidays = useHolidays(year)
  const activeHolidays = (holidays.data ?? []).filter((h) => h.isActive)

  return (
    <div className="space-y-6">
      <Card className="p-5">
        <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
          <h2 className="flex items-center gap-2 text-base font-bold text-brand-900">
            <CalendarCheck2 className="size-5 text-accent-600" aria-hidden="true" />
            Días hábiles por política
          </h2>
          <Link to="/politicas" className="text-sm font-semibold text-accent-700 hover:underline">
            Editar políticas
          </Link>
        </div>
        {policies.isPending && <Skeleton className="h-32 w-full" />}
        {policies.data?.length === 0 && <p className="text-sm text-slate-500">Aún no hay políticas. Crea una para definir los días hábiles.</p>}
        {policies.data && policies.data.length > 0 && (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[40rem] text-sm">
              <caption className="sr-only">Días hábiles por política</caption>
              <thead className="text-xs uppercase text-slate-500">
                <tr>
                  <th scope="col" className="py-2 text-left font-semibold">Política</th>
                  {weekdays.map(({ value }) => (
                    <th key={value} scope="col" className="py-2 text-center font-semibold">
                      {weekdayLabel(value).slice(0, 3)}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {policies.data.map((policy) => (
                  <tr key={policy.id}>
                    <th scope="row" className="py-2.5 text-left font-semibold text-slate-800">
                      {policy.name}
                    </th>
                    {weekdays.map(({ value }) => {
                      const day = policy.days.find((d) => d.day === value)
                      const working = day?.isWorkday ?? false
                      return (
                        <td key={value} className="py-2 text-center">
                          <span
                            title={working && day ? `${shortTime(day.start)} – ${shortTime(day.end)}` : 'Inhábil'}
                            className={clsx(
                              'inline-flex min-w-14 justify-center rounded-lg px-2 py-1 text-[11px] font-semibold',
                              working ? 'bg-emerald-100 text-emerald-800' : 'bg-slate-100 text-slate-400',
                            )}
                          >
                            {working && day ? shortTime(day.start) : 'Inhábil'}
                          </span>
                        </td>
                      )
                    })}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <Card className="p-5">
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <h2 className="flex items-center gap-2 text-base font-bold text-brand-900">
            <PartyPopper className="size-5 text-accent-600" aria-hidden="true" />
            Días festivos {year}
          </h2>
          <Link to="/festivos" className="text-sm font-semibold text-accent-700 hover:underline">
            Administrar festivos
          </Link>
        </div>
        {activeHolidays.length === 0 ? (
          <p className="text-sm text-slate-500">No hay festivos activos este año.</p>
        ) : (
          <ul className="flex flex-wrap gap-2">
            {activeHolidays.map((h) => (
              <li key={h.id} className="rounded-full bg-sky-50 px-3 py-1 text-xs font-medium text-sky-800 ring-1 ring-sky-200">
                {new Date(`${h.date}T12:00:00`).toLocaleDateString('es-MX', { day: 'numeric', month: 'short' })} · {h.name}
              </li>
            ))}
          </ul>
        )}
        <p className="mt-3 text-xs text-slate-500">Los festivos no cuentan como falta para nadie, aunque la política marque el día como hábil.</p>
      </Card>
    </div>
  )
}

/* ───────────── Seguridad del registro y avisos automáticos ───────────── */

export function SecurityTab() {
  const settings = useSecuritySettings()
  if (settings.isPending) return <Skeleton className="h-72 w-full rounded-card" />
  if (settings.isError || !settings.data) return <ErrorState message="No se pudo cargar la configuración." onRetry={() => void settings.refetch()} />
  return <SecurityForm key={JSON.stringify(settings.data)} initial={settings.data} />
}

function Toggle({ checked, onChange, title, detail }: { checked: boolean; onChange: (value: boolean) => void; title: string; detail: string }) {
  return (
    <label className="flex cursor-pointer items-start justify-between gap-4 rounded-2xl p-4 ring-1 ring-slate-200 transition-colors hover:bg-slate-50">
      <span>
        <span className="block font-semibold text-brand-900">{title}</span>
        <span className="block text-sm text-slate-500">{detail}</span>
      </span>
      <input type="checkbox" role="switch" checked={checked} onChange={(e) => onChange(e.target.checked)} className="peer sr-only" />
      <span
        aria-hidden="true"
        className={clsx(
          'relative mt-1 h-6 w-11 shrink-0 rounded-full transition-colors peer-focus-visible:outline-2 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-accent-600',
          checked ? 'bg-accent-600' : 'bg-slate-300',
        )}
      >
        <span className={clsx('absolute top-0.5 size-5 rounded-full bg-white shadow transition-all', checked ? 'left-[1.375rem]' : 'left-0.5')} />
      </span>
    </label>
  )
}

function SecurityForm({ initial }: { initial: SecuritySettings }) {
  const update = useUpdateSecuritySettings()
  const toast = useToast()
  const [form, setForm] = useState(initial)
  const dirty = JSON.stringify(form) !== JSON.stringify(initial)

  async function save() {
    try {
      await update.mutateAsync(form)
      toast('success', 'Configuración guardada.')
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo guardar.')
    }
  }

  return (
    <div className="grid gap-6 lg:grid-cols-2">
      <Card className="space-y-4 p-6">
        <h2 className="flex items-center gap-2 font-semibold text-brand-900">
          <ShieldCheck className="size-5 text-accent-600" aria-hidden="true" />
          Antifraude en el registro
        </h2>
        <div>
          <label htmlFor="gps-accuracy" className="block font-semibold text-brand-900">
            Precisión mínima del GPS: ±{form.maxGpsAccuracyMeters} m
          </label>
          <p className="text-sm text-slate-500">
            En zonas estrictas (home office o sedes que lo exigen) se rechaza una ubicación menos precisa. Así una lectura imprecisa no puede «caer» dentro de la geocerca.
          </p>
          <input
            id="gps-accuracy"
            type="range"
            min={20}
            max={1000}
            step={10}
            value={form.maxGpsAccuracyMeters}
            onChange={(e) => setForm({ ...form, maxGpsAccuracyMeters: Number(e.target.value) })}
            className="mt-3 w-full accent-[var(--color-accent-600)]"
          />
          <div className="flex justify-between text-[11px] text-slate-400">
            <span>20 m · muy estricto</span>
            <span>150 m · recomendado</span>
            <span>1 km · flexible</span>
          </div>
        </div>
        <Toggle
          checked={form.requireApprovedDevices}
          onChange={(v) => setForm({ ...form, requireApprovedDevices: v })}
          title="Solo equipos autorizados"
          detail="El primer equipo de cada persona queda vinculado. Un equipo nuevo queda pendiente hasta que lo autorices en Dispositivos; evita que alguien cheque por otro."
        />
      </Card>

      <Card className="space-y-4 p-6">
        <h2 className="flex items-center gap-2 font-semibold text-brand-900">
          <BellRing className="size-5 text-accent-600" aria-hidden="true" />
          Avisos automáticos por correo
        </h2>
        <Toggle
          checked={form.sendCheckInReminders}
          onChange={(v) => setForm({ ...form, sendCheckInReminders: v })}
          title="Recordatorio de entrada"
          detail="Si alguien no ha registrado su entrada 15 minutos después de su tolerancia (y no tiene permiso ni vacaciones), le llega un recordatorio."
        />
        <Toggle
          checked={form.sendWeeklySummary}
          onChange={(v) => setForm({ ...form, sendWeeklySummary: v })}
          title="Resumen semanal para jefes"
          detail="Cada lunes, administradores y supervisores reciben la puntualidad, faltas, tiempo extra, alertas de la LFT y solicitudes por aprobar de la semana anterior."
        />
      </Card>

      <div className="flex justify-end gap-2 lg:col-span-2">
        <Button variant="secondary" disabled={!dirty} onClick={() => setForm(initial)}>
          <RotateCcw className="size-4" aria-hidden="true" />
          Descartar
        </Button>
        <Button loading={update.isPending} disabled={!dirty} onClick={() => void save()}>
          Guardar cambios
        </Button>
      </div>
    </div>
  )
}
