import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { useEffect, useRef } from 'react'
import { addBaseTiles } from '../lib/mapTiles'

interface MapPickerProps {
  latitude: number | null
  longitude: number | null
  radiusMeters: number
  /** Solo muestra la ubicación; no se puede mover el pin. */
  readOnly?: boolean
  onChange?: (latitude: number, longitude: number) => void
  className?: string
  label: string
}

// Pin dibujado en línea: evita depender de las imágenes de Leaflet, que los empaquetadores suelen romper.
const pinIcon = L.divIcon({
  className: '',
  iconSize: [40, 48],
  iconAnchor: [20, 46],
  html: `
    <svg width="40" height="48" viewBox="0 0 40 48" xmlns="http://www.w3.org/2000/svg" style="filter: drop-shadow(0 6px 6px rgba(6,22,41,.35))">
      <path d="M20 46C20 46 36 29.5 36 18a16 16 0 1 0-32 0c0 11.5 16 28 16 28z" fill="#1E3A8A"/>
      <circle cx="20" cy="18" r="8" fill="#60A5FA"/>
      <circle cx="20" cy="18" r="3" fill="#1E3A8A"/>
    </svg>`,
})

const DEFAULT_CENTER: L.LatLngExpression = [19.4326, -99.1332]

/** Mapa con pin arrastrable y círculo del radio permitido. Usa teselas de OpenStreetMap. */
export function MapPicker({ latitude, longitude, radiusMeters, readOnly = false, onChange, className, label }: MapPickerProps) {
  const containerRef = useRef<HTMLDivElement>(null)
  const mapRef = useRef<L.Map | null>(null)
  const markerRef = useRef<L.Marker | null>(null)
  const circleRef = useRef<L.Circle | null>(null)
  const onChangeRef = useRef(onChange)
  const positioned = useRef(false)

  useEffect(() => {
    onChangeRef.current = onChange
  }, [onChange])

  // Creación del mapa (una sola vez).
  useEffect(() => {
    const container = containerRef.current
    if (!container) return

    const map = L.map(container, { zoomControl: true, attributionControl: true }).setView(DEFAULT_CENTER, 5)
    addBaseTiles(map)

    if (!readOnly) {
      map.on('click', (event: L.LeafletMouseEvent) => onChangeRef.current?.(event.latlng.lat, event.latlng.lng))
    }

    mapRef.current = map

    // Dentro de un modal el contenedor cambia de tamaño al abrirse: se recalcula para que no queden teselas grises.
    const observer = new ResizeObserver(() => map.invalidateSize())
    observer.observe(container)

    return () => {
      observer.disconnect()
      map.remove()
      mapRef.current = null
      markerRef.current = null
      circleRef.current = null
      positioned.current = false
    }
  }, [readOnly])

  // Sincroniza pin y círculo con las propiedades.
  useEffect(() => {
    const map = mapRef.current
    if (!map) return

    if (latitude === null || longitude === null) {
      markerRef.current?.remove()
      circleRef.current?.remove()
      markerRef.current = null
      circleRef.current = null
      return
    }

    const position = L.latLng(latitude, longitude)

    if (markerRef.current) {
      markerRef.current.setLatLng(position)
    } else {
      const marker = L.marker(position, { icon: pinIcon, draggable: !readOnly, keyboard: !readOnly, title: label })
      if (!readOnly) {
        marker.on('dragend', () => {
          const { lat, lng } = marker.getLatLng()
          onChangeRef.current?.(lat, lng)
        })
      }
      marker.addTo(map)
      markerRef.current = marker
    }

    if (circleRef.current) {
      circleRef.current.setLatLng(position)
      circleRef.current.setRadius(radiusMeters)
    } else {
      circleRef.current = L.circle(position, {
        radius: radiusMeters,
        color: '#2B4FB3',
        weight: 2,
        fillColor: '#60A5FA',
        fillOpacity: 0.2,
      }).addTo(map)
    }

    // Primer posicionamiento: acercar al área. Después solo se mueve la vista si el pin sale del encuadre.
    if (!positioned.current) {
      positioned.current = true
      map.setView(position, 17)
    } else if (!map.getBounds().contains(position)) {
      map.setView(position, Math.max(map.getZoom(), 16))
    }
  }, [latitude, longitude, radiusMeters, readOnly, label])

  return <div ref={containerRef} role="application" aria-label={label} className={className ?? 'h-72 w-full rounded-2xl'} />
}
