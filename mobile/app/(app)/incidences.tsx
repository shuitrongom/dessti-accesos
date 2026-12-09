import DateTimePicker, { type DateTimePickerEvent } from '@react-native-community/datetimepicker'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import * as Haptics from 'expo-haptics'
import { useState } from 'react'
import { ActivityIndicator, Alert, KeyboardAvoidingView, Modal, Platform, Pressable, RefreshControl, ScrollView, Text, TextInput, View } from 'react-native'
import { useSafeAreaInsets } from 'react-native-safe-area-context'
import { api, ApiError } from '../../src/api/client'
import type { AccessKind, CreateIncidenceInput, Incidence, IncidenceStatus, IncidenceType, Paged, VacationBalance } from '../../src/api/types'
import { parseIso, toIso } from '../../src/lib/format'
import { Chips, Empty, ErrorText, GlassCard, Hero, Icon, Page, Pill, PrimaryButton, Ring, SectionTitle } from '../../src/ui/components'
import { colors, kindLabels } from '../../src/ui/theme'

const typeLabels: Record<IncidenceType, string> = {
  MissedPunch: 'Olvido de checada',
  Permission: 'Permiso',
  Vacation: 'Vacaciones',
  SickLeave: 'Incapacidad',
  AbsenceJustification: 'Justificar falta',
  OvertimeAuthorization: 'Tiempo extra',
}

const typeIcons = {
  MissedPunch: 'finger-print-outline',
  Permission: 'hand-left-outline',
  Vacation: 'sunny-outline',
  SickLeave: 'medkit-outline',
  AbsenceJustification: 'document-attach-outline',
  OvertimeAuthorization: 'alarm-outline',
} as const

const statusLabels: Record<IncidenceStatus, { label: string; color: string }> = {
  Pending: { label: 'Pendiente', color: colors.warning },
  Approved: { label: 'Aprobada', color: colors.success },
  Rejected: { label: 'Rechazada', color: colors.danger },
  Cancelled: { label: 'Cancelada', color: colors.muted },
}

const requestable: IncidenceType[] = ['MissedPunch', 'Permission', 'Vacation', 'SickLeave', 'AbsenceJustification']
const punchKinds: AccessKind[] = ['CheckIn', 'MealStart', 'MealEnd', 'CheckOut']
const two = (n: number) => String(n).padStart(2, '0')

function dateLabel(iso: string): string {
  return parseIso(iso).toLocaleDateString('es-MX', { day: 'numeric', month: 'short', year: 'numeric' })
}

function IncidenceCard({ item, onCancel }: { item: Incidence; onCancel: (id: string) => void }) {
  const status = statusLabels[item.status]
  const range = item.fromDate === item.toDate ? dateLabel(item.fromDate) : `${dateLabel(item.fromDate)} – ${dateLabel(item.toDate)}`
  return (
    <GlassCard style={{ gap: 8, padding: 14 }}>
      <View style={{ flexDirection: 'row', alignItems: 'center', gap: 12 }}>
        <View style={{ width: 40, height: 40, borderRadius: 13, backgroundColor: 'rgba(76,125,255,0.2)', alignItems: 'center', justifyContent: 'center' }}>
          <Icon name={typeIcons[item.type]} size={20} color={colors.accent} />
        </View>
        <View style={{ flex: 1 }}>
          <Text style={{ color: colors.text, fontWeight: '800', fontSize: 15 }}>{typeLabels[item.type]}</Text>
          <Text style={{ color: colors.muted, fontSize: 12 }}>{range}</Text>
        </View>
        <Pill label={status.label} color={status.color} />
      </View>
      {item.punchKind && item.punchTime ? (
        <Text style={{ color: colors.muted, fontSize: 13 }}>
          {kindLabels[item.punchKind]} a las {item.punchTime.slice(0, 5)}
        </Text>
      ) : null}
      <Text style={{ color: colors.text, fontSize: 13 }}>{item.reason}</Text>
      {item.reviewComment ? (
        <Text style={{ color: colors.muted, fontSize: 12, fontStyle: 'italic' }}>
          {item.reviewedByName ? `${item.reviewedByName}: ` : ''}
          {item.reviewComment}
        </Text>
      ) : null}
      {item.canCancel ? <PrimaryButton label="Cancelar solicitud" variant="ghost" onPress={() => onCancel(item.id)} /> : null}
    </GlassCard>
  )
}

function NewRequestModal({ visible, onClose }: { visible: boolean; onClose: () => void }) {
  const insets = useSafeAreaInsets()
  const client = useQueryClient()
  const [type, setType] = useState<IncidenceType>('MissedPunch')
  const [from, setFrom] = useState(new Date())
  const [to, setTo] = useState(new Date())
  const [punchKind, setPunchKind] = useState<AccessKind>('CheckOut')
  const [time, setTime] = useState(() => {
    const d = new Date()
    d.setHours(18, 0, 0, 0)
    return d
  })
  const [reason, setReason] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [picker, setPicker] = useState<'from' | 'to' | 'time' | null>(null)

  const single = type === 'MissedPunch'

  const create = useMutation({
    mutationFn: (input: CreateIncidenceInput) => api<Incidence>('/api/incidences', { method: 'POST', body: input }),
    onSuccess: async () => {
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
      await client.invalidateQueries({ queryKey: ['incidences'] })
      setReason('')
      setError(null)
      onClose()
    },
    onError: (e) => setError(e instanceof ApiError ? e.message : 'No se pudo enviar la solicitud.'),
  })

  const submit = () => {
    setError(null)
    create.mutate({
      employeeId: null,
      type,
      fromDate: toIso(from),
      toDate: single ? toIso(from) : toIso(to < from ? from : to),
      reason: reason.trim(),
      punchKind: single ? punchKind : null,
      punchTime: single ? `${two(time.getHours())}:${two(time.getMinutes())}:00` : null,
      minutes: null,
    })
  }

  const onPick = (event: DateTimePickerEvent, value?: Date) => {
    if (Platform.OS === 'android') setPicker(null)
    if (event.type === 'dismissed' || !value) return
    if (picker === 'from') setFrom(value)
    else if (picker === 'to') setTo(value)
    else if (picker === 'time') setTime(value)
  }

  const fieldStyle = {
    height: 50,
    borderRadius: 14,
    backgroundColor: 'rgba(5,11,34,0.6)',
    borderColor: colors.cardBorder,
    borderWidth: 1,
    paddingHorizontal: 14,
    justifyContent: 'center' as const,
  }

  return (
    <Modal visible={visible} animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <KeyboardAvoidingView style={{ flex: 1, backgroundColor: '#07102F' }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
        <ScrollView contentContainerStyle={{ padding: 20, paddingBottom: insets.bottom + 30, gap: 14 }} keyboardShouldPersistTaps="handled">
          <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' }}>
            <Text style={{ color: colors.text, fontSize: 22, fontWeight: '800' }}>Nueva solicitud</Text>
            <Pressable onPress={onClose} hitSlop={12}>
              <Icon name="close-circle" size={28} color={colors.muted} />
            </Pressable>
          </View>

          <SectionTitle>Tipo</SectionTitle>
          <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 8 }}>
            {requestable.map((t) => {
              const active = t === type
              return (
                <Pressable
                  key={t}
                  onPress={() => setType(t)}
                  style={{
                    flexDirection: 'row',
                    alignItems: 'center',
                    gap: 6,
                    paddingHorizontal: 12,
                    height: 40,
                    borderRadius: 20,
                    backgroundColor: active ? colors.primaryDark : colors.card,
                    borderColor: active ? '#7FA2FF' : colors.cardBorder,
                    borderWidth: 1,
                  }}
                >
                  <Icon name={typeIcons[t]} size={16} color={active ? '#fff' : colors.muted} />
                  <Text style={{ color: active ? '#fff' : colors.muted, fontWeight: '700', fontSize: 13 }}>{typeLabels[t]}</Text>
                </Pressable>
              )
            })}
          </View>

          {single ? (
            <>
              <SectionTitle>Movimiento que olvidaste</SectionTitle>
              <Chips options={punchKinds.map((k) => ({ key: k, label: kindLabels[k] }))} value={punchKind} onChange={setPunchKind} />
            </>
          ) : null}

          <SectionTitle>{single ? 'Día y hora real' : 'Fechas'}</SectionTitle>
          <View style={{ flexDirection: 'row', gap: 10 }}>
            <Pressable style={[fieldStyle, { flex: 1 }]} onPress={() => setPicker('from')}>
              <Text style={{ color: colors.faint, fontSize: 10, fontWeight: '800' }}>{single ? 'DÍA' : 'DESDE'}</Text>
              <Text style={{ color: colors.text, fontSize: 15, fontWeight: '600' }}>{dateLabel(toIso(from))}</Text>
            </Pressable>
            {single ? (
              <Pressable style={[fieldStyle, { flex: 1 }]} onPress={() => setPicker('time')}>
                <Text style={{ color: colors.faint, fontSize: 10, fontWeight: '800' }}>HORA</Text>
                <Text style={{ color: colors.text, fontSize: 15, fontWeight: '600' }}>
                  {two(time.getHours())}:{two(time.getMinutes())}
                </Text>
              </Pressable>
            ) : (
              <Pressable style={[fieldStyle, { flex: 1 }]} onPress={() => setPicker('to')}>
                <Text style={{ color: colors.faint, fontSize: 10, fontWeight: '800' }}>HASTA</Text>
                <Text style={{ color: colors.text, fontSize: 15, fontWeight: '600' }}>{dateLabel(toIso(to))}</Text>
              </Pressable>
            )}
          </View>

          {picker ? (
            <DateTimePicker
              value={picker === 'from' ? from : picker === 'to' ? to : time}
              mode={picker === 'time' ? 'time' : 'date'}
              display={Platform.OS === 'ios' ? 'spinner' : 'default'}
              themeVariant="dark"
              onChange={onPick}
            />
          ) : null}
          {picker && Platform.OS === 'ios' ? <PrimaryButton label="Listo" variant="ghost" onPress={() => setPicker(null)} /> : null}

          <SectionTitle>Motivo</SectionTitle>
          <TextInput
            value={reason}
            onChangeText={setReason}
            placeholder="Explica brevemente tu solicitud"
            placeholderTextColor="#6B7BB0"
            multiline
            maxLength={500}
            style={[fieldStyle, { height: 100, paddingTop: 12, color: colors.text, fontSize: 15, textAlignVertical: 'top' }]}
          />

          <ErrorText message={error} />
          <PrimaryButton label="Enviar solicitud" icon="paper-plane-outline" onPress={submit} loading={create.isPending} disabled={reason.trim().length < 5} />
        </ScrollView>
      </KeyboardAvoidingView>
    </Modal>
  )
}

export default function IncidencesScreen() {
  const client = useQueryClient()
  const [open, setOpen] = useState(false)
  const [status, setStatus] = useState<IncidenceStatus | 'all'>('all')

  const balance = useQuery({ queryKey: ['incidences', 'vacations'], queryFn: () => api<VacationBalance>('/api/incidences/vacation-balance') })
  const list = useQuery({
    queryKey: ['incidences', 'list', status],
    queryFn: () => api<Paged<Incidence>>(`/api/incidences?page=1&pageSize=50${status === 'all' ? '' : `&status=${status}`}`),
  })

  const cancel = useMutation({
    mutationFn: (id: string) => api<Incidence>(`/api/incidences/${id}/cancel`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['incidences'] }),
    onError: (e) => Alert.alert('No se pudo cancelar', e instanceof ApiError ? e.message : 'Intenta de nuevo.'),
  })

  const askCancel = (id: string) =>
    Alert.alert('Cancelar solicitud', '¿Seguro que quieres cancelarla?', [
      { text: 'No', style: 'cancel' },
      { text: 'Sí, cancelar', style: 'destructive', onPress: () => cancel.mutate(id) },
    ])

  const b = balance.data
  const used = b ? b.used + b.pending : 0
  const progress = b && b.entitled > 0 ? used / b.entitled : 0

  return (
    <>
      <Page
        refreshControl={
          <RefreshControl
            refreshing={list.isRefetching}
            onRefresh={() => {
              void list.refetch()
              void balance.refetch()
            }}
            tintColor="#fff"
          />
        }
      >
        <Hero
          eyebrow="SOLICITUDES"
          title="Incidencias"
          subtitle="Pide permisos, vacaciones o corrige un olvido de checada."
          right={
            <Pressable onPress={() => setOpen(true)} style={{ width: 46, height: 46, borderRadius: 23, backgroundColor: '#fff', alignItems: 'center', justifyContent: 'center' }}>
              <Icon name="add" size={28} color="#1B3A9E" />
            </Pressable>
          }
        />

        <GlassCard glow="rgba(52,211,153,0.5)" style={{ flexDirection: 'row', alignItems: 'center', gap: 16 }}>
          <Ring size={92} stroke={9} progress={progress} from="#34D399" to="#22D3EE">
            <Icon name="sunny" size={26} color={colors.success} />
          </Ring>
          <View style={{ flex: 1, gap: 4 }}>
            <Text style={{ color: colors.text, fontWeight: '800', fontSize: 16 }}>Tus vacaciones</Text>
            {balance.isLoading ? (
              <ActivityIndicator color="#fff" />
            ) : b ? (
              <View style={{ flexDirection: 'row', gap: 14 }}>
                {[
                  { label: 'Disponibles', value: b.available, color: colors.success },
                  { label: 'Usados', value: b.used, color: colors.primary },
                  { label: 'En trámite', value: b.pending, color: colors.warning },
                ].map((x) => (
                  <View key={x.label}>
                    <Text style={{ color: x.color, fontSize: 22, fontWeight: '800' }}>{x.value}</Text>
                    <Text style={{ color: colors.faint, fontSize: 10, fontWeight: '700', textTransform: 'uppercase' }}>{x.label}</Text>
                  </View>
                ))}
              </View>
            ) : (
              <Text style={{ color: colors.muted, fontSize: 13 }}>Aún no generas vacaciones.</Text>
            )}
          </View>
        </GlassCard>

        <Chips
          options={[
            { key: 'all' as const, label: 'Todas' },
            { key: 'Pending' as const, label: 'Pendientes' },
            { key: 'Approved' as const, label: 'Aprobadas' },
            { key: 'Rejected' as const, label: 'Rechazadas' },
          ]}
          value={status}
          onChange={setStatus}
        />

        {list.isLoading ? (
          <ActivityIndicator color="#fff" style={{ marginTop: 30 }} />
        ) : list.isError ? (
          <ErrorText message={list.error instanceof ApiError ? list.error.message : 'No se pudieron cargar tus solicitudes.'} />
        ) : list.data && list.data.items.length > 0 ? (
          list.data.items.map((item) => <IncidenceCard key={item.id} item={item} onCancel={askCancel} />)
        ) : (
          <GlassCard>
            <Empty icon="document-text-outline" title="Sin solicitudes" hint="Aquí aparecerán tus permisos, vacaciones y correcciones." />
          </GlassCard>
        )}
      </Page>
      <NewRequestModal visible={open} onClose={() => setOpen(false)} />
    </>
  )
}
