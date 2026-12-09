import clsx from 'clsx'
import { CalendarCheck2, Check, ImagePlus, LayoutDashboard, Mail, Palette, RotateCcw, ShieldCheck, Trash2, Users } from 'lucide-react'
import { EmailTextsTab, SecurityTab, WorkdaysTab } from '../components/ParametersTabs'
import { useEffect, useRef, useState, type DragEvent } from 'react'
import { ApiError } from '../api/client'
import { useBranding, useLogoUrl, useRemoveLogo, useUpdateBranding, useUploadLogo } from '../api/queries'
import { ColorPicker } from '../components/ColorPicker'
import { Button, Card, ErrorState, PageHeader, Skeleton, useToast } from '../components/ui'
import { applyBranding, brandingProblems, contrast, DEFAULT_ACCENT, DEFAULT_PRIMARY, isHex } from '../lib/branding'

const MAX_LOGO_BYTES = 512 * 1024

/** Combinaciones probadas: todas cumplen las reglas de contraste. */
const presets: { name: string; primary: string; accent: string }[] = [
  { name: 'Dess-Ti', primary: DEFAULT_PRIMARY, accent: DEFAULT_ACCENT },
  { name: 'Océano', primary: '#0A2540', accent: '#00C896' },
  { name: 'Esmeralda', primary: '#064E3B', accent: '#34D399' },
  { name: 'Vino', primary: '#7F1D1D', accent: '#FCA5A5' },
  { name: 'Violeta', primary: '#4C1D95', accent: '#C4B5FD' },
  { name: 'Grafito', primary: '#1F2937', accent: '#F59E0B' },
]

const tabs = [
  { value: 'identity', label: 'Identidad visual', icon: Palette },
  { value: 'workdays', label: 'Días hábiles', icon: CalendarCheck2 },
  { value: 'emails', label: 'Correos', icon: Mail },
  { value: 'security', label: 'Seguridad y avisos', icon: ShieldCheck },
] as const

type Tab = (typeof tabs)[number]['value']

/** Parámetros de la empresa: identidad visual (colores y logo), días hábiles y textos de los correos. */
export function BrandingPage() {
  const branding = useBranding()
  const [tab, setTab] = useState<Tab>('identity')

  return (
    <>
      <PageHeader title="Parámetros" description="Identidad de tu empresa, días hábiles y los correos que el sistema envía automáticamente." />

      <div role="tablist" aria-label="Sección de parámetros" className="mb-6 inline-flex flex-wrap rounded-2xl bg-white p-1 shadow-card ring-1 ring-slate-900/5">
        {tabs.map(({ value, label, icon: Icon }) => (
          <button
            key={value}
            type="button"
            role="tab"
            aria-selected={tab === value}
            onClick={() => setTab(value)}
            className={clsx(
              'flex items-center gap-2 rounded-xl px-4 py-2 text-sm font-semibold transition-all',
              tab === value ? 'bg-brand-900 text-white shadow-sm' : 'text-slate-600 hover:bg-slate-50',
            )}
          >
            <Icon className="size-4" aria-hidden="true" />
            {label}
          </button>
        ))}
      </div>

      {branding.isPending && <Skeleton className="h-96 w-full" />}
      {branding.isError && (
        <Card>
          <ErrorState message="No se pudo cargar la identidad de tu empresa." onRetry={() => void branding.refetch()} />
        </Card>
      )}
      {branding.data && tab === 'identity' && (
        <BrandingEditor key={`${branding.data.primaryColor}${branding.data.accentColor}`} initial={branding.data} />
      )}
      {tab === 'workdays' && <WorkdaysTab />}
      {branding.data && tab === 'emails' && <EmailTextsTab companyName={branding.data.companyName} />}
      {tab === 'security' && <SecurityTab />}
    </>
  )
}

const primarySwatches = ['#0A2540', '#1E3A8A', '#1E40AF', '#064E3B', '#7F1D1D', '#4C1D95', '#1F2937', '#9A3412']
const accentSwatches = ['#00C896', '#60A5FA', '#38BDF8', '#34D399', '#FCA5A5', '#C4B5FD', '#F59E0B', '#FB7185']

function ColorField({
  id,
  label,
  hint,
  value,
  onChange,
  problem,
  swatches,
}: {
  id: string
  label: string
  hint: string
  value: string
  onChange: (value: string) => void
  problem?: string | undefined
  swatches: string[]
}) {
  return (
    <div>
      <ColorPicker label={label} value={value} onChange={onChange} swatches={swatches} invalid={Boolean(problem)} describedBy={`${id}-hint`} />
      <p id={`${id}-hint`} className={clsx('mt-1 text-xs', problem ? 'text-red-600' : 'text-slate-500')}>
        {problem ?? hint}
      </p>
    </div>
  )
}

function BrandingEditor({ initial }: { initial: { companyName: string; primaryColor: string; accentColor: string; logoVersion: string | null } }) {
  const update = useUpdateBranding()
  const toast = useToast()
  const [primary, setPrimary] = useState(initial.primaryColor)
  const [accent, setAccent] = useState(initial.accentColor)
  const preview = useRef<HTMLDivElement>(null)

  const problems = brandingProblems(primary, accent)
  const problemOf = (field: 'primary' | 'accent') => problems.find((p) => p.field === field)?.message
  const dirty = primary !== initial.primaryColor || accent !== initial.accentColor

  // La vista previa aplica los colores solo a su propio contenedor, sin afectar el resto de la página.
  useEffect(() => {
    if (preview.current && problems.length === 0) applyBranding(primary, accent, preview.current)
  }, [primary, accent, problems.length])

  async function save() {
    try {
      await update.mutateAsync({ primaryColor: primary, accentColor: accent })
      toast('success', 'Listo: tu equipo ya ve los nuevos colores.')
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudieron guardar los colores.')
    }
  }

  const ratio = isHex(primary) ? contrast(primary, '#FFFFFF') : 0

  return (
    <div className="grid gap-6 lg:grid-cols-[1fr_1.1fr]">
      <div className="space-y-6">
        <Card className="space-y-5 p-5">
          <div>
            <h2 className="text-base font-bold text-brand-900">Colores</h2>
            <p className="text-sm text-slate-500">Se revisa el contraste para que todo se lea bien, también en modo oscuro.</p>
          </div>

          <ul className="grid grid-cols-3 gap-2 sm:grid-cols-6" aria-label="Combinaciones sugeridas">
            {presets.map((preset) => {
              const active = preset.primary === primary && preset.accent === accent
              return (
                <li key={preset.name}>
                  <button
                    type="button"
                    onClick={() => {
                      setPrimary(preset.primary)
                      setAccent(preset.accent)
                    }}
                    aria-pressed={active}
                    className={clsx(
                      'group flex w-full flex-col items-center gap-1.5 rounded-xl p-2 text-xs font-medium transition-colors',
                      active ? 'bg-slate-100 text-slate-900 ring-2 ring-accent-500' : 'text-slate-600 hover:bg-slate-50',
                    )}
                  >
                    <span className="relative grid size-10 place-items-center rounded-full shadow-sm" style={{ backgroundColor: preset.primary }}>
                      <span className="size-4 rounded-full" style={{ backgroundColor: preset.accent }} />
                      {active && <Check className="absolute -right-1 -top-1 size-4 rounded-full bg-accent-500 p-0.5 text-white" aria-hidden="true" />}
                    </span>
                    {preset.name}
                  </button>
                </li>
              )
            })}
          </ul>

          <div className="grid gap-4 sm:grid-cols-2">
            <ColorField
              id="color-principal"
              label="Color principal"
              hint={`Menú, botones y encabezados. Contraste con blanco: ${ratio.toFixed(1)}:1`}
              value={primary}
              onChange={setPrimary}
              problem={problemOf('primary')}
              swatches={primarySwatches}
            />
            <ColorField
              id="color-acento"
              label="Color de acento"
              hint="Resaltados, indicadores y detalles."
              value={accent}
              onChange={setAccent}
              problem={problemOf('accent')}
              swatches={accentSwatches}
            />
          </div>

          <div className="flex flex-wrap justify-end gap-2">
            <Button
              variant="ghost"
              disabled={!dirty}
              onClick={() => {
                setPrimary(initial.primaryColor)
                setAccent(initial.accentColor)
              }}
            >
              <RotateCcw className="size-4" aria-hidden="true" />
              Deshacer
            </Button>
            <Button loading={update.isPending} disabled={!dirty || problems.length > 0} onClick={() => void save()}>
              Guardar colores
            </Button>
          </div>
        </Card>

        <LogoCard logoVersion={initial.logoVersion} />
      </div>

      <div className="lg:sticky lg:top-8 lg:self-start">
        <p className="mb-2 text-sm font-semibold text-slate-600">Vista previa</p>
        <div ref={preview} aria-hidden="true" className={clsx('overflow-hidden rounded-card shadow-lift ring-1 ring-slate-900/10', problems.length > 0 && 'opacity-50')}>
          <PreviewMock company={initial.companyName} />
        </div>
        {problems.length > 0 && <p className="mt-2 text-xs text-red-600">Corrige los colores para ver la vista previa.</p>}
      </div>
    </div>
  )
}

/** Maqueta compacta de la aplicación con los colores elegidos. */
function PreviewMock({ company }: { company: string }) {
  return (
    <div className="grid grid-cols-[9rem_1fr] bg-slate-100 text-[11px]">
      <div className="relative min-h-80 overflow-hidden bg-brand-950 p-3 text-white">
        <div className="absolute -left-10 -top-10 size-32 rounded-full bg-accent-500/25 blur-2xl" />
        <p className="relative font-bold">
          Dessti<span className="text-accent-400">Accesos</span>
        </p>
        <p className="relative truncate text-slate-400">{company}</p>
        <ul className="relative mt-4 space-y-1">
          <li className="flex items-center gap-2 rounded-lg bg-white/10 px-2 py-1.5">
            <LayoutDashboard className="size-3.5 text-accent-400" /> Inicio
          </li>
          <li className="flex items-center gap-2 px-2 py-1.5 text-slate-400">
            <Users className="size-3.5" /> Empleados
          </li>
        </ul>
      </div>
      <div className="space-y-3 p-4">
        <div className="rounded-xl bg-gradient-to-br from-brand-900 via-brand-800 to-brand-700 p-3 text-white">
          <p className="text-white/70">Buenos días</p>
          <p className="text-base font-bold">Tu jornada de hoy</p>
          <span className="mt-2 inline-block rounded-full bg-accent-500 px-2 py-0.5 font-semibold text-brand-950">En turno</span>
        </div>
        <div className="rounded-xl bg-white p-3 shadow-card">
          <p className="font-semibold text-brand-900">Puntualidad del equipo</p>
          <div className="mt-2 h-2 overflow-hidden rounded-full bg-slate-200">
            <div className="h-full w-4/5 rounded-full bg-accent-500" />
          </div>
          <p className="mt-1 text-slate-500">80 % puntuales</p>
        </div>
        <div className="flex gap-2">
          <span className="rounded-lg bg-brand-900 px-3 py-1.5 font-semibold text-white">Registrar entrada</span>
          <span className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-slate-700">Ver reporte</span>
        </div>
      </div>
    </div>
  )
}

function LogoCard({ logoVersion }: { logoVersion: string | null }) {
  const upload = useUploadLogo()
  const remove = useRemoveLogo()
  const toast = useToast()
  const logoUrl = useLogoUrl(logoVersion)
  const [dragging, setDragging] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function send(file: File | undefined) {
    setError(null)
    if (!file) return
    if (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type)) {
      setError('Usa una imagen PNG, JPEG o WebP.')
      return
    }
    if (file.size > MAX_LOGO_BYTES) {
      setError('El logo debe pesar como máximo 512 KB.')
      return
    }
    try {
      await upload.mutateAsync(file)
      toast('success', 'Logo actualizado. También aparecerá en tus reportes PDF.')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo subir el logo.')
    }
  }

  async function drop() {
    try {
      await remove.mutateAsync()
      toast('success', 'Se quitó el logo.')
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo quitar el logo.')
    }
  }

  function onDrop(event: DragEvent<HTMLLabelElement>) {
    event.preventDefault()
    setDragging(false)
    void send(event.dataTransfer.files[0])
  }

  return (
    <Card className="space-y-4 p-5">
      <div>
        <h2 className="text-base font-bold text-brand-900">Logo</h2>
        <p className="text-sm text-slate-500">PNG, JPEG o WebP de hasta 512 KB. Se ve mejor con fondo transparente y forma horizontal.</p>
      </div>
      <div className="flex flex-wrap items-center gap-4">
        <div className="grid h-20 w-40 place-items-center rounded-xl bg-white p-2 ring-1 ring-slate-200">
          {logoUrl ? (
            <img src={logoUrl} alt="Logo actual de la empresa" className="max-h-full max-w-full object-contain" />
          ) : (
            <span className="text-xs text-slate-400">Sin logo</span>
          )}
        </div>
        <label
          onDragOver={(e) => {
            e.preventDefault()
            setDragging(true)
          }}
          onDragLeave={() => setDragging(false)}
          onDrop={onDrop}
          className={clsx(
            'flex min-h-20 flex-1 cursor-pointer items-center justify-center gap-2 rounded-xl border-2 border-dashed px-4 text-sm font-medium transition-colors',
            dragging ? 'border-accent-500 bg-accent-50 text-accent-700' : 'border-slate-300 text-slate-600 hover:border-accent-400',
          )}
        >
          <ImagePlus className="size-5" aria-hidden="true" />
          {upload.isPending ? 'Subiendo…' : logoUrl ? 'Cambiar logo' : 'Subir logo'}
          <input
            type="file"
            accept="image/png,image/jpeg,image/webp"
            className="sr-only"
            onChange={(e) => {
              void send(e.target.files?.[0])
              e.target.value = ''
            }}
          />
        </label>
      </div>
      {error && (
        <p role="alert" className="text-sm text-red-600">
          {error}
        </p>
      )}
      {logoVersion && (
        <Button variant="ghost" className="text-red-600" loading={remove.isPending} onClick={() => void drop()}>
          <Trash2 className="size-4" aria-hidden="true" />
          Quitar logo
        </Button>
      )}
    </Card>
  )
}
