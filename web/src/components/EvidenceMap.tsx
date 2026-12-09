import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { useEffect, useRef } from 'react'
import type { MovementZone } from '../api/types'
import { formatDistance } from '../lib/format'
import { addBaseTiles } from '../lib/mapTiles'

interface EvidenceMapProps {
  latitude: number
  longitude: number
  /** Precisión del GPS en metros: se dibuja como un halo alrededor del punto. */
  accuracyMeters: number | null
  zone: MovementZone | null
  /** Dentro de la zona (verde) o fuera / rechazado (rojo). */
  inside: boolean
  distanceMeters: number | null
  label: string
  className?: string
}

const pointIcon = (color: string) =>
  L.divIcon({
    className: '',
    iconSize: [40, 48],
    iconAnchor: [20, 46],
    html: `
      <svg width="40" height="48" viewBox="0 0 40 48" xmlns="http://www.w3.org/2000/svg" style="filter: drop-shadow(0 6px 8px rgba(0,0,0,.45))">
        <path d="M20 46C20 46 36 29.5 36 18a16 16 0 1 0-32 0c0 11.5 16 28 16 28z" fill="${color}"/>
        <circle cx="20" cy="18" r="7" fill="#fff"/>
        <circle cx="20" cy="18" r="3.5" fill="${color}"/>
      </svg>`,
  })

const zoneIcon = L.divIcon({
  className: '',
  iconSize: [18, 18],
  iconAnchor: [9, 9],
  html: '<span style="display:block;width:18px;height:18px;border-radius:9999px;background:#1E3A8A;border:3px solid #fff;box-shadow:0 0 0 4px rgba(96,165,250,.45)"></span>',
})

/**
 * Mapa de evidencia de un movimiento: la zona que aplicaba (centro y radio), el punto desde donde se registró o se
 * intentó, el margen de error del GPS y la línea con la distancia. Solo lectura.
 */
export function EvidenceMap({ latitude, longitude, accuracyMeters, zone, inside, distanceMeters, label, className }: EvidenceMapProps) {
  const containerRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    const container = containerRef.current
    if (!container) return

    const map = L.map(container, { zoomControl: true, attributionControl: true, scrollWheelZoom: false })
    addBaseTiles(map)

    const point = L.latLng(latitude, longitude)
    const color = inside ? '#059669' : '#DC2626'
    const layers: L.Layer[] = []

    if (accuracyMeters && accuracyMeters > 0) {
      layers.push(L.circle(point, { radius: accuracyMeters, color, weight: 1, dashArray: '4 4', fillColor: color, fillOpacity: 0.08, interactive: false }))
    }

    let bounds = L.latLngBounds(point, point)
    if (zone) {
      const center = L.latLng(zone.latitude, zone.longitude)
      const area = L.circle(center, { radius: zone.radiusMeters, color: '#2B4FB3', weight: 2, fillColor: '#60A5FA', fillOpacity: 0.18 })
      area.bindTooltip(`${zone.name} · radio ${formatDistance(zone.radiusMeters)}`, { direction: 'top', sticky: true })
      layers.push(area, L.marker(center, { icon: zoneIcon, keyboard: false, title: zone.name }))
      // Circle.getBounds() necesita que el círculo ya esté en el mapa; se calcula desde el centro y el radio.
      bounds = bounds.extend(center.toBounds(zone.radiusMeters * 2))

      const line = L.polyline([center, point], { color, weight: 3, dashArray: '8 8', opacity: 0.9 })
      if (distanceMeters !== null) {
        line.bindTooltip(formatDistance(distanceMeters), { permanent: true, direction: 'center', className: 'evidence-distance' })
      }
      layers.push(line)
    }

    const marker = L.marker(point, { icon: pointIcon(color), keyboard: false, title: label, zIndexOffset: 1000 })
    layers.push(marker)
    for (const layer of layers) layer.addTo(map)

    map.fitBounds(bounds.pad(0.25), { maxZoom: 17 })

    // Dentro de un modal el contenedor cambia de tamaño al abrirse: se recalcula y se vuelve a encuadrar.
    const observer = new ResizeObserver(() => {
      map.invalidateSize()
      map.fitBounds(bounds.pad(0.25), { maxZoom: 17 })
    })
    observer.observe(container)

    return () => {
      observer.disconnect()
      map.remove()
    }
  }, [latitude, longitude, accuracyMeters, zone, inside, distanceMeters, label])

  return <div ref={containerRef} role="img" aria-label={label} className={className ?? 'h-80 w-full rounded-2xl'} />
}
