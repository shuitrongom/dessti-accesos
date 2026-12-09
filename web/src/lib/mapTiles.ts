import L from 'leaflet'

/**
 * Capa base de OpenStreetMap. Su política de uso exige que cada imagen llegue con la página de origen (Referer):
 * sin él responde 403 "Access blocked". El sitio usa "no-referrer" en todo lo demás por privacidad, así que aquí
 * se pide solo el origen ("https://tu-dominio"), nunca la ruta ni parámetros (como tokens de restablecimiento).
 *
 * Para producción con mucho tráfico conviene un proveedor de teselas propio o contratado; la URL se puede cambiar aquí.
 */
export function addBaseTiles(map: L.Map): L.TileLayer {
  return L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
    maxZoom: 19,
    referrerPolicy: 'strict-origin-when-cross-origin',
    attribution: '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener noreferrer">OpenStreetMap</a>',
  }).addTo(map)
}
