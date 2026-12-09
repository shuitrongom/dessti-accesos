import { useQueryClient } from '@tanstack/react-query'
import * as Haptics from 'expo-haptics'
import { router, useLocalSearchParams } from 'expo-router'
import { useState } from 'react'
import { ActivityIndicator, Linking, Pressable, ScrollView, Text, View } from 'react-native'
import { ApiError } from '../src/api/client'
import { API_URL } from '../src/api/config'
import { enrollFace, faceStatusKey, getFaceStatus } from '../src/api/face'
import type { FaceStatus } from '../src/api/types'
import { useAuth } from '../src/auth/AuthContext'
import { ErrorText, GlassCard, Icon, PrimaryButton, Screen, type IconName } from '../src/ui/components'
import { FaceCapture, type CapturedFace } from '../src/ui/FaceCapture'
import { colors } from '../src/ui/theme'

const points: { icon: IconName; title: string; text: string }[] = [
  { icon: 'shield-checkmark-outline', title: 'Para protegerte', text: 'Confirma que eres tú quien registra tu asistencia y evita que alguien más use tu cuenta.' },
  { icon: 'phone-portrait-outline', title: 'Se analiza en tu teléfono', text: 'La detección del rostro y la prueba en vivo ocurren en tu equipo. No vendemos ni compartimos tu imagen.' },
  { icon: 'eye-outline', title: 'Quién la ve', text: 'Solo los administradores y supervisores autorizados de tu empresa, para revisar registros.' },
  { icon: 'time-outline', title: 'Cuánto tiempo', text: 'Las selfies de cada registro se eliminan a los 90 días. Cada 90 días se te pedirá una nueva selfie de referencia.' },
]

/**
 * Selfie de verificación: la primera vez que entra a la app, cada 90 días y cuando el empleado quiera renovarla.
 * Sin ella no se puede registrar asistencia.
 */
export default function EnrollScreen() {
  const { renew } = useLocalSearchParams<{ renew?: string }>()
  const { logout } = useAuth()
  const client = useQueryClient()
  const status = client.getQueryData<FaceStatus>(faceStatusKey)
  const voluntary = renew === '1' && status?.needsEnrollment === false

  const [step, setStep] = useState<'intro' | 'capture' | 'saving' | 'done'>('intro')
  const [accepted, setAccepted] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const expired = status?.reason === 'expired'
  const heading = voluntary ? 'Renovar tu selfie' : expired ? 'Por seguridad, toma de nuevo tu selfie' : 'Verifica tu identidad'
  const lead = voluntary
    ? 'Tomaremos una nueva selfie de referencia. Reemplaza la anterior y vuelve a contar 90 días.'
    : expired
      ? 'Tu selfie de verificación venció (dura 90 días). Por seguridad se hará de nuevo la toma de tu selfie para que puedas seguir registrando tu asistencia.'
      : 'Antes de registrar tu primera asistencia necesitamos una selfie de referencia. Es un paso rápido y solo se repite cada 90 días.'

  const save = async (face: CapturedFace) => {
    setStep('saving')
    setError(null)
    try {
      const next = await enrollFace(face.base64)
      client.setQueryData(faceStatusKey, next)
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
      setStep('done')
      setTimeout(() => router.replace('/'), 1100)
    } catch (e) {
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error)
      setError(e instanceof ApiError ? e.message : 'No se pudo guardar tu selfie. Inténtalo de nuevo.')
      setStep('intro')
      // Si el servidor ya la tenía vigente, se actualiza el estado.
      void getFaceStatus().then((s) => client.setQueryData(faceStatusKey, s)).catch(() => undefined)
    }
  }

  if (step === 'capture') {
    return <FaceCapture title="Tu selfie de verificación" subtitle="Rostro completo, de frente y con buena luz" onCaptured={(face) => void save(face)} onCancel={() => setStep('intro')} />
  }

  if (step === 'saving' || step === 'done') {
    return (
      <Screen>
        <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', gap: 16 }}>
          {step === 'saving' ? (
            <>
              <ActivityIndicator size="large" color="#fff" />
              <Text style={{ color: colors.text, fontSize: 18, fontWeight: '700' }}>Guardando tu selfie…</Text>
            </>
          ) : (
            <>
              <Icon name="checkmark-circle" size={88} color={colors.success} />
              <Text style={{ color: colors.text, fontSize: 22, fontWeight: '800' }}>¡Verificación lista!</Text>
              <Text style={{ color: colors.muted }}>Vigente por 90 días.</Text>
            </>
          )}
        </View>
      </Screen>
    )
  }

  return (
    <Screen padded={false}>
      <ScrollView contentContainerStyle={{ padding: 20, paddingBottom: 40, gap: 16 }} showsVerticalScrollIndicator={false}>
        <View style={{ alignItems: 'center', gap: 10, paddingTop: 10 }}>
          <View style={{ width: 84, height: 84, borderRadius: 42, backgroundColor: 'rgba(34,211,238,0.12)', borderColor: 'rgba(34,211,238,0.4)', borderWidth: 1, alignItems: 'center', justifyContent: 'center' }}>
            <Icon name="scan-outline" size={42} color={colors.accent} />
          </View>
          <Text style={{ color: colors.text, fontSize: 24, fontWeight: '800', textAlign: 'center' }}>{heading}</Text>
          <Text style={{ color: colors.muted, fontSize: 15, lineHeight: 22, textAlign: 'center' }}>{lead}</Text>
        </View>

        <GlassCard style={{ gap: 14 }}>
          {points.map((p) => (
            <View key={p.title} style={{ flexDirection: 'row', gap: 12 }}>
              <View style={{ width: 36, height: 36, borderRadius: 12, backgroundColor: 'rgba(76,125,255,0.2)', alignItems: 'center', justifyContent: 'center' }}>
                <Icon name={p.icon} size={19} color={colors.accent} />
              </View>
              <View style={{ flex: 1 }}>
                <Text style={{ color: colors.text, fontWeight: '700', fontSize: 15 }}>{p.title}</Text>
                <Text style={{ color: colors.muted, fontSize: 13, lineHeight: 19 }}>{p.text}</Text>
              </View>
            </View>
          ))}
        </GlassCard>

        <Pressable onPress={() => setAccepted((v) => !v)} style={{ flexDirection: 'row', gap: 12, alignItems: 'flex-start' }}>
          <View
            style={{
              width: 26,
              height: 26,
              borderRadius: 8,
              borderWidth: 2,
              borderColor: accepted ? colors.accent : colors.faint,
              backgroundColor: accepted ? colors.accent : 'transparent',
              alignItems: 'center',
              justifyContent: 'center',
              marginTop: 1,
            }}
          >
            {accepted ? <Icon name="checkmark" size={18} color="#031025" /> : null}
          </View>
          <Text style={{ color: colors.text, fontSize: 14, lineHeight: 21, flex: 1 }}>
            Acepto que se tome y guarde mi selfie para verificar mi identidad al registrar asistencia, conforme al{' '}
            <Text style={{ color: colors.accent, fontWeight: '700' }} onPress={() => void Linking.openURL(`${API_URL}/privacidad`)}>
              aviso de privacidad
            </Text>
            .
          </Text>
        </Pressable>

        <ErrorText message={error} />
        <PrimaryButton label="Tomar mi selfie" icon="camera-outline" disabled={!accepted} onPress={() => setStep('capture')} />
        {voluntary ? (
          <PrimaryButton label="Cancelar" variant="ghost" onPress={() => router.back()} />
        ) : (
          <PrimaryButton label="Cerrar sesión" variant="ghost" onPress={() => void logout()} />
        )}
      </ScrollView>
    </Screen>
  )
}
