import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { router } from 'expo-router'
import { useState } from 'react'
import { Pressable, RefreshControl, Text, View } from 'react-native'
import { ApiError } from '../src/api/client'
import { acknowledge, getCommunications, getMyFile, getSurveys, hrKeys } from '../src/api/hr'
import { Chips, Empty, ErrorText, GlassCard, Hero, Icon, Page, Pill, PrimaryButton, SectionTitle } from '../src/ui/components'
import { colors } from '../src/ui/theme'

type Tab = 'news' | 'surveys' | 'file'

const docStatus = {
  NoExpiry: { label: 'Sin vencimiento', color: colors.muted },
  Valid: { label: 'Vigente', color: colors.success },
  ExpiringSoon: { label: 'Por vencer', color: colors.warning },
  Expired: { label: 'Vencido', color: colors.danger },
} as const

const fmt = (iso: string) => new Date(iso).toLocaleDateString('es-MX', { day: 'numeric', month: 'short', year: 'numeric' })

/** Recursos Humanos para el empleado: comunicados, cuestionarios NOM-035 y su expediente. */
export default function HrScreen() {
  const client = useQueryClient()
  const [tab, setTab] = useState<Tab>('news')
  const news = useQuery({ queryKey: hrKeys.communications, queryFn: getCommunications })
  const surveys = useQuery({ queryKey: hrKeys.surveys, queryFn: getSurveys })
  const file = useQuery({ queryKey: hrKeys.myFile, queryFn: getMyFile, enabled: tab === 'file' })
  const ack = useMutation({
    mutationFn: acknowledge,
    onSuccess: () => void client.invalidateQueries({ queryKey: hrKeys.communications }),
  })

  const refreshing = news.isRefetching || surveys.isRefetching || file.isRefetching
  const refresh = () => {
    void news.refetch()
    void surveys.refetch()
    if (tab === 'file') void file.refetch()
  }

  const pendingSurveys = (surveys.data ?? []).filter((s) => s.status === 'Open' && !s.answeredByMe).length
  const unread = (news.data ?? []).filter((c) => !c.readByMe && !c.archived).length

  return (
    <Page refreshControl={<RefreshControl refreshing={refreshing} onRefresh={refresh} tintColor="#fff" />}>
      <Pressable onPress={() => router.back()} hitSlop={12} style={{ flexDirection: 'row', alignItems: 'center', gap: 4 }}>
        <Icon name="chevron-back" size={22} color={colors.accent} />
        <Text style={{ color: colors.accent, fontWeight: '700' }}>Perfil</Text>
      </Pressable>
      <Hero eyebrow="Recursos Humanos" title="Mi espacio" subtitle="Comunicados, cuestionarios y tu expediente." />
      <Chips<Tab>
        options={[
          { key: 'news', label: unread ? `Comunicados (${unread})` : 'Comunicados' },
          { key: 'surveys', label: pendingSurveys ? `Cuestionarios (${pendingSurveys})` : 'Cuestionarios' },
          { key: 'file', label: 'Expediente' },
        ]}
        value={tab}
        onChange={setTab}
      />

      {tab === 'news' ? (
        news.data?.length ? (
          news.data.map((c) => (
            <GlassCard key={c.id} style={{ gap: 8 }} glow={!c.readByMe ? colors.accent : undefined}>
              <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
                <Text style={{ color: colors.text, fontSize: 16, fontWeight: '800', flex: 1 }}>{c.title}</Text>
                {c.readByMe ? <Pill label="Leído" color={colors.success} /> : <Pill label="Nuevo" color={colors.accent} />}
              </View>
              <Text style={{ color: colors.muted, fontSize: 12 }}>{fmt(c.publishedAtUtc)}</Text>
              <Text style={{ color: colors.text, fontSize: 14, lineHeight: 21 }}>{c.body}</Text>
              {!c.readByMe ? (
                <PrimaryButton
                  label={c.requiresAcknowledgement ? 'Confirmo que lo leí' : 'Marcar como leído'}
                  icon="checkmark-done-outline"
                  variant={c.requiresAcknowledgement ? undefined : 'ghost'}
                  loading={ack.isPending && ack.variables === c.id}
                  onPress={() => ack.mutate(c.id)}
                />
              ) : null}
            </GlassCard>
          ))
        ) : (
          <Empty icon="megaphone-outline" title={news.isLoading ? 'Cargando…' : 'Sin comunicados'} hint="Aquí verás los avisos de tu empresa." />
        )
      ) : null}
      {tab === 'news' ? <ErrorText message={ack.error instanceof ApiError ? ack.error.message : ack.error ? 'No se pudo confirmar.' : null} /> : null}

      {tab === 'surveys' ? (
        surveys.data?.length ? (
          surveys.data.map((s) => {
            const canAnswer = s.status === 'Open' && !s.answeredByMe
            return (
              <Pressable key={s.id} disabled={!canAnswer} onPress={() => router.push(`/survey?id=${s.id}`)}>
                <GlassCard style={{ flexDirection: 'row', alignItems: 'center', gap: 12 }}>
                  <Icon name="clipboard-outline" size={24} color={colors.accent} />
                  <View style={{ flex: 1, gap: 2 }}>
                    <Text style={{ color: colors.text, fontSize: 15, fontWeight: '700' }}>{s.title}</Text>
                    <Text style={{ color: colors.muted, fontSize: 12 }}>NOM-035 · Guía {s.guide}</Text>
                  </View>
                  {s.answeredByMe ? (
                    <Pill label="Respondido" color={colors.success} />
                  ) : s.status === 'Closed' ? (
                    <Pill label="Cerrado" color={colors.muted} />
                  ) : (
                    <Icon name="chevron-forward" size={20} color={colors.accent} />
                  )}
                </GlassCard>
              </Pressable>
            )
          })
        ) : (
          <Empty icon="clipboard-outline" title={surveys.isLoading ? 'Cargando…' : 'Sin cuestionarios'} hint="Cuando RH abra uno, aparecerá aquí." />
        )
      ) : null}

      {tab === 'file' ? (
        file.data ? (
          <>
            <GlassCard style={{ gap: 8 }}>
              <Text style={{ color: colors.text, fontSize: 18, fontWeight: '800' }}>{file.data.fullName}</Text>
              <Text style={{ color: colors.muted }}>
                No. {file.data.employeeNumber}
                {file.data.jobTitle ? ` · ${file.data.jobTitle}` : ''}
                {file.data.department ? ` · ${file.data.department}` : ''}
              </Text>
              <Text style={{ color: colors.muted }}>
                Ingreso: {fmt(file.data.hiredOn)} · {file.data.seniorityYears} {file.data.seniorityYears === 1 ? 'año' : 'años'} de antigüedad
              </Text>
              {file.data.profile.curp ? <Text style={{ color: colors.text }}>CURP: {file.data.profile.curp}</Text> : null}
              {file.data.profile.nss ? <Text style={{ color: colors.text }}>NSS: {file.data.profile.nss}</Text> : null}
            </GlassCard>
            <SectionTitle>Documentos</SectionTitle>
            {file.data.documents.length ? (
              <GlassCard style={{ gap: 12 }}>
                {file.data.documents.map((d) => (
                  <View key={d.id} style={{ flexDirection: 'row', alignItems: 'center', gap: 10 }}>
                    <Icon name="document-outline" size={18} color={colors.accent} />
                    <View style={{ flex: 1 }}>
                      <Text style={{ color: colors.text, fontSize: 14 }} numberOfLines={1}>
                        {d.fileName}
                      </Text>
                      {d.expiresOn ? <Text style={{ color: colors.muted, fontSize: 12 }}>Vence {fmt(d.expiresOn)}</Text> : null}
                    </View>
                    <Pill label={docStatus[d.status].label} color={docStatus[d.status].color} />
                  </View>
                ))}
              </GlassCard>
            ) : (
              <Empty icon="folder-open-outline" title="Sin documentos" />
            )}
            <SectionTitle>Capacitaciones</SectionTitle>
            {file.data.trainings.length ? (
              <GlassCard style={{ gap: 12 }}>
                {file.data.trainings.map((t) => (
                  <View key={t.id} style={{ flexDirection: 'row', alignItems: 'center', gap: 10 }}>
                    <Icon name="school-outline" size={18} color={colors.accent} />
                    <View style={{ flex: 1 }}>
                      <Text style={{ color: colors.text, fontSize: 14 }}>{t.course}</Text>
                      <Text style={{ color: colors.muted, fontSize: 12 }}>
                        {t.hours} h · {fmt(t.completedOn)}
                      </Text>
                    </View>
                    {t.hasDc3 ? <Pill label="DC-3" color={colors.success} /> : null}
                  </View>
                ))}
              </GlassCard>
            ) : (
              <Empty icon="school-outline" title="Sin capacitaciones" />
            )}
          </>
        ) : (
          <Empty
            icon="person-outline"
            title={file.isLoading ? 'Cargando…' : 'Expediente no disponible'}
            hint={file.error instanceof ApiError ? file.error.message : undefined}
          />
        )
      ) : null}
    </Page>
  )
}
