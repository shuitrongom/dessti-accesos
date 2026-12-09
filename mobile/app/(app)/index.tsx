import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import * as Haptics from 'expo-haptics'
import { useFocusEffect } from 'expo-router'
import { useCallback, useEffect, useMemo, useState } from 'react'
import { ActivityIndicator, Pressable, RefreshControl, Text, View } from 'react-native'
import { api, ApiError } from '../../src/api/client'
import type { AccessEvent, AccessKind, AttendanceReport, RegisterAccessInput, TodayAccess } from '../../src/api/types'
import { useAuth } from '../../src/auth/AuthContext'
import { attendanceStats, duration, greeting, hhmm, longDate, rangeDates, shortTime } from '../../src/lib/format'
import { acquireFix, distanceMeters, signalQuality, useLiveLocation, type LocationState } from '../../src/lib/location'
import { faceStatusKey, uploadSelfie } from '../../src/api/face'
import { FaceCapture, type CapturedFace } from '../../src/ui/FaceCapture'
import { ErrorText, GlassCard, Hero, Icon, Notice, Page, PrimaryButton, Ring, SectionTitle, StatCard } from '../../src/ui/components'
import { colors, kindIcons, kindLabels, statusInfo } from '../../src/ui/theme'

function LocationCard({
  state,
  position,
  site,
  onRequest,
}: {
  state: LocationState
  position: { coords: { latitude: number; longitude: number; accuracy: number | null } } | null
  site: TodayAccess['site']
  onRequest: () => void
}) {
  if (state === 'checking') return null

  if (state !== 'ready') {
    const copy =
      state === 'servicesOff'
        ? { title: 'GPS apagado', text: 'Activa la ubicación del teléfono para poder registrar tu asistencia.', action: 'Abrir ajustes' }
        : state === 'blocked'
          ? { title: 'Ubicación bloqueada', text: 'Permite la ubicación a Dess-TI Accesos en Ajustes para poder registrar.', action: 'Abrir ajustes' }
          : { title: 'Falta tu permiso de ubicación', text: 'La ubicación es obligatoria para registrar entrada, comida y salida.', action: 'Permitir ubicación' }
    return (
      <View style={{ gap: 10, backgroundColor: 'rgba(248,113,113,0.1)', borderColor: 'rgba(248,113,113,0.4)', borderWidth: 1, borderRadius: 14, padding: 12 }}>
        <View style={{ flexDirection: 'row', gap: 10, alignItems: 'center' }}>
          <Icon name="location-outline" size={22} color={colors.danger} />
          <View style={{ flex: 1 }}>
            <Text style={{ color: colors.danger, fontWeight: '800' }}>{copy.title}</Text>
            <Text style={{ color: colors.muted, fontSize: 12 }}>{copy.text}</Text>
          </View>
        </View>
        <PrimaryButton label={copy.action} variant="danger" onPress={onRequest} />
      </View>
    )
  }

  const accuracy = position?.coords.accuracy ?? null
  const quality = signalQuality(accuracy)
  const qualityColor = quality.level >= 3 ? colors.success : quality.level === 2 ? colors.warning : colors.danger
  const distance = site && position ? distanceMeters(position.coords, { latitude: site.latitude, longitude: site.longitude }) : null
  const inside = distance !== null && site ? distance <= site.radiusMeters : null

  return (
    <View style={{ gap: 10, backgroundColor: 'rgba(34,211,238,0.07)', borderColor: 'rgba(34,211,238,0.25)', borderWidth: 1, borderRadius: 14, padding: 12 }}>
      <View style={{ flexDirection: 'row', alignItems: 'center', gap: 10 }}>
        <Icon name="location" size={22} color={inside === false ? colors.warning : colors.accent} />
        <View style={{ flex: 1 }}>
          <Text style={{ color: colors.text, fontWeight: '800' }}>{site ? site.name : 'Ubicación verificada'}</Text>
          <Text style={{ color: inside === false ? colors.warning : colors.muted, fontSize: 12 }}>
            {distance === null
              ? site
                ? 'Buscando tu posición…'
                : 'Tu ubicación se adjunta a cada registro.'
              : inside
                ? `Dentro de la zona (a ${Math.round(distance)} m del punto)`
                : `Estás a ${Math.round(distance)} m; el límite es ${site?.radiusMeters} m`}
          </Text>
        </View>
        <View style={{ alignItems: 'flex-end' }}>
          <Text style={{ color: qualityColor, fontSize: 12, fontWeight: '800' }}>GPS {quality.label}</Text>
          <Text style={{ color: colors.faint, fontSize: 11 }}>{accuracy === null ? '—' : `±${Math.round(accuracy)} m`}</Text>
        </View>
      </View>
      <View style={{ flexDirection: 'row', gap: 4 }}>
        {[1, 2, 3, 4].map((n) => (
          <View key={n} style={{ flex: 1, height: 4, borderRadius: 2, backgroundColor: quality.level >= n ? qualityColor : 'rgba(255,255,255,0.12)' }} />
        ))}
      </View>
    </View>
  )
}

/** Minutos trabajados hoy: suma los tramos entrada→comida y regreso→salida (o hasta ahora si sigue en jornada). */
function workedMs(events: AccessEvent[], now: number): number {
  let total = 0
  let startedAt: number | null = null
  for (const e of [...events].sort((a, b) => a.occurredAtUtc.localeCompare(b.occurredAtUtc))) {
    const t = new Date(e.occurredAtUtc).getTime()
    if (e.kind === 'CheckIn' || e.kind === 'MealEnd') startedAt = t
    else if (startedAt !== null) {
      total += t - startedAt
      startedAt = null
    }
  }
  if (startedAt !== null) total += Math.max(0, now - startedAt)
  return total
}

function useNow(): number {
  const [now, setNow] = useState(Date.now())
  useEffect(() => {
    const id = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(id)
  }, [])
  return now
}

const two = (n: number) => String(n).padStart(2, '0')

function ClockPanel({ now }: { now: number }) {
  const d = new Date(now)
  return (
    <View style={{ backgroundColor: 'rgba(5,11,34,0.55)', borderColor: 'rgba(255,255,255,0.18)', borderWidth: 1, borderRadius: 16, paddingHorizontal: 12, paddingVertical: 8, flexDirection: 'row', alignItems: 'flex-end' }}>
      <Text style={{ color: '#fff', fontSize: 28, fontWeight: '300', fontVariant: ['tabular-nums'] }}>
        {two(d.getHours())}:{two(d.getMinutes())}
      </Text>
      <Text style={{ color: colors.accent, fontSize: 13, fontWeight: '700', marginBottom: 4, marginLeft: 3, fontVariant: ['tabular-nums'] }}>{two(d.getSeconds())}</Text>
    </View>
  )
}

function stateOf(events: AccessEvent[], isHoliday: boolean, workday: boolean | undefined) {
  const last = [...events].sort((a, b) => a.occurredAtUtc.localeCompare(b.occurredAtUtc)).at(-1)?.kind
  if (last === 'CheckOut') return { title: 'Jornada completa', text: '¡Buen trabajo! Nos vemos mañana.', color: colors.success }
  if (last === 'MealStart') return { title: 'En comida', text: 'Disfruta tu comida. Registra tu regreso al volver.', color: colors.warning }
  if (last === 'CheckIn' || last === 'MealEnd') return { title: 'En jornada', text: 'Tu tiempo se está contando.', color: colors.accent }
  if (isHoliday) return { title: 'Día festivo', text: 'Hoy no hay jornada programada.', color: colors.accent }
  if (workday === false) return { title: 'Día de descanso', text: 'Hoy no tienes jornada programada.', color: colors.muted }
  return { title: 'Sin registro', text: 'Aún no registras tu entrada de hoy.', color: colors.muted }
}

export default function HomeScreen() {
  const { user } = useAuth()
  const client = useQueryClient()
  const now = useNow()
  const [message, setMessage] = useState<{ type: 'ok' | 'warn'; text: string } | null>(null)
  const [errorText, setErrorText] = useState<string | null>(null)
  const [locating, setLocating] = useState<string | null>(null)
  const [focused, setFocused] = useState(false)
  useFocusEffect(
    useCallback(() => {
      setFocused(true)
      return () => setFocused(false)
    }, []),
  )
  const live = useLiveLocation(focused)

  const [capturing, setCapturing] = useState<AccessKind | null>(null)

  // Cada movimiento (entrada, comida, regreso y salida) lleva una selfie verificada en vivo.
  const punch = (kind: AccessKind) => {
    setErrorText(null)
    setMessage(null)
    if (live.state !== 'ready') {
      void live.request()
      return
    }
    setCapturing(kind)
  }

  const today = useQuery({ queryKey: ['today'], queryFn: () => api<TodayAccess>('/api/access/today') })

  const month = useMemo(() => rangeDates('month'), [])
  const monthReport = useQuery({
    queryKey: ['attendance', 'home', month.from, month.to],
    queryFn: () => api<AttendanceReport>(`/api/attendance?from=${month.from}&to=${month.to}`),
  })

  const register = useMutation({
    mutationFn: async ({ kind, face }: { kind: AccessKind; face: CapturedFace }) => {
      // La selfie se sube mientras el GPS afina la ubicación: se ahorra tiempo al empleado.
      setLocating('Verificando selfie y ubicación…')
      const [selfie, fix] = await Promise.all([
        uploadSelfie(face.base64, face.liveness),
        acquireFix({ onProgress: (accuracy) => setLocating(`Afinando GPS… ±${Math.round(accuracy)} m`) }),
      ])
      setLocating('Registrando…')
      return api<{ withinGeofence: boolean | null }>('/api/access', {
        method: 'POST',
        body: {
          kind,
          source: 'Mobile',
          latitude: fix.latitude,
          longitude: fix.longitude,
          accuracyMeters: fix.accuracyMeters,
          locationMocked: fix.mocked,
          selfieId: selfie.id,
        } satisfies RegisterAccessInput,
      })
    },
    onSettled: () => setLocating(null),
    onSuccess: async (result, { kind }) => {
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
      const outside = result.withinGeofence === false
      setMessage({ type: outside ? 'warn' : 'ok', text: `${kindLabels[kind]} registrada${outside ? ', pero fuera de tu zona de trabajo' : ''}.` })
      await Promise.all([client.invalidateQueries({ queryKey: ['today'] }), client.invalidateQueries({ queryKey: ['attendance'] })])
    },
    onError: (e) => {
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error)
      setMessage(null)
      setErrorText(e instanceof Error && e.message ? e.message : 'No se pudo registrar. Intenta de nuevo.')
      // La selfie de referencia venció o falta: se vuelve a pedir (la pantalla de enrolamiento toma el control).
      if (e instanceof ApiError && e.code === 'face.enrollment_required') {
        void client.invalidateQueries({ queryKey: faceStatusKey })
      }
    },
  })

  const data = today.data
  const next = data?.allowedNext[0]
  const first = user?.fullName?.split(' ')[0] ?? ''
  const events = data?.events ?? []
  const worked = workedMs(events, now)
  const scheduled = data?.schedule?.isWorkday
    ? Math.max(
      60,
      (Number(data.schedule.end.slice(0, 2)) * 60 + Number(data.schedule.end.slice(3, 5)) - (Number(data.schedule.start.slice(0, 2)) * 60 + Number(data.schedule.start.slice(3, 5))) - data.schedule.mealMinutes + (data.schedule.overnight ? 1440 : 0)),
    )
    : 480
  const progress = worked / 60000 / scheduled
  const state = stateOf(events, data?.isHoliday ?? false, data?.schedule?.isWorkday)
  const stats = attendanceStats(monthReport.data?.days ?? [])

  const week = useMemo(() => {
    const days = new Map((monthReport.data?.days ?? []).map((d) => [d.date, d]))
    return Array.from({ length: 7 }).map((_, i) => {
      const d = new Date()
      d.setDate(d.getDate() - (6 - i))
      const key = `${d.getFullYear()}-${two(d.getMonth() + 1)}-${two(d.getDate())}`
      return { key, date: d, day: days.get(key) }
    })
  }, [monthReport.data])

  if (capturing) {
    return (
      <FaceCapture
        title={`Selfie: ${kindLabels[capturing].toLowerCase()}`}
        subtitle="Verificamos que eres tú"
        onCancel={() => setCapturing(null)}
        onCaptured={(face) => {
          const kind = capturing
          setCapturing(null)
          register.mutate({ kind, face })
        }}
      />
    )
  }

  const hh = Math.floor(worked / 3600000)
  const mm = Math.floor((worked % 3600000) / 60000)
  const ss = Math.floor((worked % 60000) / 1000)

  return (
    <Page
      refreshControl={
        <RefreshControl
          refreshing={today.isRefetching}
          onRefresh={() => {
            void today.refetch()
            void monthReport.refetch()
          }}
          tintColor="#fff"
        />
      }
    >
      <Hero
        eyebrow="MI REGISTRO"
        title={`${greeting()}, ${first || 'bienvenido'}`}
        subtitle={`${longDate(new Date(now))}${user?.tenantName ? ` · ${user.tenantName}` : ''}`}
        right={<ClockPanel now={now} />}
      />

      {today.isLoading ? (
        <ActivityIndicator color="#fff" style={{ marginVertical: 60 }} />
      ) : today.isError ? (
        <ErrorText message={today.error instanceof ApiError ? today.error.message : 'No se pudo cargar tu día.'} />
      ) : (
        <>
          <GlassCard glow="rgba(91,140,255,0.55)" style={{ gap: 16 }}>
            <View style={{ flexDirection: 'row', alignItems: 'center', gap: 16 }}>
              <Ring size={150} stroke={12} progress={progress}>
                <Text style={{ color: colors.muted, fontSize: 9, fontWeight: '800', letterSpacing: 1.2 }}>TIEMPO TRABAJADO</Text>
                <Text style={{ color: '#fff', fontSize: 26, fontWeight: '800', fontVariant: ['tabular-nums'], marginTop: 2 }}>
                  {two(hh)}:{two(mm)}
                  <Text style={{ color: colors.accent, fontSize: 14 }}>:{two(ss)}</Text>
                </Text>
                {data?.schedule?.isWorkday ? (
                  <Text style={{ color: colors.muted, fontSize: 11, marginTop: 2 }}>
                    {shortTime(data.schedule.start)} – {shortTime(data.schedule.end)}
                  </Text>
                ) : null}
              </Ring>
              <View style={{ flex: 1, gap: 8 }}>
                <View style={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
                  <View style={{ width: 8, height: 8, borderRadius: 4, backgroundColor: state.color }} />
                  <Text style={{ color: state.color, fontWeight: '800', fontSize: 14 }}>{state.title}</Text>
                </View>
                <Text style={{ color: colors.muted, fontSize: 13, lineHeight: 18 }}>{state.text}</Text>
                <View style={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
                  <Icon name={data?.workMode === 'Home' ? 'home-outline' : 'business-outline'} size={15} color={colors.accent} />
                  <Text style={{ color: colors.text, fontSize: 12, fontWeight: '600' }}>
                    {data?.workMode === 'Home' ? 'Hoy trabajas en casa' : data?.workMode === 'Anywhere' ? 'Hoy trabajas donde quieras' : 'Hoy trabajas en oficina'}
                  </Text>
                </View>
              </View>
            </View>

            <LocationCard state={live.state} position={live.position} site={data?.site ?? null} onRequest={() => void live.request()} />

            {next ? (
              <PrimaryButton
                label={locating ?? `Registrar ${kindLabels[next].toLowerCase()}`}
                icon={kindIcons[next]}
                variant={next === 'CheckOut' ? 'danger' : next === 'CheckIn' ? 'success' : 'primary'}
                loading={register.isPending}
                disabled={live.state !== 'ready' && live.state !== 'checking'}
                onPress={() => punch(next)}
              />
            ) : (
              <Notice tone="ok" text={data?.isHoliday ? 'Hoy es día festivo.' : events.length > 0 ? 'Registraste todos tus movimientos de hoy.' : 'No tienes movimientos disponibles hoy.'} />
            )}

            {data && data.allowedNext.length > 1 ? (
              <View style={{ flexDirection: 'row', gap: 8, flexWrap: 'wrap' }}>
                {data.allowedNext.slice(1).map((kind) => (
                  <Pressable
                    key={kind}
                    disabled={register.isPending || live.state !== 'ready'}
                    onPress={() => punch(kind)}
                    style={{ flexDirection: 'row', alignItems: 'center', gap: 6, paddingHorizontal: 14, height: 40, borderRadius: 20, backgroundColor: colors.card, borderColor: colors.cardBorder, borderWidth: 1 }}
                  >
                    <Icon name={kindIcons[kind]} size={16} color={colors.muted} />
                    <Text style={{ color: colors.text, fontWeight: '700', fontSize: 13 }}>{kindLabels[kind]}</Text>
                  </Pressable>
                ))}
              </View>
            ) : null}

            <ErrorText message={errorText} />
            {message ? <Notice tone={message.type} text={message.text} /> : null}
          </GlassCard>

          <SectionTitle>Movimientos de hoy</SectionTitle>
          <GlassCard>
            {events.length === 0 ? (
              <Text style={{ color: colors.muted }}>Aún no registras movimientos hoy.</Text>
            ) : (
              [...events]
                .sort((a, b) => a.occurredAtUtc.localeCompare(b.occurredAtUtc))
                .map((event, i, all) => (
                  <View key={event.id} style={{ flexDirection: 'row', gap: 12 }}>
                    <View style={{ alignItems: 'center' }}>
                      <View style={{ width: 34, height: 34, borderRadius: 17, backgroundColor: 'rgba(76,125,255,0.2)', alignItems: 'center', justifyContent: 'center' }}>
                        <Icon name={kindIcons[event.kind]} size={17} color={colors.accent} />
                      </View>
                      {i < all.length - 1 ? <View style={{ width: 2, flex: 1, minHeight: 14, backgroundColor: 'rgba(255,255,255,0.12)' }} /> : null}
                    </View>
                    <View style={{ flex: 1, flexDirection: 'row', justifyContent: 'space-between', paddingBottom: 14 }}>
                      <View>
                        <Text style={{ color: colors.text, fontSize: 15, fontWeight: '700' }}>{kindLabels[event.kind]}</Text>
                        {event.withinGeofence === false ? <Text style={{ color: colors.warning, fontSize: 12 }}>Fuera de zona</Text> : null}
                      </View>
                      <Text style={{ color: colors.accent, fontSize: 16, fontWeight: '800', fontVariant: ['tabular-nums'] }}>{hhmm(event.occurredAtUtc)}</Text>
                    </View>
                  </View>
                ))
            )}
          </GlassCard>

          <SectionTitle>Tu semana</SectionTitle>
          <GlassCard style={{ flexDirection: 'row', justifyContent: 'space-between' }}>
            {week.map(({ key, date, day }) => {
              const info = day ? statusInfo[day.status] : null
              const isToday = key === week[6]?.key
              return (
                <View key={key} style={{ alignItems: 'center', gap: 6 }}>
                  <View
                    style={{
                      width: 36,
                      height: 36,
                      borderRadius: 18,
                      alignItems: 'center',
                      justifyContent: 'center',
                      backgroundColor: info ? `${info.color}33` : 'rgba(255,255,255,0.06)',
                      borderWidth: isToday ? 2 : 1,
                      borderColor: isToday ? colors.accent : info ? `${info.color}77` : 'rgba(255,255,255,0.12)',
                    }}
                  >
                    <Text style={{ color: info?.color ?? colors.muted, fontWeight: '800', fontSize: 13 }}>{date.getDate()}</Text>
                  </View>
                  <Text style={{ color: colors.faint, fontSize: 10, fontWeight: '700' }}>{date.toLocaleDateString('es-MX', { weekday: 'short' }).slice(0, 3)}</Text>
                </View>
              )
            })}
          </GlassCard>

          <SectionTitle>Tu mes</SectionTitle>
          <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 10 }}>
            <StatCard icon="trending-up" label="Puntualidad" value={stats.punctuality === null ? '—' : `${stats.punctuality}%`} sub={`${stats.onTime} de ${stats.total} días`} tint={colors.success} />
            <StatCard icon="flame" label="Racha puntual" value={`${stats.streak} d`} sub="Días puntuales seguidos" tint={colors.violet} />
            <StatCard icon="time" label="Horas del mes" value={duration(stats.worked)} sub="Tiempo trabajado" tint={colors.primary} />
            <StatCard icon="enter" label="Entrada promedio" value={stats.averageEntry ?? '—'} sub={`${stats.late} retardos · ${stats.absent} faltas`} tint={colors.warning} />
          </View>
        </>
      )}
    </Page>
  )
}
