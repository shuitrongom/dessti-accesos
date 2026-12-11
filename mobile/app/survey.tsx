import { useQuery, useQueryClient } from '@tanstack/react-query'
import * as Haptics from 'expo-haptics'
import { router, useLocalSearchParams } from 'expo-router'
import { useMemo, useState } from 'react'
import { ActivityIndicator, Alert, Pressable, Text, View } from 'react-native'
import { ApiError } from '../src/api/client'
import { getSurveyForm, submitSurvey } from '../src/api/hr'
import { ErrorText, GlassCard, Icon, Page, PrimaryButton, SectionTitle } from '../src/ui/components'
import { colors } from '../src/ui/theme'

function Choice({ label, selected, onPress }: { label: string; selected: boolean; onPress: () => void }) {
  return (
    <Pressable
      onPress={onPress}
      style={{
        paddingHorizontal: 12,
        paddingVertical: 8,
        borderRadius: 10,
        backgroundColor: selected ? colors.primary : 'rgba(255,255,255,0.07)',
        borderWidth: 1,
        borderColor: selected ? colors.primary : colors.cardBorder,
      }}
    >
      <Text style={{ color: selected ? '#fff' : colors.muted, fontSize: 13, fontWeight: '700' }}>{label}</Text>
    </Pressable>
  )
}

function YesNo({ label, value, onChange }: { label: string; value: boolean | null; onChange: (v: boolean) => void }) {
  return (
    <GlassCard style={{ gap: 10 }}>
      <Text style={{ color: colors.text, fontSize: 14 }}>{label}</Text>
      <View style={{ flexDirection: 'row', gap: 8 }}>
        <Choice label="Sí" selected={value === true} onPress={() => onChange(true)} />
        <Choice label="No" selected={value === false} onPress={() => onChange(false)} />
      </View>
    </GlassCard>
  )
}

/** Cuestionario NOM-035 (Guías I, II o III). Las respuestas son confidenciales y se analizan de forma agregada. */
export default function SurveyScreen() {
  const { id } = useLocalSearchParams<{ id: string }>()
  const client = useQueryClient()
  const form = useQuery({ queryKey: ['hr', 'survey', id], queryFn: () => getSurveyForm(id), enabled: !!id })
  const [yesNo, setYesNo] = useState<Record<number, boolean>>({})
  const [options, setOptions] = useState<Record<number, number>>({})
  const [servesCustomers, setServesCustomers] = useState<boolean | null>(null)
  const [isSupervisor, setIsSupervisor] = useState<boolean | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const data = form.data

  const visibleItems = useMemo(() => {
    if (!data) return []
    if (data.guide === 'I') {
      const anyEvent = [1, 2, 3, 4, 5, 6].some((n) => yesNo[n])
      return data.items.filter((i) => i.number <= 6 || anyEvent)
    }
    return data.items.filter((i) => (i.condition === 'Customers' ? servesCustomers === true : i.condition === 'Supervisor' ? isSupervisor === true : true))
  }, [data, yesNo, servesCustomers, isSupervisor])

  if (!data) {
    return (
      <Page>
        <View style={{ paddingTop: 80, alignItems: 'center', gap: 12 }}>
          {form.error ? <ErrorText message={form.error instanceof ApiError ? form.error.message : 'No se pudo cargar el cuestionario.'} /> : <ActivityIndicator color="#fff" />}
          {form.error ? <PrimaryButton label="Regresar" variant="ghost" onPress={() => router.back()} /> : null}
        </View>
      </Page>
    )
  }

  const isGuideI = data.guide === 'I'
  const answered = visibleItems.filter((i) => (isGuideI ? yesNo[i.number] !== undefined : options[i.number] !== undefined)).length
  const complete = answered === visibleItems.length && (isGuideI || (servesCustomers !== null && isSupervisor !== null))
  const sections = visibleItems.reduce<Record<string, typeof visibleItems>>((acc, item) => {
    ;(acc[item.section] ??= []).push(item)
    return acc
  }, {})

  const send = async () => {
    setError(null)
    setBusy(true)
    try {
      await submitSurvey(
        id,
        isGuideI
          ? { yesNo: visibleItems.map((i) => yesNo[i.number] ?? false), options: null, servesCustomers: false, isSupervisor: false }
          : { yesNo: null, options, servesCustomers: servesCustomers ?? false, isSupervisor: isSupervisor ?? false },
      )
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
      void client.invalidateQueries({ queryKey: ['hr'] })
      Alert.alert('Gracias', 'Tus respuestas son confidenciales.', [{ text: 'Listo', onPress: () => router.back() }])
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'No se pudo enviar. Revisa tu conexión.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Page>
      <Pressable onPress={() => router.back()} hitSlop={12} style={{ flexDirection: 'row', alignItems: 'center', gap: 4 }}>
        <Icon name="chevron-back" size={22} color={colors.accent} />
        <Text style={{ color: colors.accent, fontWeight: '700' }}>Cuestionarios</Text>
      </Pressable>
      <Text style={{ color: colors.text, fontSize: 22, fontWeight: '800' }}>{data.title}</Text>
      <View style={{ flexDirection: 'row', gap: 8, alignItems: 'flex-start' }}>
        <Icon name="lock-closed-outline" size={16} color={colors.accent} />
        <Text style={{ color: colors.muted, fontSize: 13, lineHeight: 19, flex: 1 }}>
          No hay respuestas correctas o incorrectas. Considera los dos últimos meses y contesta con sinceridad. Tus respuestas se analizan de forma agregada.
        </Text>
      </View>

      {!isGuideI ? (
        <>
          <YesNo label="En mi trabajo debo brindar servicio a clientes o usuarios" value={servesCustomers} onChange={setServesCustomers} />
          <YesNo label="Soy jefe de otros trabajadores" value={isSupervisor} onChange={setIsSupervisor} />
        </>
      ) : null}

      {Object.entries(sections).map(([section, items]) => (
        <View key={section} style={{ gap: 10 }}>
          <SectionTitle>{section}</SectionTitle>
          {items.map((item) => (
            <GlassCard key={item.number} style={{ gap: 10 }}>
              <Text style={{ color: colors.text, fontSize: 14, lineHeight: 20 }}>
                <Text style={{ color: colors.faint, fontWeight: '800' }}>{item.number}. </Text>
                {item.text}
              </Text>
              <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 6 }}>
                {data.scale.map((label, index) => (
                  <Choice
                    key={label}
                    label={label}
                    selected={isGuideI ? yesNo[item.number] === (index === 0) : options[item.number] === index}
                    onPress={() => {
                      void Haptics.selectionAsync()
                      if (isGuideI) setYesNo((s) => ({ ...s, [item.number]: index === 0 }))
                      else setOptions((s) => ({ ...s, [item.number]: index }))
                    }}
                  />
                ))}
              </View>
            </GlassCard>
          ))}
        </View>
      ))}

      <ErrorText message={error} />
      <Text style={{ color: colors.muted, textAlign: 'center', fontSize: 13 }}>
        {answered} de {visibleItems.length} respondidas
      </Text>
      <PrimaryButton label="Enviar respuestas" icon="send-outline" loading={busy} disabled={!complete} onPress={() => void send()} />
    </Page>
  )
}
