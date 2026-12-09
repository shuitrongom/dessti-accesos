import clsx from 'clsx'
import { AlertTriangle, CheckCircle2, Download, FileSpreadsheet, UploadCloud, X } from 'lucide-react'
import { useRef, useState, type DragEvent } from 'react'
import { ApiError, downloadFile } from '../api/client'
import { useImportEmployees, type ImportResult } from '../api/queries'
import { Button, Modal, useToast } from './ui'

const MAX_BYTES = 5 * 1024 * 1024

/**
 * Carga masiva desde Excel: descarga de plantilla, arrastrar y soltar, y reporte de errores por fila.
 * Si alguna fila tiene error el servidor no guarda nada, así que el archivo se corrige y se vuelve a subir completo.
 */
export function ImportEmployeesModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Modal open={open} title="Carga masiva de empleados" onClose={onClose} wide>
      {open && <ImportForm onClose={onClose} />}
    </Modal>
  )
}

function ImportForm({ onClose }: { onClose: () => void }) {
  const importer = useImportEmployees()
  const toast = useToast()
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File | null>(null)
  const [dragging, setDragging] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [result, setResult] = useState<ImportResult | null>(null)
  const [downloading, setDownloading] = useState(false)

  function choose(candidate: File | undefined) {
    setError(null)
    setResult(null)
    if (!candidate) return
    if (!candidate.name.toLowerCase().endsWith('.xlsx')) {
      setError('Selecciona un archivo de Excel (.xlsx).')
      return
    }
    if (candidate.size > MAX_BYTES) {
      setError('El archivo supera los 5 MB.')
      return
    }
    setFile(candidate)
  }

  function onDrop(event: DragEvent<HTMLLabelElement>) {
    event.preventDefault()
    setDragging(false)
    choose(event.dataTransfer.files[0])
  }

  async function template() {
    setDownloading(true)
    try {
      await downloadFile('/api/employees/import/template', 'plantilla_empleados.xlsx')
    } catch {
      toast('error', 'No se pudo descargar la plantilla.')
    } finally {
      setDownloading(false)
    }
  }

  async function upload() {
    if (!file) return
    setError(null)
    try {
      const outcome = await importer.mutateAsync(file)
      setResult(outcome)
      if (outcome.created > 0) toast('success', `Se crearon ${outcome.created} empleados y se les envió su acceso por correo.`)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo subir el archivo.')
    }
  }

  const rejected = result !== null && result.created === 0 && result.errors.length > 0

  return (
    <div className="space-y-5">
      <ol className="grid gap-3 sm:grid-cols-3">
        {[
          ['1', 'Descarga la plantilla', 'Trae las columnas y validaciones.'],
          ['2', 'Captura a tu personal', 'Un empleado por fila.'],
          ['3', 'Súbela aquí', 'Cada quien recibe su acceso por correo.'],
        ].map(([step, title, text]) => (
          <li key={step} className="flex gap-3 rounded-2xl bg-slate-50 p-3">
            <span className="grid size-7 shrink-0 place-items-center rounded-full bg-accent-600 text-xs font-bold text-white">{step}</span>
            <div>
              <p className="text-sm font-semibold text-brand-900">{title}</p>
              <p className="text-xs text-slate-500">{text}</p>
            </div>
          </li>
        ))}
      </ol>

      <Button variant="secondary" loading={downloading} onClick={() => void template()}>
        <Download className="size-4" aria-hidden="true" />
        Descargar plantilla
      </Button>

      <label
        onDragOver={(event) => {
          event.preventDefault()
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
        <span className="text-sm font-semibold text-brand-900">Arrastra tu archivo aquí o haz clic para elegirlo</span>
        <span className="text-xs text-slate-500">Excel .xlsx, hasta 5 MB y 2,000 empleados</span>
        <input
          ref={input}
          type="file"
          accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
          className="sr-only"
          onChange={(event) => {
            choose(event.target.files?.[0])
            event.target.value = ''
          }}
        />
      </label>

      {file && (
        <div className="flex items-center gap-3 rounded-xl bg-white px-4 py-3 ring-1 ring-slate-200">
          <FileSpreadsheet className="size-6 text-emerald-600" aria-hidden="true" />
          <div className="min-w-0 flex-1">
            <p className="truncate text-sm font-semibold text-slate-800">{file.name}</p>
            <p className="text-xs text-slate-500">{(file.size / 1024).toFixed(0)} KB</p>
          </div>
          <button
            type="button"
            aria-label="Quitar archivo"
            onClick={() => {
              setFile(null)
              setResult(null)
            }}
            className="grid size-8 place-items-center rounded-lg text-slate-500 hover:bg-slate-100"
          >
            <X className="size-4" aria-hidden="true" />
          </button>
        </div>
      )}

      {error && (
        <p role="alert" className="rounded-xl bg-red-50 px-4 py-3 text-sm text-red-700 ring-1 ring-red-200">
          {error}
        </p>
      )}

      {result && result.created > 0 && (
        <p role="status" className="flex items-start gap-2 rounded-xl bg-emerald-50 px-4 py-3 text-sm text-emerald-800 ring-1 ring-emerald-200">
          <CheckCircle2 className="mt-0.5 size-5 shrink-0" aria-hidden="true" />
          Se crearon {result.created} empleados con su cuenta. Cada uno recibió una contraseña temporal por correo y deberá cambiarla al entrar.
        </p>
      )}

      {rejected && (
        <div role="alert" className="rounded-2xl bg-amber-50 ring-1 ring-amber-200">
          <p className="flex items-start gap-2 px-4 py-3 text-sm font-medium text-amber-900">
            <AlertTriangle className="mt-0.5 size-5 shrink-0" aria-hidden="true" />
            No se guardó ningún empleado. Corrige {result.errors.length === 1 ? 'la fila indicada' : `las ${result.errors.length} filas indicadas`} y vuelve a
            subir el archivo.
          </p>
          <div className="max-h-60 overflow-y-auto border-t border-amber-200">
            <table className="w-full text-left text-sm">
              <caption className="sr-only">Errores por fila del archivo</caption>
              <thead className="sticky top-0 bg-amber-100 text-xs uppercase text-amber-900">
                <tr>
                  <th scope="col" className="px-4 py-2 font-semibold">Fila</th>
                  <th scope="col" className="px-4 py-2 font-semibold">Problema</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-amber-100">
                {result.errors.map((rowError, index) => (
                  <tr key={`${rowError.rowNumber}-${index}`}>
                    <td className="px-4 py-2 font-mono tabular-nums text-amber-900">{rowError.rowNumber || '—'}</td>
                    <td className="px-4 py-2 text-amber-900">{rowError.message}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={onClose}>
          {result?.created ? 'Cerrar' : 'Cancelar'}
        </Button>
        {!result?.created && (
          <Button loading={importer.isPending} disabled={!file} onClick={() => void upload()}>
            <UploadCloud className="size-4" aria-hidden="true" />
            Importar
          </Button>
        )}
      </div>
    </div>
  )
}
