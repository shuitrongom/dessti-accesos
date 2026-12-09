/** Qué pasó, para darle a cada aviso su ícono, color y animación. */
export type ToastAction = 'created' | 'updated' | 'deleted' | 'done' | 'error' | 'info'

const deleted = /(elimin|borr|se quit|quitaron|dad[oa] de baja|cancelad|bloquead|suspend|desactiv|rechazad|anulad|archivad)/i
const created = /(cread|crearon|agregad|registrad|se cargaron|asignaron|enviad|publicad)/i
const updated = /(actualiz|guardad|cambi|restablec|modific|recalcul|ahora es|ahora se llama|reactiv|aprobad|autorizad|activad|copiad|descargad|listo)/i

/**
 * Deduce la acción a partir del texto del aviso. El orden importa: "desactivado" es una baja aunque contenga
 * "activado", y "se quitaron" gana a cualquier otra palabra.
 */
export function inferToastAction(kind: 'success' | 'error' | 'info', message: string): ToastAction {
  if (kind === 'error') return 'error'
  if (kind === 'info') return 'info'
  if (deleted.test(message)) return 'deleted'
  if (created.test(message)) return 'created'
  if (updated.test(message)) return 'updated'
  return 'done'
}

export const toastTitles: Record<ToastAction, string> = {
  created: 'Creado',
  updated: 'Actualizado',
  deleted: 'Eliminado',
  done: 'Listo',
  error: 'No se pudo completar',
  info: 'Aviso',
}
