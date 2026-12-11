import { Hourglass, Info, UserPlus } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useCreateIncidence } from '../api/queries'
import { EmployeePicker, type PickedEmployee } from './EmployeePicker'
import { Button, Field, Modal, useToast } from './ui'
import { toIsoDate } from '../lib/format'

/** Explicación de cómo se calculan las horas extra, con un ejemplo. */
export function OvertimeExplainer() {
  return (
    <details className="group mt-3 rounded-xl bg-slate-50 px-3 py-2 text-xs text-slate-700 ring-1 ring-slate-200">
      <summary className="flex cursor-pointer list-none items-center gap-2 font-semibold text-brand-900">
        <Info className="size-4 text-accent-600" aria-hidden="true" />
        ¿Cómo se calculan las horas extra?
        <span className="ml-auto text-[11px] font-normal text-slate-500 group-open:hidden">Ver explicación</span>
      </summary>
      <div className="mt-2 space-y-2 leading-relaxed">
        <p>
          <strong>Tiempo extra</strong> es lo que el empleado trabaja después de su horario, según sus checadas (entrada, comida y salida). Si no checó la salida
          real, no hay forma de medirlo: primero registra el olvido de checada.
        </p>
        <ol className="list-decimal space-y-1 pl-4">
          <li>
            <strong>Mínimo para contar:</strong> si el excedente del día es menor, se descarta. Con 15 min, quien sale 10 min tarde no genera extra.
          </li>
          <li>
            <strong>Redondeo hacia abajo:</strong> el excedente se cuenta en bloques completos. Con bloques de 30 min, 1 h 20 min cuentan como 1 h.
          </li>
          <li>
            <strong>Autorización previa (opcional):</strong> si la activas, solo se paga lo autorizado. Ejemplo: trabajó 2 h extra y tenía autorizada 1 h, entonces
            se paga 1 h y la otra queda como «extra no autorizado» en el reporte, para que decidas.
          </li>
        </ol>
        <p>
          <strong>Pago (LFT):</strong> se paga al doble mientras no pase de 4 h por día, 4 días por semana y el tope semanal del año (9 h en 2026 y 2027, 10 en
          2028, 11 en 2029 y 12 desde 2030). Lo que rebase esos topes se paga al triple y aparece como alerta en Cumplimiento LFT.
        </p>
        <p>
          <strong>Para un empleado en particular</strong> usa «Asignar horas extra»: queda una autorización aprobada para las fechas y horas que indiques. Así
          puedes exigir autorización a todos y dársela solo a quien la necesite (cierre de mes, inventario, urgencias).
        </p>
      </div>
    </details>
  )
}

/** Asignación directa de horas extra a un empleado (autorización aprobada en un paso). */
export function AssignOvertimeModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const create = useCreateIncidence()
  const toast = useToast()
  const today = toIsoDate(new Date())
  const [employee, setEmployee] = useState<PickedEmployee | null>(null)
  const [from, setFrom] = useState(today)
  const [to, setTo] = useState(today)
  const [hours, setHours] = useState('2')
  const [reason, setReason] = useState('')
  const [error, setError] = useState<string | null>(null)
  const hoursValue = Number(hours)
  const valid = employee !== null && reason.trim() !== '' && hoursValue > 0 && hoursValue <= 12

  function close() {
    setError(null)
    onClose()
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!employee) return
    setError(null)
    try {
      await create.mutateAsync({
        employeeId: employee.id,
        type: 'OvertimeAuthorization',
        fromDate: from,
        toDate: to,
        reason: reason.trim(),
        punchKind: null,
        punchTime: null,
        minutes: Math.round(hoursValue * 60),
        approveNow: true,
      })
      toast('success', `Horas extra asignadas a ${employee.name}.`)
      setReason('')
      setEmployee(null)
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudieron asignar las horas extra.')
    }
  }

  return (
    <Modal open={open} title="Asignar horas extra" onClose={close} wide>
      <form onSubmit={(e) => void submit(e)} className="space-y-4" noValidate>
        <p className="flex items-start gap-2 rounded-xl bg-slate-50 px-3 py-2 text-xs text-slate-600">
          <Hourglass className="mt-0.5 size-4 shrink-0 text-accent-600" aria-hidden="true" />
          Autoriza hasta cierta cantidad de horas extra por día a un empleado, en las fechas que indiques. Se paga lo que realmente trabaje después de su horario
          (según sus checadas), hasta ese tope. Queda aprobada al momento y registrada a tu nombre.
        </p>
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <EmployeePicker label="Empleado" value={employee} activeOnly allLabel="Elige un empleado" onChange={setEmployee} className="sm:col-span-2" />
          <Field
            label="Desde"
            type="date"
            value={from}
            onChange={(e) => {
              setFrom(e.target.value)
              if (e.target.value > to) setTo(e.target.value)
            }}
            required
          />
          <Field label="Hasta" type="date" value={to} min={from} onChange={(e) => setTo(e.target.value)} required />
          <Field
            label="Horas extra por día"
            type="number"
            min={0.25}
            max={12}
            step={0.25}
            value={hours}
            onChange={(e) => setHours(e.target.value)}
            hint="Ej. 1.5 = 1 h 30 min"
            required
          />
        </div>
        <Field label="Motivo" required maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Ej. Cierre de mes, inventario, pedido urgente" />
        {error && (
          <p role="alert" className="rounded-xl bg-red-50 px-3 py-2 text-sm text-red-700">
            {error}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={close}>
            Cancelar
          </Button>
          <Button type="submit" loading={create.isPending} disabled={!valid}>
            <UserPlus className="size-4" aria-hidden="true" />
            Asignar
          </Button>
        </div>
      </form>
    </Modal>
  )
}
