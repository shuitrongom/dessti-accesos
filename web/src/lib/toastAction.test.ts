import { describe, expect, it } from 'vitest'
import { inferToastAction } from './toastAction'

describe('inferToastAction', () => {
  it('reconoce altas', () => {
    expect(inferToastAction('success', 'Empleado creado.')).toBe('created')
    expect(inferToastAction('success', 'Día festivo agregado.')).toBe('created')
    expect(inferToastAction('success', 'Solicitud enviada.')).toBe('created')
    expect(inferToastAction('success', 'Se cargaron 40 movimientos.')).toBe('created')
  })

  it('reconoce cambios', () => {
    expect(inferToastAction('success', 'Cambios guardados.')).toBe('updated')
    expect(inferToastAction('success', 'Correos actualizados.')).toBe('updated')
    expect(inferToastAction('success', 'Día festivo activado.')).toBe('updated')
    expect(inferToastAction('success', 'Ernesto fue reactivado.')).toBe('updated')
    expect(inferToastAction('success', 'La empresa ahora se llama Norte.')).toBe('updated')
  })

  it('reconoce bajas aunque el texto contenga palabras de alta', () => {
    expect(inferToastAction('success', 'Día festivo desactivado.')).toBe('deleted')
    expect(inferToastAction('success', 'Se quitó el logo.')).toBe('deleted')
    expect(inferToastAction('success', 'Ana fue dada de baja y su acceso se desactivó.')).toBe('deleted')
    expect(inferToastAction('success', 'Solicitud cancelada.')).toBe('deleted')
    expect(inferToastAction('success', 'Equipo bloqueado.')).toBe('deleted')
    expect(inferToastAction('success', 'Pago anulado. Queda en el historial con su motivo.')).toBe('deleted')
    expect(inferToastAction('success', 'Anuncio archivado: ya no se muestra.')).toBe('deleted')
    expect(inferToastAction('success', 'Anuncio publicado.')).toBe('created')
    expect(inferToastAction('success', 'Pago de $2,000 registrado.')).toBe('created')
  })

  it('errores e informativos no dependen del texto', () => {
    expect(inferToastAction('error', 'No se pudo crear el empleado.')).toBe('error')
    expect(inferToastAction('info', 'Empleado creado.')).toBe('info')
    expect(inferToastAction('success', 'Entrada registrada.')).toBe('created')
    expect(inferToastAction('success', 'Hecho.')).toBe('done')
  })
})
