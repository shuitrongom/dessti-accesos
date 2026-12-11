import { useQueryClient } from '@tanstack/react-query'
import { CameraView, useCameraPermissions } from 'expo-camera'
import * as Haptics from 'expo-haptics'
import { ImageManipulator, SaveFormat } from 'expo-image-manipulator'
import { router } from 'expo-router'
import { useRef, useState } from 'react'
import { ActivityIndicator, Linking, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native'
import { useSafeAreaInsets } from 'react-native-safe-area-context'
import { ApiError } from '../src/api/client'
import { API_URL } from '../src/api/config'
import { hrKeys, submitIne, type IneVerification } from '../src/api/hr'
import { emptyReading, readBack, readFront, type IneReading } from '../src/lib/ine'
import { ErrorText, GlassCard, Icon, PrimaryButton, Screen } from '../src/ui/components'
import { colors } from '../src/ui/theme'

type Step = 'intro' | 'front' | 'back' | 'reading' | 'review' | 'sending' | 'result'

interface Shot {
  uri: string
  base64: string
}

const statusText: Record<IneVerification['status'], { title: string; color: string; icon: 'checkmark-circle' | 'alert-circle' | 'close-circle' }> = {
  Verified: { title: 'INE verificada', color: colors.success, icon: 'checkmark-circle' },
  NeedsReview: { title: 'En revisión por RH', color: colors.warning, icon: 'alert-circle' },
  Rejected: { title: 'No se pudo validar', color: colors.danger, icon: 'close-circle' },
}

/** Registro de la credencial para votar: foto de frente y reverso, lectura en el teléfono y validación en el servidor. */
export default function IneScreen() {
  const client = useQueryClient()
  const [step, setStep] = useState<Step>('intro')
  const [accepted, setAccepted] = useState(false)
  const [front, setFront] = useState<Shot | null>(null)
  const [back, setBack] = useState<Shot | null>(null)
  const [reading, setReading] = useState<IneReading>(emptyReading)
  const [result, setResult] = useState<IneVerification | null>(null)
  const [error, setError] = useState<string | null>(null)

  const onFront = async (shot: Shot) => {
    setFront(shot)
    setStep('reading')
    const data = await readFront(shot.uri)
    setReading((r) => ({ ...r, ...data }))
    setStep('back')
  }

  const onBack = async (shot: Shot) => {
    setBack(shot)
    setStep('reading')
    const data = await readBack(shot.uri)
    setReading((r) => ({ ...r, ...data }))
    setStep('review')
  }

  const send = async () => {
    if (!front || !back) return
    setError(null)
    setStep('sending')
    try {
      const saved = await submitIne({
        frontBase64: front.base64,
        backBase64: back.base64,
        fullName: reading.fullName,
        curp: reading.curp,
        electorKey: reading.electorKey,
        cic: reading.cic,
        citizenId: reading.citizenId,
        validUntilYear: reading.validUntilYear,
        mrzLine1: reading.mrz?.[0] ?? null,
        mrzLine2: reading.mrz?.[1] ?? null,
        mrzLine3: reading.mrz?.[2] ?? null,
        consent: true,
      })
      setResult(saved)
      void Haptics.notificationAsync(saved.status === 'Verified' ? Haptics.NotificationFeedbackType.Success : Haptics.NotificationFeedbackType.Warning)
      void client.invalidateQueries({ queryKey: ['hr'] })
      setStep('result')
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'No se pudo enviar tu INE. Revisa tu conexión e inténtalo de nuevo.')
      setStep('review')
    }
  }

  if (step === 'front') return <CardCamera title="Frente de tu INE" hint="Coloca la credencial dentro del marco, con buena luz y sin reflejos" onShot={(s) => void onFront(s)} onCancel={() => setStep('intro')} />
  if (step === 'back') return <CardCamera title="Reverso de tu INE" hint="Que se vean completos los tres renglones de abajo (IDMEX…)" onShot={(s) => void onBack(s)} onCancel={() => setStep('intro')} />

  if (step === 'reading' || step === 'sending') {
    return (
      <Screen>
        <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', gap: 16 }}>
          <ActivityIndicator size="large" color="#fff" />
          <Text style={{ color: colors.text, fontSize: 18, fontWeight: '700' }}>{step === 'reading' ? 'Leyendo tu credencial…' : 'Validando tu INE…'}</Text>
        </View>
      </Screen>
    )
  }

  if (step === 'result' && result) {
    const look = statusText[result.status]
    return (
      <Screen padded={false}>
        <ScrollView contentContainerStyle={{ padding: 20, gap: 16 }}>
          <View style={{ alignItems: 'center', gap: 8, paddingTop: 20 }}>
            <Icon name={look.icon} size={84} color={look.color} />
            <Text style={{ color: colors.text, fontSize: 22, fontWeight: '800' }}>{look.title}</Text>
            <Text style={{ color: colors.muted, textAlign: 'center' }}>
              {result.status === 'Verified'
                ? 'Tu credencial quedó registrada en tu expediente.'
                : result.status === 'NeedsReview'
                  ? 'Recursos Humanos la revisará. No necesitas hacer nada más.'
                  : 'Revisa los puntos marcados y vuelve a intentarlo con tu credencial vigente.'}
            </Text>
          </View>
          <GlassCard style={{ gap: 10 }}>
            {result.checks.map((c) => (
              <View key={c.code} style={{ flexDirection: 'row', gap: 10, alignItems: 'flex-start' }}>
                <Icon name={c.passed ? 'checkmark-circle' : 'close-circle'} size={18} color={c.passed ? colors.success : c.critical ? colors.danger : colors.warning} />
                <View style={{ flex: 1 }}>
                  <Text style={{ color: colors.text, fontSize: 14 }}>{c.label}</Text>
                  {c.detail ? <Text style={{ color: colors.muted, fontSize: 12 }}>{c.detail}</Text> : null}
                </View>
              </View>
            ))}
          </GlassCard>
          {result.status === 'Rejected' ? <PrimaryButton label="Intentar de nuevo" icon="refresh" onPress={() => setStep('front')} /> : null}
          <PrimaryButton label="Listo" variant="ghost" onPress={() => router.back()} />
        </ScrollView>
      </Screen>
    )
  }

  if (step === 'review') {
    const field = (label: string, key: 'fullName' | 'curp' | 'electorKey' | 'cic', max: number) => (
      <View style={{ gap: 6 }}>
        <Text style={{ color: colors.muted, fontSize: 13 }}>{label}</Text>
        <TextInput
          value={reading[key] ?? ''}
          onChangeText={(v) => setReading((r) => ({ ...r, [key]: v.toUpperCase() || null }))}
          autoCapitalize="characters"
          maxLength={max}
          style={styles.input}
          placeholderTextColor="#6B7BB0"
          placeholder="—"
        />
      </View>
    )
    return (
      <Screen padded={false}>
        <ScrollView contentContainerStyle={{ padding: 20, paddingBottom: 40, gap: 14 }} keyboardShouldPersistTaps="handled">
          <Text style={{ color: colors.text, fontSize: 22, fontWeight: '800' }}>Confirma tus datos</Text>
          <Text style={{ color: colors.muted }}>Los leímos de tu credencial. Corrige lo que no coincida exactamente con tu INE.</Text>
          <GlassCard style={{ gap: 12 }}>
            {field('Nombre completo', 'fullName', 150)}
            {field('CURP', 'curp', 18)}
            {field('Clave de elector', 'electorKey', 18)}
            {field('CIC (reverso)', 'cic', 9)}
            <View style={{ gap: 6 }}>
              <Text style={{ color: colors.muted, fontSize: 13 }}>Vigencia (año)</Text>
              <TextInput
                value={reading.validUntilYear ? String(reading.validUntilYear) : ''}
                onChangeText={(v) => setReading((r) => ({ ...r, validUntilYear: /^\d{4}$/.test(v) ? Number(v) : null }))}
                keyboardType="number-pad"
                maxLength={4}
                style={styles.input}
              />
            </View>
            <Text style={{ color: reading.mrz ? colors.success : colors.warning, fontSize: 13 }}>
              {reading.mrz ? '✓ Reverso leído: se validarán sus dígitos verificadores.' : 'No se leyó el reverso completo. Puedes repetir la foto para una validación más fuerte.'}
            </Text>
          </GlassCard>
          <ErrorText message={error} />
          <PrimaryButton label="Validar mi INE" icon="shield-checkmark-outline" onPress={() => void send()} />
          <PrimaryButton label="Repetir fotos" variant="ghost" onPress={() => setStep('front')} />
        </ScrollView>
      </Screen>
    )
  }

  return (
    <Screen padded={false}>
      <ScrollView contentContainerStyle={{ padding: 20, paddingBottom: 40, gap: 16 }}>
        <View style={{ alignItems: 'center', gap: 10, paddingTop: 10 }}>
          <View style={styles.badge}>
            <Icon name="card-outline" size={42} color={colors.accent} />
          </View>
          <Text style={{ color: colors.text, fontSize: 24, fontWeight: '800', textAlign: 'center' }}>Registra tu INE</Text>
          <Text style={{ color: colors.muted, fontSize: 15, lineHeight: 22, textAlign: 'center' }}>
            Toma una foto del frente y otra del reverso. Leemos los datos en tu teléfono y validamos que la credencial sea coherente, vigente y tuya.
          </Text>
        </View>
        <GlassCard style={{ gap: 12 }}>
          {[
            ['sunny-outline', 'Buena luz, sin reflejos ni sombras sobre la credencial.'],
            ['scan-outline', 'Credencial completa dentro del marco, sin dedos encima.'],
            ['lock-closed-outline', 'Solo Recursos Humanos de tu empresa puede verla. Se guarda protegida.'],
          ].map(([icon, text]) => (
            <View key={text} style={{ flexDirection: 'row', gap: 12, alignItems: 'center' }}>
              <Icon name={icon as 'sunny-outline'} size={20} color={colors.accent} />
              <Text style={{ color: colors.text, flex: 1, fontSize: 14 }}>{text}</Text>
            </View>
          ))}
        </GlassCard>
        <Pressable onPress={() => setAccepted((v) => !v)} style={{ flexDirection: 'row', gap: 12, alignItems: 'flex-start' }}>
          <View style={[styles.check, accepted && { backgroundColor: colors.accent, borderColor: colors.accent }]}>{accepted ? <Icon name="checkmark" size={18} color="#031025" /> : null}</View>
          <Text style={{ color: colors.text, fontSize: 14, lineHeight: 21, flex: 1 }}>
            Autorizo que mi empresa guarde y valide mi credencial para votar para integrar mi expediente laboral, conforme al{' '}
            <Text style={{ color: colors.accent, fontWeight: '700' }} onPress={() => void Linking.openURL(`${API_URL}/privacidad`)}>
              aviso de privacidad
            </Text>
            .
          </Text>
        </Pressable>
        <PrimaryButton label="Tomar foto del frente" icon="camera-outline" disabled={!accepted} onPress={() => setStep('front')} />
        <PrimaryButton label="Ahora no" variant="ghost" onPress={() => router.back()} />
      </ScrollView>
    </Screen>
  )
}

/** Cámara trasera con un marco de proporción de credencial (85.6 × 54 mm). */
function CardCamera({ title, hint, onShot, onCancel }: { title: string; hint: string; onShot: (shot: Shot) => void; onCancel: () => void }) {
  const insets = useSafeAreaInsets()
  const [permission, requestPermission] = useCameraPermissions()
  const camera = useRef<CameraView>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  if (!permission) return <View style={{ flex: 1, backgroundColor: '#030818' }} />
  if (!permission.granted) {
    return (
      <Screen>
        <View style={{ flex: 1, justifyContent: 'center', gap: 16 }}>
          <Text style={{ color: colors.text, fontSize: 20, fontWeight: '800', textAlign: 'center' }}>Permiso de cámara</Text>
          <Text style={{ color: colors.muted, textAlign: 'center' }}>Necesitamos la cámara para fotografiar tu credencial.</Text>
          <PrimaryButton label={permission.canAskAgain ? 'Permitir cámara' : 'Abrir ajustes'} onPress={() => (permission.canAskAgain ? void requestPermission() : void Linking.openSettings())} />
          <PrimaryButton label="Cancelar" variant="ghost" onPress={onCancel} />
        </View>
      </Screen>
    )
  }

  const take = async () => {
    setBusy(true)
    setError(null)
    try {
      const photo = await camera.current?.takePictureAsync({ quality: 0.9, exif: false, shutterSound: false })
      if (!photo) throw new Error('sin foto')
      const context = ImageManipulator.manipulate(photo.uri)
      context.resize({ width: 1600 })
      const saved = await (await context.renderAsync()).saveAsync({ compress: 0.82, format: SaveFormat.JPEG, base64: true })
      if (!saved.base64) throw new Error('sin imagen')
      void Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Medium)
      onShot({ uri: saved.uri, base64: saved.base64 })
    } catch {
      setError('No se pudo tomar la foto. Inténtalo de nuevo.')
      setBusy(false)
    }
  }

  return (
    <View style={{ flex: 1, backgroundColor: '#030818' }}>
      <CameraView ref={camera} style={StyleSheet.absoluteFill} facing="back" autofocus="on" />
      <View style={[StyleSheet.absoluteFill, { justifyContent: 'center', alignItems: 'center' }]} pointerEvents="none">
        <View style={styles.frame} />
      </View>
      <View style={{ position: 'absolute', top: insets.top + 12, left: 20, right: 20, flexDirection: 'row', alignItems: 'flex-start', gap: 12 }}>
        <View style={{ flex: 1 }}>
          <Text style={{ color: '#fff', fontSize: 22, fontWeight: '800' }}>{title}</Text>
          <Text style={{ color: '#C7D2FE', fontSize: 14, marginTop: 2 }}>{hint}</Text>
        </View>
        <Pressable onPress={onCancel} hitSlop={14}>
          <Icon name="close-circle" size={32} color="#fff" />
        </Pressable>
      </View>
      <View style={{ position: 'absolute', bottom: insets.bottom + 24, left: 20, right: 20, gap: 10 }}>
        <ErrorText message={error} />
        <PrimaryButton label={busy ? 'Procesando…' : 'Tomar foto'} icon="camera" loading={busy} onPress={() => void take()} />
      </View>
    </View>
  )
}

const styles = StyleSheet.create({
  input: {
    height: 48,
    borderRadius: 12,
    backgroundColor: 'rgba(5,11,34,0.6)',
    borderColor: colors.cardBorder,
    borderWidth: 1,
    color: colors.text,
    fontSize: 16,
    paddingHorizontal: 14,
    letterSpacing: 1,
  },
  badge: {
    width: 84,
    height: 84,
    borderRadius: 42,
    backgroundColor: 'rgba(34,211,238,0.12)',
    borderColor: 'rgba(34,211,238,0.4)',
    borderWidth: 1,
    alignItems: 'center',
    justifyContent: 'center',
  },
  check: { width: 26, height: 26, borderRadius: 8, borderWidth: 2, borderColor: colors.faint, alignItems: 'center', justifyContent: 'center', marginTop: 1 },
  frame: { width: '88%', aspectRatio: 85.6 / 54, borderRadius: 16, borderWidth: 3, borderColor: '#22D3EE' },
})
