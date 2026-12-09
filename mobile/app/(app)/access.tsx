import { useQuery } from '@tanstack/react-query'
import { useMemo, useState } from 'react'
import { ActivityIndicator, RefreshControl, Text, View } from 'react-native'
import { api, ApiError } from '../../src/api/client'
import type { AccessHistory, AccessMovement } from '../../src/api/types'
import { capitalize, hhmm, parseIso, rangeDates, rangeLabels, type RangeKey } from '../../src/lib/format'
import { Chips, Empty, ErrorText, GlassCard, Hero, Icon, Page, Pill, SectionTitle, StatCard } from '../../src/ui/components'
import { colors, kindIcons, kindLabels } from '../../src/ui/theme'

const ranges: RangeKey[] = ['today', '7d', 'month', 'prev', '3m']

const rejectionLabels: Record<string, string> = {
  OutsideGeofence: 'Fuera de la zona de trabajo',
  LocationRequired: 'Se requiere ubicación',
  InvalidSequence: 'Movimiento fuera de orden',
  LowAccuracy: 'GPS con poca precisión',
  UnapprovedDevice: 'Dispositivo no autorizado',
  InvalidKioskCode: 'Código de kiosco inválido',
}

function MovementRow({ m }: { m: AccessMovement }) {
  const rejected = m.outcome === 'Rejected'
  const tint = rejected ? colors.danger : m.withinGeofence === false ? colors.warning : colors.success
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', gap: 12, paddingVertical: 10 }}>
      <View style={{ width: 38, height: 38, borderRadius: 12, backgroundColor: `${tint}26`, alignItems: 'center', justifyContent: 'center' }}>
        <Icon name={kindIcons[m.kind]} size={19} color={tint} />
      </View>
      <View style={{ flex: 1 }}>
        <Text style={{ color: colors.text, fontWeight: '700', fontSize: 15 }}>{kindLabels[m.kind]}</Text>
        <Text style={{ color: rejected ? colors.danger : m.withinGeofence === false ? colors.warning : colors.muted, fontSize: 12 }}>
          {rejected ? (rejectionLabels[m.rejectionReason ?? ''] ?? 'Rechazado') : m.withinGeofence === false ? 'Fuera de zona' : 'Aceptado'}
          {m.distanceMeters !== null && m.withinGeofence === false ? ` · a ${Math.round(m.distanceMeters)} m` : ''}
        </Text>
      </View>
      <Text style={{ color: colors.text, fontWeight: '800', fontSize: 16, fontVariant: ['tabular-nums'] }}>{hhmm(m.occurredAtUtc)}</Text>
    </View>
  )
}

export default function AccessScreen() {
  const [range, setRange] = useState<RangeKey>('7d')
  const { from, to } = useMemo(() => rangeDates(range), [range])

  const history = useQuery({
    queryKey: ['access-history', from, to],
    queryFn: () => api<AccessHistory>(`/api/access/history?from=${from}&to=${to}&page=1&pageSize=100`),
  })

  const groups = useMemo(() => {
    const map = new Map<string, AccessMovement[]>()
    for (const m of history.data?.items ?? []) map.set(m.localDate, [...(map.get(m.localDate) ?? []), m])
    return [...map.entries()].sort((a, b) => b[0].localeCompare(a[0]))
  }, [history.data])

  const s = history.data?.summary

  return (
    <Page refreshControl={<RefreshControl refreshing={history.isRefetching} onRefresh={() => void history.refetch()} tintColor="#fff" />}>
      <Hero eyebrow="MIS REGISTROS" title="Historial de accesos" subtitle="Cada entrada, comida y salida, y los intentos que no procedieron." />
      <Chips options={ranges.map((key) => ({ key, label: rangeLabels[key] }))} value={range} onChange={setRange} />

      {history.isLoading ? (
        <ActivityIndicator color="#fff" style={{ marginTop: 40 }} />
      ) : history.isError ? (
        <ErrorText message={history.error instanceof ApiError ? history.error.message : 'No se pudo cargar el historial.'} />
      ) : (
        <>
          <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 10 }}>
            <StatCard icon="swap-vertical" label="Movimientos" value={String(s?.total ?? 0)} tint={colors.primary} />
            <StatCard icon="shield-checkmark" label="Aceptados" value={String(s?.accepted ?? 0)} tint={colors.success} />
            <StatCard icon="close-circle" label="Rechazados" value={String(s?.rejected ?? 0)} tint={colors.danger} />
            <StatCard icon="location" label="Fuera de zona" value={String(s?.outsideGeofence ?? 0)} tint={colors.warning} />
          </View>

          {groups.length === 0 ? (
            <GlassCard>
              <Empty icon="time-outline" title="Sin movimientos" hint="No hay registros en este periodo." />
            </GlassCard>
          ) : (
            groups.map(([date, items]) => (
              <View key={date} style={{ gap: 8 }}>
                <SectionTitle right={<Pill label={`${items.length} mov.`} color={colors.primary} />}>
                  {capitalize(parseIso(date).toLocaleDateString('es-MX', { weekday: 'long', day: 'numeric', month: 'short' }))}
                </SectionTitle>
                <GlassCard style={{ paddingVertical: 6 }}>
                  {[...items]
                    .sort((a, b) => a.occurredAtUtc.localeCompare(b.occurredAtUtc))
                    .map((m, i) => (
                      <View key={m.id} style={i > 0 ? { borderTopWidth: 1, borderTopColor: 'rgba(255,255,255,0.07)' } : undefined}>
                        <MovementRow m={m} />
                      </View>
                    ))}
                </GlassCard>
              </View>
            ))
          )}
        </>
      )}
    </Page>
  )
}
