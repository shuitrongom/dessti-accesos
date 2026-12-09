import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { ActivityIndicator, RefreshControl, Text, View } from 'react-native'
import { api, ApiError } from '../../src/api/client'
import type { AttendanceDay, AttendanceReport } from '../../src/api/types'
import { attendanceStats, duration, hhmm, parseIso, rangeDates, rangeLabels, type RangeKey } from '../../src/lib/format'
import { Chips, Donut, Empty, ErrorText, GlassCard, Hero, Page, Pill, SectionTitle, StatCard } from '../../src/ui/components'
import { colors, statusInfo } from '../../src/ui/theme'

const ranges: RangeKey[] = ['7d', 'month', 'prev', '3m']

function DayRow({ day }: { day: AttendanceDay }) {
  const info = statusInfo[day.status]
  const date = parseIso(day.date)
  return (
    <GlassCard style={{ gap: 8, padding: 14 }}>
      <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' }}>
        <View style={{ flexDirection: 'row', alignItems: 'center', gap: 12 }}>
          <View style={{ width: 42, alignItems: 'center', backgroundColor: 'rgba(255,255,255,0.07)', borderRadius: 12, paddingVertical: 5 }}>
            <Text style={{ color: colors.text, fontSize: 18, fontWeight: '800' }}>{date.getDate()}</Text>
            <Text style={{ color: colors.muted, fontSize: 10, fontWeight: '700', textTransform: 'uppercase' }}>{date.toLocaleDateString('es-MX', { month: 'short' })}</Text>
          </View>
          <View>
            <Text style={{ color: colors.text, fontSize: 15, fontWeight: '700', textTransform: 'capitalize' }}>{date.toLocaleDateString('es-MX', { weekday: 'long' })}</Text>
            {day.firstCheckInUtc ? (
              <Text style={{ color: colors.muted, fontSize: 13 }}>
                {hhmm(day.firstCheckInUtc)} → {day.lastCheckOutUtc ? hhmm(day.lastCheckOutUtc) : 'sin salida'}
                {day.workedMinutes > 0 ? ` · ${duration(day.workedMinutes)}` : ''}
              </Text>
            ) : null}
          </View>
        </View>
        <Pill label={info.label} color={info.color} />
      </View>
      {day.lateMinutes > 0 ? <Text style={{ color: colors.warning, fontSize: 12 }}>Retardo de {duration(day.lateMinutes)}</Text> : null}
      {day.missingCheckOut ? <Text style={{ color: colors.warning, fontSize: 12 }}>Falta registrar la salida</Text> : null}
      {day.rejectedAttempts > 0 ? <Text style={{ color: colors.danger, fontSize: 12 }}>{day.rejectedAttempts} intento(s) rechazado(s)</Text> : null}
    </GlassCard>
  )
}

export default function HistoryScreen() {
  const [range, setRange] = useState<RangeKey>('month')
  const { from, to } = useMemo(() => rangeDates(range), [range])

  const report = useQuery({
    queryKey: ['attendance', from, to],
    queryFn: () => api<AttendanceReport>(`/api/attendance?from=${from}&to=${to}`),
  })

  const days = useMemo(
    () => [...(report.data?.days ?? [])].filter((d) => d.status !== 'RestDay' && d.status !== 'NoSchedule').sort((a, b) => b.date.localeCompare(a.date)),
    [report.data],
  )
  const stats = attendanceStats(report.data?.days ?? [])

  return (
    <Page refreshControl={<RefreshControl refreshing={report.isRefetching} onRefresh={() => void report.refetch()} tintColor="#fff" />}>
      <Hero eyebrow="MI ASISTENCIA" title="Historial de asistencia" subtitle="Tu puntualidad, tus horas y cada día de tu historial." />
      <Chips options={ranges.map((key) => ({ key, label: rangeLabels[key] }))} value={range} onChange={setRange} />

      {report.isLoading ? (
        <ActivityIndicator color="#fff" style={{ marginTop: 40 }} />
      ) : report.isError ? (
        <ErrorText message={report.error instanceof ApiError ? report.error.message : 'No se pudo cargar el historial.'} />
      ) : (
        <>
          <GlassCard glow="rgba(34,211,238,0.5)" style={{ flexDirection: 'row', alignItems: 'center', gap: 18 }}>
            <Donut
              size={116}
              stroke={13}
              segments={[
                { value: stats.onTime, color: colors.success },
                { value: stats.late, color: colors.warning },
                { value: stats.absent, color: colors.danger },
              ]}
            >
              <Text style={{ color: '#fff', fontSize: 24, fontWeight: '800' }}>{stats.total}</Text>
              <Text style={{ color: colors.muted, fontSize: 10, fontWeight: '700' }}>DÍAS LABORALES</Text>
            </Donut>
            <View style={{ flex: 1, gap: 8 }}>
              {[
                { label: 'Puntual', value: stats.onTime, color: colors.success },
                { label: 'Retardo', value: stats.late, color: colors.warning },
                { label: 'Falta', value: stats.absent, color: colors.danger },
              ].map((row) => (
                <View key={row.label} style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
                  <View style={{ width: 10, height: 10, borderRadius: 5, backgroundColor: row.color }} />
                  <Text style={{ color: colors.muted, flex: 1 }}>{row.label}</Text>
                  <Text style={{ color: colors.text, fontWeight: '800' }}>{row.value}</Text>
                </View>
              ))}
            </View>
          </GlassCard>

          <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 10 }}>
            <StatCard icon="trending-up" label="Puntualidad" value={stats.punctuality === null ? '—' : `${stats.punctuality}%`} sub={`${stats.onTime} de ${stats.total} días`} tint={colors.success} />
            <StatCard icon="checkmark-done" label="Asistencia" value={stats.attendance === null ? '—' : `${stats.attendance}%`} sub={`${stats.absent} faltas · ${stats.late} retardos`} tint={colors.warning} />
            <StatCard icon="time" label="Horas trabajadas" value={duration(stats.worked)} tint={colors.primary} />
            <StatCard icon="flame" label="Racha puntual" value={`${stats.streak} d`} sub="Días puntuales seguidos" tint={colors.violet} />
            <StatCard icon="enter" label="Entrada promedio" value={stats.averageEntry ?? '—'} sub="Hora habitual de llegada" tint={colors.accent} />
            <StatCard icon="timer" label="Retardo acumulado" value={duration(stats.lateMinutes)} tint={colors.danger} />
          </View>

          <SectionTitle>Día por día</SectionTitle>
          {days.length === 0 ? (
            <GlassCard>
              <Empty icon="calendar-outline" title="Sin registros" hint="No hay días laborales en este periodo." />
            </GlassCard>
          ) : (
            days.map((d) => <DayRow key={d.date} day={d} />)
          )}
        </>
      )}
    </Page>
  )
}
