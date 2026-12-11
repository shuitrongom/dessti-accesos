import clsx from 'clsx'
import { Activity, Building2, CalendarClock, Copy, LogIn, MapPin, PauseCircle, Pencil, PlayCircle, Plus, Search, Users } from 'lucide-react'
import { useMemo, useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { ApiError } from '../api/client'
import { useCreateCompany, useGroupOverview, useSetCompanyActive, useUpdateCompany } from '../api/queries'
import type { GroupCompany } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Button, Card, ConfirmDialog, EmptyState, ErrorState, Field, Modal, PageHeader, SelectField, Skeleton, useToast } from '../components/ui'
import { commonTimeZones, formatDate } from '../lib/format'

const RFC_PATTERN = /^[A-ZÑ&]{3,4}[0-9]{6}[A-Z0-9]{3}$/
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/

/** Panel del administrador de un grupo: indicadores consolidados y sus empresas (cada una aislada). */
export function GroupPage() {
  const overview = useGroupOverview()
  const { switchCompany } = useAuth()
  const navigate = useNavigate()
  const toast = useToast()
  const [search, setSearch] = useState('')
  const [creating, setCreating] = useState(false)
  const [editing, setEditing] = useState<GroupCompany | null>(null)
  const [toggling, setToggling] = useState<GroupCompany | null>(null)
  const [entering, setEntering] = useState<string | null>(null)
  const setActive = useSetCompanyActive()

  const data = overview.data
  const companies = useMemo(() => {
    const q = search.trim().toLowerCase()
    return (data?.companyList ?? []).filter((c) => !q || c.name.toLowerCase().includes(q) || (c.legalName ?? '').toLowerCase().includes(q) || (c.rfc ?? '').toLowerCase().includes(q))
  }, [data, search])

  async function enter(company: GroupCompany) {
    setEntering(company.id)
    try {
      await switchCompany(company.id)
      navigate('/', { replace: true })
      toast('success', `Ahora trabajas en ${company.name}.`)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo entrar a la empresa.')
    } finally {
      setEntering(null)
    }
  }

  async function confirmToggle() {
    if (!toggling) return
    try {
      await setActive.mutateAsync({ id: toggling.id, active: !toggling.isActive })
      toast('success', toggling.isActive ? `${toggling.name} quedó suspendida.` : `${toggling.name} quedó activa.`)
      setToggling(null)
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo cambiar el estado de la empresa.')
    }
  }

  if (overview.isError) return <ErrorState message="No se pudo cargar el panel del grupo." onRetry={() => void overview.refetch()} />

  const present = (data?.onTimeToday ?? 0) + (data?.lateToday ?? 0)
  const punctuality = present > 0 ? Math.round(((data?.onTimeToday ?? 0) / present) * 100) : null

  return (
    <>
      <PageHeader
        eyebrow="Grupo de empresas"
        title={data?.groupName ?? 'Mi grupo'}
        description="Cada empresa es independiente: tiene su propio logo, colores, razón social, sedes y empleados. Entra a una para administrarla."
        actions={
          <Button onClick={() => setCreating(true)} disabled={data?.maxCompanies != null && data.companies >= data.maxCompanies}>
            <Plus className="size-4" aria-hidden="true" />
            Nueva empresa
          </Button>
        }
      />
      {data?.maxCompanies != null && data.companies >= data.maxCompanies && (
        <p className="mb-5 rounded-2xl bg-amber-50 px-4 py-3 text-sm text-amber-800 ring-1 ring-amber-200">
          Llegaste al límite de {data.maxCompanies} empresas de tu grupo. Contacta a Dess-TI para ampliarlo.
        </p>
      )}

      {data && data.subscriptionEndsOn && data.subscriptionState !== 'Active' && data.subscriptionState !== 'Unlimited' && (
        <p role="alert" className="mb-5 flex items-center gap-2 rounded-2xl bg-red-50 px-4 py-3 text-sm text-red-800 ring-1 ring-red-200">
          <CalendarClock className="size-4" aria-hidden="true" />
          La suscripción del grupo venció el {formatDate(data.subscriptionEndsOn, { day: 'numeric', month: 'long', year: 'numeric' })}. Contacta a Dess-TI para
          renovarla; al vencer la tolerancia ninguna empresa del grupo podrá entrar.
        </p>
      )}

      <div className="mb-6 grid grid-cols-2 gap-3 lg:grid-cols-5">
        {[
          {
            label: data?.maxCompanies != null ? `Empresas (límite ${data.maxCompanies})` : 'Empresas activas',
            value: data ? `${data.activeCompanies}/${data.companies}` : '—',
            tone: 'from-brand-900 to-brand-700',
          },
          { label: 'Empleados activos', value: data?.activeEmployees ?? '—', tone: 'from-indigo-600 to-violet-500' },
          { label: 'Presentes hoy', value: data ? present : '—', tone: 'from-emerald-600 to-teal-500' },
          { label: 'Puntualidad hoy', value: punctuality === null ? '—' : `${punctuality} %`, tone: 'from-sky-600 to-cyan-500' },
          { label: 'Por aprobar', value: data?.pendingIncidences ?? '—', tone: 'from-amber-500 to-orange-500' },
        ].map((item, i) => (
          <div key={item.label} className={clsx('animate-fade-up rounded-2xl bg-gradient-to-br p-4 text-white shadow-lift', item.tone)} style={{ animationDelay: `${i * 60}ms` }}>
            <p className="text-xs text-white/75">{item.label}</p>
            <p className="mt-1 text-2xl font-extrabold tabular-nums">{item.value}</p>
          </div>
        ))}
      </div>

      <div className="mb-4 max-w-md">
        <label className="relative block">
          <span className="sr-only">Buscar empresa</span>
          <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-slate-400" aria-hidden="true" />
          <input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Buscar por nombre, razón social o RFC"
            className="h-11 w-full rounded-xl border border-slate-200 bg-white pl-9 pr-3 text-sm outline-none focus:border-accent-500 focus:ring-2 focus:ring-accent-200"
          />
        </label>
      </div>

      {overview.isPending && (
        <div className="grid gap-4 md:grid-cols-2">
          {Array.from({ length: 4 }).map((_, i) => (
            <Skeleton key={i} className="h-44 w-full" />
          ))}
        </div>
      )}

      {data && data.companyList.length === 0 && (
        <EmptyState
          title="Tu grupo aún no tiene empresas"
          description="Da de alta la primera empresa con su nombre, razón social y RFC. Después entra a ella para configurar sedes, políticas y empleados."
          action={
            <Button onClick={() => setCreating(true)}>
              <Plus className="size-4" aria-hidden="true" />
              Nueva empresa
            </Button>
          }
        />
      )}

      <ul className="grid gap-4 md:grid-cols-2">
        {companies.map((company) => {
          const inToday = company.onTimeToday + company.lateToday
          return (
            <li key={company.id}>
              <Card className={clsx('animate-fade-up p-5', !company.isActive && 'opacity-70')}>
                <div className="flex items-start gap-3">
                  <span
                    className="grid size-11 shrink-0 place-items-center rounded-xl text-sm font-bold text-white"
                    style={{ background: `linear-gradient(135deg, ${company.primaryColor}, ${company.accentColor})` }}
                    aria-hidden="true"
                  >
                    {company.name.slice(0, 2).toUpperCase()}
                  </span>
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <h2 className="truncate text-lg font-bold text-brand-900">{company.name}</h2>
                      {!company.isActive && <span className="rounded-full bg-slate-200 px-2 py-0.5 text-xs font-semibold text-slate-600">Suspendida</span>}
                    </div>
                    <p className="truncate text-sm text-slate-500">
                      {company.legalName ?? 'Sin razón social'}
                      {company.rfc && ` · ${company.rfc}`}
                    </p>
                  </div>
                </div>

                <dl className="mt-4 grid grid-cols-2 gap-2 sm:grid-cols-4">
                  {[
                    { label: 'Empleados', value: company.activeEmployees, icon: Users },
                    { label: 'Sedes', value: company.sites, icon: MapPin },
                    { label: 'Hoy', value: `${inToday} · ${company.lateToday} ret.`, icon: Activity },
                    { label: 'Faltas hoy', value: company.absentToday, icon: CalendarClock },
                  ].map(({ label, value, icon: Icon }) => (
                    <div key={label} className="rounded-xl bg-slate-50 px-3 py-2 ring-1 ring-slate-200/70">
                      <dt className="flex items-center gap-1 text-[11px] text-slate-500">
                        <Icon className="size-3" aria-hidden="true" />
                        {label}
                      </dt>
                      <dd className="truncate text-sm font-bold tabular-nums text-slate-800">{value}</dd>
                    </div>
                  ))}
                </dl>

                <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-slate-100 pt-4">
                  <p className="text-xs text-slate-500">
                    {company.events7Days} registros en 7 días
                    {company.pendingIncidences > 0 && ` · ${company.pendingIncidences} por aprobar`}
                  </p>
                  <div className="flex flex-wrap gap-2">
                    <Button variant="ghost" onClick={() => setEditing(company)} aria-label={`Editar datos de ${company.name}`}>
                      <Pencil className="size-4" aria-hidden="true" />
                      Datos
                    </Button>
                    <Button variant="ghost" onClick={() => setToggling(company)}>
                      {company.isActive ? <PauseCircle className="size-4" aria-hidden="true" /> : <PlayCircle className="size-4" aria-hidden="true" />}
                      {company.isActive ? 'Suspender' : 'Reactivar'}
                    </Button>
                    <Button onClick={() => void enter(company)} loading={entering === company.id} disabled={!company.isActive || entering !== null}>
                      <LogIn className="size-4" aria-hidden="true" />
                      Entrar
                    </Button>
                  </div>
                </div>
              </Card>
            </li>
          )
        })}
      </ul>

      <Modal open={creating} title="Nueva empresa del grupo" onClose={() => setCreating(false)}>
        {creating && (
          <CompanyForm
            existingNames={(data?.companyList ?? []).map((c) => c.name)}
            remaining={data?.maxCompanies != null ? Math.max(0, data.maxCompanies - (data.companies ?? 0)) : null}
            onClose={() => setCreating(false)}
          />
        )}
      </Modal>
      <Modal open={editing !== null} title="Datos de la empresa" onClose={() => setEditing(null)}>
        {editing && (
          <CompanyForm
            key={editing.id}
            company={editing}
            existingNames={(data?.companyList ?? []).filter((c) => c.id !== editing.id).map((c) => c.name)}
            remaining={null}
            onClose={() => setEditing(null)}
          />
        )}
      </Modal>

      <ConfirmDialog
        open={toggling !== null}
        title={toggling?.isActive ? 'Suspender empresa' : 'Reactivar empresa'}
        danger={toggling?.isActive ?? false}
        loading={setActive.isPending}
        confirmLabel={toggling?.isActive ? 'Suspender' : 'Reactivar'}
        onClose={() => setToggling(null)}
        onConfirm={() => void confirmToggle()}
        message={
          <p>
            {toggling?.isActive
              ? `Nadie de ${toggling?.name} podrá iniciar sesión ni registrar asistencia hasta que la reactives. Sus datos se conservan.`
              : `${toggling?.name} volverá a poder usar el sistema.`}
          </p>
        }
      />
    </>
  )
}

function CompanyForm({
  company,
  existingNames,
  remaining,
  onClose,
}: {
  company?: GroupCompany
  /** Nombres de las demás empresas del grupo, para avisar de duplicados antes de enviar. */
  existingNames: string[]
  /** Empresas que aún caben en el plan; null si no hay límite. */
  remaining: number | null
  onClose: () => void
}) {
  const create = useCreateCompany()
  const update = useUpdateCompany()
  const toast = useToast()
  const [name, setName] = useState(company?.name ?? '')
  const [legalName, setLegalName] = useState(company?.legalName ?? '')
  const [rfc, setRfc] = useState(company?.rfc ?? '')
  const [timeZoneId, setTimeZoneId] = useState(company?.timeZoneId ?? 'America/Mexico_City')
  const [adminEmail, setAdminEmail] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [issued, setIssued] = useState<{ email: string; password: string } | null>(null)
  const [withAdmin, setWithAdmin] = useState(true)
  const [touched, setTouched] = useState(false)
  const rfcClean = rfc.trim().toUpperCase()

  if (issued) {
    return (
      <div className="space-y-4">
        <p className="text-sm text-slate-600">
          El administrador <strong>{issued.email}</strong> ya puede entrar con esta contraseña temporal. También se la enviamos por correo; al entrar, el
          sistema le pedirá crear una propia.
        </p>
        <div className="flex flex-wrap items-center gap-2 rounded-2xl bg-emerald-50 p-4 ring-1 ring-emerald-200">
          <code className="rounded-lg bg-white px-3 py-2 font-mono text-base tracking-wider text-slate-900 ring-1 ring-emerald-200">{issued.password}</code>
          <Button
            variant="secondary"
            onClick={() => {
              void navigator.clipboard?.writeText(`Usuario: ${issued.email}\nContraseña temporal: ${issued.password}`)
              toast('success', 'Acceso copiado al portapapeles.')
            }}
          >
            <Copy className="size-4" aria-hidden="true" />
            Copiar acceso
          </Button>
        </div>
        <p className="text-xs text-slate-500">Entrégala por un medio seguro. No se volverá a mostrar; si se pierde, Dess-TI puede asignar otra.</p>
        <div className="flex justify-end">
          <Button onClick={onClose}>Listo</Button>
        </div>
      </div>
    )
  }
  const rfcValid = rfcClean === '' || RFC_PATTERN.test(rfcClean)
  const nameClean = name.trim()
  const nameError = !nameClean
    ? 'Escribe el nombre comercial.'
    : nameClean.length < 2 || nameClean.length > 120
      ? 'El nombre debe tener entre 2 y 120 caracteres.'
      : existingNames.some((n) => n.trim().toLowerCase() === nameClean.toLowerCase())
        ? 'Ya hay una empresa con ese nombre en tu grupo.'
        : null
  const emailClean = adminEmail.trim()
  const emailError = withAdmin && !EMAIL_PATTERN.test(emailClean) ? 'Escribe un correo válido, por ejemplo admin@empresa.com.' : null
  const full = !company && remaining === 0
  const canSubmit = !nameError && rfcValid && !emailError && !full

  async function submit(event: FormEvent) {
    event.preventDefault()
    setTouched(true)
    if (!canSubmit) return
    setError(null)
    try {
      if (company) {
        await update.mutateAsync({ id: company.id, name: name.trim(), legalName: legalName.trim() || null, rfc: rfcClean || null })
        toast('success', 'Datos de la empresa actualizados.')
      } else {
        const created = (await create.mutateAsync({
          name: name.trim(),
          timeZoneId,
          legalName: legalName.trim() || null,
          rfc: rfcClean || null,
          adminEmail: withAdmin ? emailClean.toLowerCase() : null,
        })) as GroupCompany
        if (created.temporaryPassword && created.adminEmail) {
          // Se queda abierto para mostrar la contraseña temporal una sola vez.
          toast('success', `Empresa creada. También enviamos el acceso a ${created.adminEmail}.`)
          setIssued({ email: created.adminEmail, password: created.temporaryPassword })
          return
        }
        toast('success', 'Empresa creada. Entra a ella para configurarla.')
      }
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar la empresa.')
    }
  }

  return (
    <form onSubmit={(event) => void submit(event)} className="space-y-5" noValidate>
      {!company && remaining !== null && (
        <p className={clsx('rounded-xl px-3 py-2 text-xs font-medium ring-1', full ? 'bg-red-50 text-red-700 ring-red-200' : 'bg-slate-50 text-slate-600 ring-slate-200')}>
          {full
            ? 'Tu grupo llegó al límite de empresas contratadas. Pide a Dess-TI ampliarlo para agregar más.'
            : `Puedes agregar ${remaining} ${remaining === 1 ? 'empresa más' : 'empresas más'} con tu plan actual.`}
        </p>
      )}

      <fieldset className="space-y-4">
        <legend className="mb-1 text-sm font-semibold text-brand-900">Datos de la empresa</legend>
        <Field
          label="Nombre comercial"
          required
          maxLength={120}
          value={name}
          onChange={(e) => setName(e.target.value)}
          placeholder="Ej. Transportes del Centro"
          error={touched ? (nameError ?? undefined) : undefined}
          hint="Es el nombre que verán sus empleados en la app y en la web."
        />
        <div className="grid gap-4 sm:grid-cols-2">
          <Field
            label="Razón social (opcional)"
            value={legalName}
            maxLength={200}
            onChange={(e) => setLegalName(e.target.value)}
            placeholder="Ej. Transportes del Centro, S.A. de C.V."
          />
          <Field
            label="RFC (opcional)"
            value={rfc}
            maxLength={13}
            onChange={(e) => setRfc(e.target.value.toUpperCase().replace(/\s/g, ''))}
            placeholder="Ej. TDC010203AB1"
            error={rfcValid ? undefined : 'Formato de RFC no válido: 3 o 4 letras, 6 dígitos de fecha y 3 de homoclave.'}
          />
        </div>
        {!company && (
          <SelectField label="Zona horaria" value={timeZoneId} onChange={(e) => setTimeZoneId(e.target.value)}>
            {commonTimeZones.map((zone) => (
              <option key={zone.id} value={zone.id}>
                {zone.label}
              </option>
            ))}
          </SelectField>
        )}
      </fieldset>

      {!company && (
        <fieldset className="space-y-3">
          <legend className="mb-1 text-sm font-semibold text-brand-900">Administrador de la empresa</legend>
          <label className="flex cursor-pointer items-start gap-3 rounded-xl bg-slate-50 px-3 py-2 ring-1 ring-slate-200">
            <input type="checkbox" checked={withAdmin} onChange={(e) => setWithAdmin(e.target.checked)} className="mt-0.5 size-5 accent-accent-600" />
            <span>
              <span className="block text-sm font-semibold text-slate-800">Crear su administrador ahora</span>
              <span className="block text-xs text-slate-600">
                Se genera una contraseña temporal: te la mostramos al terminar y también le llega por correo. Al entrar, el sistema le pide crear una propia.
                Solo administra esta empresa; tú puedes entrar a ella en cualquier momento.
              </span>
            </span>
          </label>
          {withAdmin && (
            <Field
              label="Correo del administrador"
              type="email"
              required
              autoComplete="off"
              value={adminEmail}
              onChange={(e) => setAdminEmail(e.target.value)}
              placeholder="admin@empresa.com"
              error={touched || emailClean ? (emailError ?? undefined) : undefined}
            />
          )}
        </fieldset>
      )}

      {!company && (
        <p className="flex items-start gap-2 rounded-xl bg-slate-50 p-3 text-xs text-slate-600 ring-1 ring-slate-200">
          <Building2 className="mt-0.5 size-4 shrink-0 text-accent-600" aria-hidden="true" />
          La empresa arranca con los colores del grupo. Su logo, colores, sedes, políticas y empleados se configuran dentro de ella y no se comparten con las
          demás. Se cobra desde hoy como una empresa activa del grupo.
        </p>
      )}
      {error && (
        <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          Cancelar
        </Button>
        <Button type="submit" loading={create.isPending || update.isPending} disabled={full || (touched && !canSubmit)}>
          {company ? 'Guardar' : 'Crear empresa'}
        </Button>
      </div>
    </form>
  )
}
