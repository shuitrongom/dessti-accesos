import QRCode from 'qrcode'
import { useEffect, useState } from 'react'

/** Código QR como SVG (vectorial, nítido a cualquier tamaño). Se genera en el navegador; el contenido no sale del equipo. */
export function QrCode({ value, label, className }: { value: string; label: string; className?: string }) {
  const [src, setSrc] = useState<string | null>(null)

  useEffect(() => {
    let cancelled = false
    void QRCode.toString(value, { type: 'svg', margin: 1, errorCorrectionLevel: 'M', color: { dark: '#0A2540', light: '#FFFFFF' } })
      .then((svg) => {
        if (!cancelled) setSrc(`data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`)
      })
      .catch(() => {
        if (!cancelled) setSrc(null)
      })
    return () => {
      cancelled = true
    }
  }, [value])

  return src ? <img src={src} alt={label} className={className} /> : <div role="img" aria-label={label} className={className} />
}
