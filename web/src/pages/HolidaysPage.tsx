import clsx from 'clsx'
import { ChevronLeft, ChevronRight, Plus } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useCreateHoliday, useHolidays, useSetHolidayActive } from '../api/queries'
import { useAuth } from '../auth/AuthContext'
import { Button, Card, EmptyState, ErrorState, Field, Modal, PageHeader, Skeleton, useToast } from '../components/ui'
import { formatDate } from '../lib/format'

export function HolidaysPage() {
  const { hasRole } = useAuth()
  const isAdmin = hasRole('Admin')
  const thisYear = new Date().getFullYear()
  const [year, setYear] = useState(thisYear)
  const [creating, setCreating] = useState(false)
  const holidays = useHolidays(year)
  const setActive = useSetHolidayActive()
  const toast = useToast()

  async function toggle(id: string, active: boolean) {
    try {
      await setActive.mutateAsync({ id, active })
      toast('success', active ? 'Día festivo activado.' : 'Día festivo desactivado.')
    } catch (err) {
      toast('error', err instanceof ApiError ? err.message : 'No se pudo actualizar el día festivo.')
    }
  }

  return (
    <>
      <PageHeader
        title="Días festivos"
        description="Los días festivos no cuentan como falta. Un cambio aplica a los cálculos posteriores, no a días ya cerrados."
        actions={
          <>
            <div className="flex items-center gap-1 rounded-xl bg-white p-1 shadow-card ring-1 ring-slate-900/5">
              <button
                type="button"
                aria-label="Año anterior"
                onClick={() => setYear((y) => y - 1)}
                className="grid size-9 place-items-center rounded-lg text-slate-600 hover:bg-slate-100"
              >
                <ChevronLeft className="size-5" aria-hidden="true" />
              </button>
              <span className="min-w-14 text-center font-bold tabular-nums text-brand-900" aria-live="polite">
                {year}
              </span>
              <button
                type="button"
                aria-label="Año siguiente"
                onClick={() => setYear((y) => y + 1)}
                className="grid size-9 place-items-center rounded-lg text-slate-600 hover:bg-slate-100"
              >
                <ChevronRight className="size-5" aria-hidden="true" />
              </button>
            </div>
            {isAdmin && (
              <Button onClick={() => setCreating(true)}>
                <Plus className="size-4" aria-hidden="true" />
                Nuevo festivo
              </Button>
            )}
          </>
        }
      />

      <Card>
        {holidays.isPending && (
          <div className="space-y-3 p-4">
            <Skeleton className="h-12 w-full" />
            <Skeleton className="h-12 w-full" />
          </div>
        )}
        {holidays.isError && <ErrorState message="No se pudieron cargar los días festivos." onRetry={() => void holidays.refetch()} />}
        {holidays.data && holidays.data.length === 0 && <EmptyState title={`Sin días festivos en ${year}`} />}
        {holidays.data && holidays.data.length > 0 && (
          <ul className="divide-y divide-slate-100">
            {holidays.data.map((holiday) => (
              <li key={holiday.id} className="flex items-center gap-4 px-5 py-3">
                <div className={clsx('grid size-12 shrink-0 place-items-center rounded-xl text-center', holiday.isActive ? 'bg-sky-100 text-sky-800' : 'bg-slate-100 text-slate-400')}>
                  <div>
                    <p className="text-base font-extrabold leading-none tabular-nums">{formatDate(holiday.date, { day: 'numeric' })}</p>
                    <p className="text-[10px] font-semibold uppercase">{formatDate(holiday.date, { month: 'short' }).replace('.', '')}</p>
                  </div>
                </div>
                <div className="min-w-0 flex-1">
                  <p className={clsx('truncate font-semibold', holiday.isActive ? 'text-slate-800' : 'text-slate-400 line-through')}>{holiday.name}</p>
                  <p className="text-xs capitalize text-slate-500">{formatDate(holiday.date, { weekday: 'long' })}</p>
                </div>
                {isAdmin && (
                  <Button variant="ghost" onClick={() => void toggle(holiday.id, !holiday.isActive)} disabled={setActive.isPending}>
                    {holiday.isActive ? 'Desactivar' : 'Activar'}
                  </Button>
                )}
              </li>
            ))}
          </ul>
        )}
      </Card>

      <CreateHolidayModal open={creating} onClose={() => setCreating(false)} defaultYear={year} />
    </>
  )
}

function CreateHolidayModal({ open, onClose, defaultYear }: { open: boolean; onClose: () => void; defaultYear: number }) {
  const create = useCreateHoliday()
  const toast = useToast()
  const [date, setDate] = useState('')
  const [name, setName] = useState('')
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    try {
      await create.mutateAsync({ date, name: name.trim() })
      toast('success', 'Día festivo agregado.')
      setDate('')
      setName('')
      onClose()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar el día festivo.')
    }
  }

  return (
    <Modal open={open} title="Nuevo día festivo" onClose={onClose}>
      <form onSubmit={(event) => void submit(event)} className="space-y-4" noValidate>
        <Field label="Fecha" type="date" required value={date} min={`${defaultYear}-01-01`} onChange={(e) => setDate(e.target.value)} />
        <Field label="Nombre" required value={name} onChange={(e) => setName(e.target.value)} />
        {error && (
          <p role="alert" className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
            {error}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button type="submit" loading={create.isPending} disabled={!date || !name.trim()}>
            Guardar
          </Button>
        </div>
      </form>
    </Modal>
  )
}
