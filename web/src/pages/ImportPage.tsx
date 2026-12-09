import clsx from 'clsx'
import { AlertTriangle, CheckCircle2, ClipboardList, Download, FileSpreadsheet, ListChecks, UploadCloud, Users, X } from 'lucide-react'
import { useState, type DragEvent } from 'react'
import { ApiError, downloadFile } from '../api/client'
import { useImportAccesses, type AccessImportResult } from '../api/queries'
import { ImportEmployeesModal } from '../components/ImportEmployeesModal'
import { Button, Card, PageHeader, useToast } from '../components/ui'
import { formatDate } from '../lib/format'

const MAX_BYTES = 5 * 1024 * 1024

interface LogLine {
  at: Date
  text: string
  tone: 'info' | 'ok' | 'error'
}

/** Carga masiva: entradas y salidas del personal (con log, registros almacenados y errores) y alta de empleados. */
export function ImportPage() {
  const [tab, setTab] = useState<'accesses' | 'employees'>('accesses')
  const [employeesOpen, setEmployeesOpen] = useState(false)

  return (
    <>
      <PageHeader title="Carga masiva" description="Sube información desde Excel con plantillas validadas: nada se guarda a medias." />

      <div role="tablist" aria-label="Tipo de carga" className="mb-6 inline-flex rounded-2xl bg-white p-1 shadow-card ring-1 ring-slate-900/5">
        {[
          { value: 'accesses' as const, label: 'Entradas y salidas', icon: ClipboardList },
          { value: 'employees' as const, label: 'Empleados', icon: Users },
        ].map(({ value, label, icon: Icon }) => (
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

      {tab === 'accesses' ? (
        <AccessImport />
      ) : (
        <Card className="flex flex-wrap items-center justify-between gap-4 p-6">
          <div>
            <h2 className="text-lg font-bold text-brand-900">Alta masiva de empleados</h2>
            <p className="text-sm text-slate-500">Cada empleado recibe su acceso y una contraseña temporal por correo.</p>
          </div>
          <Button onClick={() => setEmployeesOpen(true)}>
            <Users className="size-4" aria-hidden="true" />
            Cargar empleados
          </Button>
        </Card>
      )}

      <ImportEmployeesModal open={employeesOpen} onClose={() => setEmployeesOpen(false)} />
    </>
  )
}

function AccessImport() {
  const importer = useImportAccesses()
  const toast = useToast()
  const [file, setFile] = useState<File | null>(null)
  const [dragging, setDragging] = useState(false)
  const [downloading, setDownloading] = useState(false)
  const [log, setLog] = useState<LogLine[]>([])
  const [result, setResult] = useState<AccessImportResult | null>(null)

  const write = (text: string, tone: LogLine['tone'] = 'info') => setLog((current) => [...current, { at: new Date(), text, tone }])

  function choose(candidate: File | undefined) {
    setResult(null)
    if (!candidate) return
    if (!candidate.name.toLowerCase().endsWith('.xlsx')) {
      write(`«${candidate.name}» no es un Excel (.xlsx).`, 'error')
      return
    }
    if (candidate.size > MAX_BYTES) {
      write(`«${candidate.name}» supera los 5 MB.`, 'error')
      return
    }
    setFile(candidate)
    write(`Archivo seleccionado: ${candidate.name} (${Math.ceil(candidate.size / 1024)} KB).`)
  }

  async function template() {
    setDownloading(true)
    try {
      await downloadFile('/api/attendance/import/template', 'plantilla_entradas_salidas.xlsx')
      write('Plantilla descargada.')
    } catch {
      toast('error', 'No se pudo descargar la plantilla.')
    } finally {
      setDownloading(false)
    }
  }

  async function upload() {
    if (!file) return
    write('Validando el archivo…')
    try {
      const outcome = await importer.mutateAsync(file)
      setResult(outcome)
      write(`Se leyeron ${outcome.rowsRead} renglones.`)
      if (outcome.errors.length > 0) {
        write(`Se encontraron ${outcome.errors.length} errores. No se guardó nada; corrige y vuelve a subir.`, 'error')
      } else {
        write(`Listo: ${outcome.movementsStored} movimientos guardados en ${outcome.stored.length} días y asistencia recalculada.`, 'ok')
        toast('success', `Se cargaron ${outcome.movementsStored} movimientos.`)
        setFile(null)
      }
    } catch (err) {
      write(err instanceof ApiError ? err.message : 'No se pudo subir el archivo.', 'error')
    }
  }

  function onDrop(event: DragEvent<HTMLLabelElement>) {
    event.preventDefault()
    setDragging(false)
    choose(event.dataTransfer.files[0])
  }

  return (
    <div className="space-y-6">
      <Card className="space-y-5 p-6">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <h2 className="text-lg font-bold text-brand-900">Carga masiva de entradas y salidas</h2>
            <p className="text-sm text-slate-500">Un renglón por empleado y día: entrada, salida y regreso de comer, y salida.</p>
          </div>
          <Button variant="secondary" loading={downloading} onClick={() => void template()}>
            <Download className="size-4" aria-hidden="true" />
            Descargar plantilla
          </Button>
        </div>

        <label
          onDragOver={(e) => {
            e.preventDefault()
            setDragging(true)
          }}
          onDragLeave={() => setDragging(false)}
          onDrop={onDrop}
          className={clsx(
            'flex cursor-pointer flex-col items-center justify-center gap-2 rounded-2xl border-2 border-dashed px-6 py-10 text-center transition-colors',
            dragging ? 'border-accent-500 bg-accent-50' : 'border-slate-300 hover:border-accent-400 hover:bg-slate-50',
          )}
        >
          <UploadCloud className={clsx('size-10', dragging ? 'text-accent-600' : 'text-slate-400')} aria-hidden="true" />
          <span className="text-sm font-semibold text-brand-900">Arrastra el archivo de entradas y salidas o haz clic para elegirlo</span>
          <span className="text-xs text-slate-500">Excel .xlsx, hasta 5 MB y 5,000 renglones</span>
          <input
            type="file"
            accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            className="sr-only"
            onChange={(e) => {
              choose(e.target.files?.[0])
              e.target.value = ''
            }}
          />
        </label>

        {file && (
          <div className="flex items-center gap-3 rounded-xl bg-white px-4 py-3 ring-1 ring-slate-200">
            <FileSpreadsheet className="size-6 text-emerald-600" aria-hidden="true" />
            <p className="min-w-0 flex-1 truncate text-sm font-semibold text-slate-800">{file.name}</p>
            <button type="button" aria-label="Quitar archivo" onClick={() => setFile(null)} className="grid size-8 place-items-center rounded-lg text-slate-500 hover:bg-slate-100">
              <X className="size-4" aria-hidden="true" />
            </button>
          </div>
        )}

        <div className="flex justify-end">
          <Button loading={importer.isPending} disabled={!file} onClick={() => void upload()}>
            <UploadCloud className="size-4" aria-hidden="true" />
            Insertar datos
          </Button>
        </div>
      </Card>

      <div className="grid gap-6 lg:grid-cols-3">
        <Panel title="Log de carga" icon={<ListChecks className="size-4" aria-hidden="true" />} empty="Aquí verás cada paso de la carga.">
          {log.length > 0 && (
            <ol aria-live="polite" className="space-y-1.5 font-mono text-xs">
              {log.map((line, index) => (
                <li
                  key={index}
                  className={clsx(line.tone === 'error' ? 'text-red-700' : line.tone === 'ok' ? 'text-emerald-700' : 'text-slate-600')}
                >
                  <span className="text-slate-400">{line.at.toLocaleTimeString('es-MX', { hour12: false })}</span> {line.text}
                </li>
              ))}
            </ol>
          )}
        </Panel>

        <Panel
          title="Registros almacenados"
          icon={<CheckCircle2 className="size-4 text-emerald-600" aria-hidden="true" />}
          empty="Los días guardados aparecerán aquí."
          count={result?.stored.length}
        >
          {result && result.stored.length > 0 && (
            <ul className="divide-y divide-slate-100 text-sm">
              {result.stored.map((day) => (
                <li key={`${day.employeeNumber}-${day.date}`} className="flex items-center justify-between gap-2 py-1.5">
                  <span className="min-w-0 truncate">
                    <span className="font-semibold text-slate-800">{day.employeeName}</span>{' '}
                    <span className="font-mono text-xs text-slate-400">{day.employeeNumber}</span>
                  </span>
                  <span className="shrink-0 text-xs text-slate-500">
                    {formatDate(day.date)} · {day.movements} mov.
                  </span>
                </li>
              ))}
            </ul>
          )}
        </Panel>

        <Panel
          title="Lista de errores"
          icon={<AlertTriangle className="size-4 text-amber-600" aria-hidden="true" />}
          empty="Sin errores."
          count={result?.errors.length}
        >
          {result && result.errors.length > 0 && (
            <ul className="space-y-1.5 text-sm">
              {result.errors.map((error, index) => (
                <li key={`${error.rowNumber}-${index}`} className="rounded-lg bg-amber-50 px-3 py-2 text-amber-900">
                  <span className="font-mono text-xs font-semibold">Renglón {error.rowNumber}</span>
                  <span className="block">{error.message}</span>
                </li>
              ))}
            </ul>
          )}
        </Panel>
      </div>
    </div>
  )
}

function Panel({
  title,
  icon,
  empty,
  count,
  children,
}: {
  title: string
  icon: React.ReactNode
  empty: string
  count?: number | undefined
  children?: React.ReactNode
}) {
  return (
    <Card className="flex min-h-64 flex-col">
      <div className="flex items-center justify-between border-b border-slate-100 px-4 py-3">
        <h3 className="flex items-center gap-2 text-sm font-semibold text-brand-900">
          {icon}
          {title}
        </h3>
        {count !== undefined && <span className="rounded-full bg-slate-100 px-2 py-0.5 text-xs font-semibold tabular-nums text-slate-600">{count}</span>}
      </div>
      {/* children puede ser false (condición sin contenido): en ese caso se muestra el texto vacío. */}
      <div className="max-h-96 flex-1 overflow-y-auto p-4">{children ? children : <p className="text-sm text-slate-400">{empty}</p>}</div>
    </Card>
  )
}
