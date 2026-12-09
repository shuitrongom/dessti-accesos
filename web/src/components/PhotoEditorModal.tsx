import clsx from 'clsx'
import { Camera, ImagePlus, Trash2, ZoomIn, ZoomOut } from 'lucide-react'
import { useCallback, useEffect, useRef, useState, type DragEvent, type KeyboardEvent, type PointerEvent } from 'react'
import { ApiError } from '../api/client'
import { useRemoveEmployeePhoto, useUploadEmployeePhoto } from '../api/queries'
import { useAuth } from '../auth/AuthContext'
import { EmployeeAvatar } from './EmployeeAvatar'
import { Button, Modal, useToast } from './ui'

/** Lado del visor en pantalla y de la imagen que se envía (el servidor la vuelve a normalizar). */
const VIEW = 288
const OUTPUT = 512
const MAX_ZOOM = 4
const MAX_FILE_BYTES = 20 * 1024 * 1024

interface PhotoEditorModalProps {
  open: boolean
  onClose: () => void
  employeeId: string
  name: string
  photoVersion: string | null | undefined
}

/**
 * Subir o cambiar la foto: se elige o se arrastra una imagen, se encuadra dentro del círculo (arrastrar y zoom) y se
 * envía ya recortada a 512 px. El servidor la verifica, la recorta de nuevo y le quita los metadatos.
 */
export function PhotoEditorModal({ open, onClose, employeeId, name, photoVersion }: PhotoEditorModalProps) {
  const toast = useToast()
  const { user, reloadUser } = useAuth()
  const upload = useUploadEmployeePhoto()
  const remove = useRemoveEmployeePhoto()

  const [bitmap, setBitmap] = useState<ImageBitmap | null>(null)
  const [zoom, setZoom] = useState(1)
  const [offset, setOffset] = useState({ x: 0, y: 0 })
  const [error, setError] = useState<string | null>(null)
  const [dragOver, setDragOver] = useState(false)
  const canvasRef = useRef<HTMLCanvasElement>(null)
  const drag = useRef<{ x: number; y: number } | null>(null)
  const fileInput = useRef<HTMLInputElement>(null)
  const cameraInput = useRef<HTMLInputElement>(null)

  const isSelf = user?.employeeId === employeeId
  const busy = upload.isPending || remove.isPending

  // Al cerrar se limpia todo, para que la próxima vez empiece en blanco.
  useEffect(() => {
    if (open) return
    setBitmap((previous) => {
      previous?.close()
      return null
    })
    setZoom(1)
    setOffset({ x: 0, y: 0 })
    setError(null)
  }, [open])

  /** Cuánto se puede desplazar la imagen sin dejar huecos dentro del círculo. */
  const limits = useCallback(
    (z: number) => {
      if (!bitmap) return { x: 0, y: 0 }
      const base = Math.max(VIEW / bitmap.width, VIEW / bitmap.height)
      return {
        x: Math.max(0, (bitmap.width * base * z - VIEW) / 2),
        y: Math.max(0, (bitmap.height * base * z - VIEW) / 2),
      }
    },
    [bitmap],
  )

  const clamp = useCallback(
    (value: { x: number; y: number }, z: number) => {
      const max = limits(z)
      return { x: Math.min(max.x, Math.max(-max.x, value.x)), y: Math.min(max.y, Math.max(-max.y, value.y)) }
    },
    [limits],
  )

  const paint = useCallback(
    (canvas: HTMLCanvasElement, size: number) => {
      const ctx = canvas.getContext('2d')
      if (!ctx || !bitmap) return
      const k = size / VIEW
      const base = Math.max(VIEW / bitmap.width, VIEW / bitmap.height)
      const dw = bitmap.width * base * zoom * k
      const dh = bitmap.height * base * zoom * k
      ctx.fillStyle = '#ffffff'
      ctx.fillRect(0, 0, size, size)
      ctx.imageSmoothingQuality = 'high'
      ctx.drawImage(bitmap, size / 2 - dw / 2 + offset.x * k, size / 2 - dh / 2 + offset.y * k, dw, dh)
    },
    [bitmap, zoom, offset],
  )

  useEffect(() => {
    const canvas = canvasRef.current
    if (canvas) paint(canvas, Math.round(VIEW * Math.min(2, window.devicePixelRatio || 1)))
  }, [paint, bitmap])

  async function pick(file: File | undefined) {
    if (!file) return
    setError(null)
    if (!file.type.startsWith('image/')) {
      setError('Elige un archivo de imagen (JPG, PNG o WebP).')
      return
    }
    if (file.size > MAX_FILE_BYTES) {
      setError('La imagen pesa demasiado. Elige una de menos de 20 MB.')
      return
    }
    try {
      // 'from-image' respeta la orientación de la cámara (fotos tomadas de lado).
      const decoded = await createImageBitmap(file, { imageOrientation: 'from-image' })
      setBitmap((previous) => {
        previous?.close()
        return decoded
      })
      setZoom(1)
      setOffset({ x: 0, y: 0 })
    } catch {
      setError('No se pudo abrir esa imagen. Usa una foto en formato JPG, PNG o WebP.')
    }
  }

  function changeZoom(next: number) {
    const z = Math.min(MAX_ZOOM, Math.max(1, next))
    setZoom(z)
    setOffset((current) => clamp(current, z))
  }

  function onPointerDown(event: PointerEvent<HTMLDivElement>) {
    if (!bitmap) return
    event.currentTarget.setPointerCapture(event.pointerId)
    drag.current = { x: event.clientX, y: event.clientY }
  }

  function onPointerMove(event: PointerEvent<HTMLDivElement>) {
    if (!drag.current) return
    const dx = event.clientX - drag.current.x
    const dy = event.clientY - drag.current.y
    drag.current = { x: event.clientX, y: event.clientY }
    setOffset((current) => clamp({ x: current.x + dx, y: current.y + dy }, zoom))
  }

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    const step = 12
    const moves: Record<string, [number, number]> = { ArrowLeft: [step, 0], ArrowRight: [-step, 0], ArrowUp: [0, step], ArrowDown: [0, -step] }
    const move = moves[event.key]
    if (move) {
      event.preventDefault()
      setOffset((current) => clamp({ x: current.x + move[0], y: current.y + move[1] }, zoom))
    } else if (event.key === '+' || event.key === '=') {
      changeZoom(zoom + 0.2)
    } else if (event.key === '-') {
      changeZoom(zoom - 0.2)
    }
  }

  function onDrop(event: DragEvent<HTMLElement>) {
    event.preventDefault()
    setDragOver(false)
    void pick(event.dataTransfer.files[0])
  }

  async function save() {
    if (!bitmap) return
    const canvas = document.createElement('canvas')
    canvas.width = OUTPUT
    canvas.height = OUTPUT
    paint(canvas, OUTPUT)
    const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.9))
    if (!blob) {
      setError('No se pudo preparar la imagen.')
      return
    }
    try {
      await upload.mutateAsync({ employeeId, file: new File([blob], 'foto.jpg', { type: 'image/jpeg' }) })
      if (isSelf) await reloadUser()
      toast('success', isSelf ? 'Tu foto se actualizó.' : `Se actualizó la foto de ${name}.`)
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar la foto.')
    }
  }

  async function removePhoto() {
    try {
      await remove.mutateAsync(employeeId)
      if (isSelf) await reloadUser()
      toast('success', 'Se quitó la foto.')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo quitar la foto.')
    }
  }

  return (
    <Modal open={open} title={isSelf ? 'Mi foto de perfil' : `Foto de ${name}`} onClose={onClose} dismissible={!busy}>
      <input ref={fileInput} type="file" accept="image/jpeg,image/png,image/webp" className="sr-only" tabIndex={-1} onChange={(e) => { void pick(e.target.files?.[0]); e.target.value = '' }} />
      <input ref={cameraInput} type="file" accept="image/*" capture="user" className="sr-only" tabIndex={-1} onChange={(e) => { void pick(e.target.files?.[0]); e.target.value = '' }} />

      <div className="flex flex-col items-center gap-5">
        {bitmap ? (
          <>
            <div
              role="group"
              tabIndex={0}
              aria-label="Encuadre de la foto. Arrastra para mover; con el teclado usa las flechas y + o - para acercar."
              onPointerDown={onPointerDown}
              onPointerMove={onPointerMove}
              onPointerUp={() => (drag.current = null)}
              onPointerCancel={() => (drag.current = null)}
              onKeyDown={onKeyDown}
              className="relative cursor-grab touch-none select-none rounded-full p-1.5 active:cursor-grabbing focus-visible:outline-2 focus-visible:outline-offset-4 focus-visible:outline-accent-500"
              style={{ width: VIEW + 12, height: VIEW + 12 }}
            >
              <span className="logo-ring absolute inset-0 rounded-full" aria-hidden="true" />
              <span className="absolute inset-[3px] rounded-full bg-white" aria-hidden="true" />
              <div className="relative overflow-hidden rounded-full" style={{ width: VIEW, height: VIEW, margin: '0 auto' }}>
                <canvas ref={canvasRef} width={Math.round(VIEW * Math.min(2, window.devicePixelRatio || 1))} height={Math.round(VIEW * Math.min(2, window.devicePixelRatio || 1))} style={{ width: VIEW, height: VIEW }} />
                <span className="photo-scan pointer-events-none absolute inset-x-0 h-12 bg-gradient-to-b from-transparent via-accent-400/35 to-transparent" aria-hidden="true" />
                <span className="pointer-events-none absolute inset-0 rounded-full ring-1 ring-inset ring-white/50" aria-hidden="true" />
              </div>
            </div>

            <div className="flex w-full max-w-xs items-center gap-3 text-slate-500">
              <ZoomOut className="size-4 shrink-0" aria-hidden="true" />
              <input
                type="range"
                min={1}
                max={MAX_ZOOM}
                step={0.01}
                value={zoom}
                onChange={(e) => changeZoom(Number(e.target.value))}
                aria-label="Acercar"
                className="h-2 w-full cursor-pointer accent-[var(--color-accent-600)]"
              />
              <ZoomIn className="size-4 shrink-0" aria-hidden="true" />
            </div>
            <p className="-mt-2 text-xs text-slate-500">Arrastra para encuadrar tu cara dentro del círculo.</p>
          </>
        ) : (
          <>
            <EmployeeAvatar employeeId={employeeId} name={name} photoVersion={photoVersion} size="xl" glow />
            <div
              onDragOver={(e) => {
                e.preventDefault()
                setDragOver(true)
              }}
              onDragLeave={() => setDragOver(false)}
              onDrop={onDrop}
              className={clsx(
                'w-full rounded-2xl border-2 border-dashed px-5 py-6 text-center transition-colors',
                dragOver ? 'border-accent-500 bg-accent-50' : 'border-slate-300 bg-slate-50',
              )}
            >
              <ImagePlus className="mx-auto size-7 text-accent-600" aria-hidden="true" />
              <p className="mt-2 text-sm font-semibold text-slate-800">Arrastra una foto aquí</p>
              <p className="text-xs text-slate-500">JPG, PNG o WebP. Una foto clara, de frente y con buena luz.</p>
              <div className="mt-4 flex flex-wrap justify-center gap-2">
                <Button variant="secondary" onClick={() => fileInput.current?.click()}>
                  <ImagePlus className="size-4" aria-hidden="true" />
                  Elegir archivo
                </Button>
                <Button variant="secondary" onClick={() => cameraInput.current?.click()}>
                  <Camera className="size-4" aria-hidden="true" />
                  Tomar foto
                </Button>
              </div>
            </div>
          </>
        )}

        {error && (
          <p role="alert" className="w-full rounded-xl bg-red-50 px-3 py-2 text-sm text-red-700 ring-1 ring-red-200">
            {error}
          </p>
        )}

        <div className="flex w-full flex-wrap items-center justify-between gap-2 border-t border-slate-100 pt-4">
          <div>
            {!bitmap && photoVersion && (
              <Button variant="secondary" loading={remove.isPending} disabled={busy} onClick={() => void removePhoto()}>
                <Trash2 className="size-4" aria-hidden="true" />
                Quitar foto
              </Button>
            )}
            {bitmap && (
              <Button variant="secondary" disabled={busy} onClick={() => fileInput.current?.click()}>
                <ImagePlus className="size-4" aria-hidden="true" />
                Otra imagen
              </Button>
            )}
          </div>
          <div className="flex gap-2">
            <Button variant="secondary" disabled={busy} onClick={onClose}>
              Cancelar
            </Button>
            {bitmap && (
              <Button loading={upload.isPending} onClick={() => void save()}>
                Guardar foto
              </Button>
            )}
          </div>
        </div>
      </div>
    </Modal>
  )
}
