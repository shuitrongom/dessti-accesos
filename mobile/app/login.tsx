import * as Haptics from 'expo-haptics'
import { router } from 'expo-router'
import { useEffect, useRef, useState, type ComponentRef } from 'react'
import { Alert, Animated, Easing, Image, KeyboardAvoidingView, Linking, Platform, Pressable, ScrollView, StyleSheet, Text, TextInput, View, type TextInputProps } from 'react-native'
import Svg, { Circle } from 'react-native-svg'
import { ApiError, diagnoseConnection } from '../src/api/client'
import { API_URL } from '../src/api/config'
import { useAuth } from '../src/auth/AuthContext'
import { ErrorText, GlassCard, Icon, PrimaryButton, Screen, type IconName } from '../src/ui/components'
import { colors } from '../src/ui/theme'

/** Anillo orbital punteado que gira alrededor del logo, con un satélite luminoso. */
function Orbit({ size, duration, reverse, color }: { size: number; duration: number; reverse?: boolean; color: string }) {
  const spin = useRef(new Animated.Value(0)).current
  useEffect(() => {
    const loop = Animated.loop(Animated.timing(spin, { toValue: 1, duration, easing: Easing.linear, useNativeDriver: true }))
    loop.start()
    return () => loop.stop()
  }, [spin, duration])
  const r = size / 2 - 3
  return (
    <Animated.View
      pointerEvents="none"
      style={{
        position: 'absolute',
        width: size,
        height: size,
        transform: [{ rotate: spin.interpolate({ inputRange: [0, 1], outputRange: reverse ? ['360deg', '0deg'] : ['0deg', '360deg'] }) }],
      }}
    >
      <Svg width={size} height={size}>
        <Circle cx={size / 2} cy={size / 2} r={r} stroke={color} strokeOpacity={0.45} strokeWidth={1.2} strokeDasharray="3 7" fill="none" />
        <Circle cx={size / 2} cy={3} r={4} fill={color} />
        <Circle cx={size / 2} cy={3} r={9} fill={color} opacity={0.18} />
      </Svg>
    </Animated.View>
  )
}

function Field({ icon, trailing, inputRef, ...props }: TextInputProps & { icon: IconName; trailing?: React.ReactNode; inputRef?: React.RefObject<ComponentRef<typeof TextInput> | null> }) {
  const [focused, setFocused] = useState(false)
  return (
    <View style={[styles.field, focused && styles.fieldFocused]}>
      <Icon name={icon} size={19} color={focused ? colors.accent : colors.faint} />
      <TextInput
        {...props}
        ref={inputRef}
        onFocus={(e) => {
          setFocused(true)
          props.onFocus?.(e)
        }}
        onBlur={(e) => {
          setFocused(false)
          props.onBlur?.(e)
        }}
        placeholderTextColor="#6B7BB0"
        style={styles.fieldInput}
      />
      {trailing}
    </View>
  )
}

const features: { icon: IconName; title: string }[] = [
  { icon: 'finger-print', title: 'Registro en un toque' },
  { icon: 'location', title: 'Validación por ubicación' },
  { icon: 'analytics', title: 'Reportes al instante' },
]

export default function LoginScreen() {
  const { login, completeTwoFactor } = useAuth()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [code, setCode] = useState('')
  const [challenge, setChallenge] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [showPassword, setShowPassword] = useState(false)
  const passwordRef = useRef<ComponentRef<typeof TextInput>>(null)

  const intro = useRef(new Animated.Value(0)).current
  const pulse = useRef(new Animated.Value(0)).current
  useEffect(() => {
    Animated.timing(intro, { toValue: 1, duration: 1100, easing: Easing.out(Easing.cubic), useNativeDriver: true }).start()
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(pulse, { toValue: 1, duration: 2400, easing: Easing.inOut(Easing.sin), useNativeDriver: true }),
        Animated.timing(pulse, { toValue: 0, duration: 2400, easing: Easing.inOut(Easing.sin), useNativeDriver: true }),
      ]),
    )
    loop.start()
    return () => loop.stop()
  }, [intro, pulse])

  const rise = (from: number) => ({
    opacity: intro,
    transform: [{ translateY: intro.interpolate({ inputRange: [0, 1], outputRange: [from, 0] }) }],
  })

  const submit = async () => {
    setError(null)
    setBusy(true)
    try {
      if (challenge) {
        await completeTwoFactor(challenge, code)
      } else {
        const result = await login(email, password)
        if (!result.ok) setChallenge(result.twoFactorChallenge)
      }
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
    } catch (e) {
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error)
      setError(e instanceof ApiError ? e.message : 'No se pudo iniciar sesión. Intenta de nuevo.')
    } finally {
      setBusy(false)
    }
  }

  const canSubmit = challenge ? code.trim().length >= 6 : email.trim().length > 3 && password.length > 0

  return (
    <Screen>
      <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
        <ScrollView contentContainerStyle={styles.scroll} keyboardShouldPersistTaps="handled" showsVerticalScrollIndicator={false}>
          <Animated.View style={[styles.brand, rise(30)]}>
            <View style={styles.logoStage}>
              <Animated.View
                style={[
                  styles.halo,
                  {
                    opacity: pulse.interpolate({ inputRange: [0, 1], outputRange: [0.25, 0.65] }),
                    transform: [{ scale: pulse.interpolate({ inputRange: [0, 1], outputRange: [0.9, 1.2] }) }],
                  },
                ]}
              />
              <Orbit size={168} duration={14000} color={colors.accent} />
              <Orbit size={136} duration={9000} reverse color="#7FA2FF" />
              <Image source={require('../assets/logo.png')} style={styles.logo} resizeMode="contain" />
            </View>
            <Text style={styles.title}>
              Dess-TI <Text style={{ color: colors.accent }}>Accesos</Text>
            </Text>
            <Text style={styles.headline}>
              Tu asistencia, <Text style={{ color: '#7FA2FF' }}>siempre a tiempo.</Text>
            </Text>
          </Animated.View>

          <Animated.View style={rise(46)}>
            <GlassCard glow="rgba(127,162,255,0.6)" style={{ gap: 14, padding: 20 }}>
              <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
                <View style={styles.secure}>
                  <Icon name="lock-closed" size={11} color={colors.accent} />
                  <Text style={{ color: colors.accent, fontSize: 11, fontWeight: '800' }}>Acceso seguro</Text>
                </View>
              </View>
              <Text style={{ color: colors.text, fontSize: 22, fontWeight: '800' }}>{challenge ? 'Verificación' : 'Bienvenido'}</Text>
              <Text style={{ color: colors.muted, fontSize: 14, marginTop: -8 }}>
                {challenge ? 'Ingresa el código de tu app de autenticación.' : 'Ingresa con tu cuenta para continuar.'}
              </Text>

              {challenge ? (
                <TextInput
                  value={code}
                  onChangeText={setCode}
                  placeholder="000000"
                  placeholderTextColor="#6B7BB0"
                  keyboardType="number-pad"
                  autoFocus
                  maxLength={12}
                  onSubmitEditing={submit}
                  style={[styles.field, { color: colors.text, letterSpacing: 8, textAlign: 'center', fontSize: 24, fontWeight: '700' }]}
                />
              ) : (
                <>
                  <Field
                    icon="mail-outline"
                    value={email}
                    onChangeText={setEmail}
                    placeholder="Correo electrónico"
                    autoCapitalize="none"
                    autoComplete="email"
                    keyboardType="email-address"
                    textContentType="username"
                    returnKeyType="next"
                    onSubmitEditing={() => passwordRef.current?.focus()}
                  />
                  <Field
                    icon="key-outline"
                    inputRef={passwordRef}
                    value={password}
                    onChangeText={setPassword}
                    placeholder="Contraseña"
                    secureTextEntry={!showPassword}
                    autoCapitalize="none"
                    textContentType="password"
                    returnKeyType="go"
                    onSubmitEditing={submit}
                    trailing={
                      <Pressable onPress={() => setShowPassword((v) => !v)} hitSlop={12}>
                        <Icon name={showPassword ? 'eye-off-outline' : 'eye-outline'} size={20} color={colors.muted} />
                      </Pressable>
                    }
                  />
                </>
              )}

              <ErrorText message={error} />
              <PrimaryButton label={challenge ? 'Verificar' : 'Entrar'} icon="arrow-forward" onPress={submit} loading={busy} disabled={!canSubmit} />
              {challenge ? (
                <PrimaryButton
                  label="Volver"
                  variant="ghost"
                  onPress={() => {
                    setChallenge(null)
                    setCode('')
                    setError(null)
                  }}
                />
              ) : (
                <PrimaryButton label="¿Olvidaste tu contraseña?" variant="ghost" onPress={() => router.push('/forgot')} />
              )}
            </GlassCard>
          </Animated.View>

          <Animated.View style={[{ gap: 8, marginTop: 20 }, rise(60)]}>
            {features.map((f) => (
              <View key={f.title} style={styles.feature}>
                <View style={styles.featureIcon}>
                  <Icon name={f.icon} size={17} color={colors.accent} />
                </View>
                <Text style={{ color: colors.text, fontWeight: '600', fontSize: 14 }}>{f.title}</Text>
              </View>
            ))}
            <Text style={styles.footer}>Conexión cifrada · Datos aislados por empresa · Registros sellados</Text>
            <View style={{ flexDirection: 'row', justifyContent: 'center', gap: 18, marginTop: 2 }}>
              <Pressable onPress={() => void Linking.openURL(`${API_URL}/privacidad`)} hitSlop={10}>
                <Text style={[styles.footer, { color: colors.accent, marginTop: 0, fontWeight: '700' }]}>Aviso de privacidad</Text>
              </Pressable>
              <Pressable
                hitSlop={10}
                onPress={() =>
                  void diagnoseConnection().then((r) => Alert.alert(r.ok ? 'Conexión correcta' : 'Sin conexión', r.detail))
                }
              >
                <Text style={[styles.footer, { color: colors.accent, marginTop: 0, fontWeight: '700' }]}>Probar conexión</Text>
              </Pressable>
            </View>
          </Animated.View>
        </ScrollView>
      </KeyboardAvoidingView>
    </Screen>
  )
}

const styles = StyleSheet.create({
  scroll: { flexGrow: 1, justifyContent: 'center', paddingVertical: 24 },
  brand: { alignItems: 'center', marginBottom: 22 },
  logoStage: { width: 176, height: 176, alignItems: 'center', justifyContent: 'center' },
  halo: { position: 'absolute', width: 120, height: 120, borderRadius: 60, backgroundColor: '#3B6BFF' },
  logo: { width: 98, height: 98 },
  title: { color: colors.text, fontSize: 30, fontWeight: '800', marginTop: 8, letterSpacing: 0.3 },
  headline: { color: colors.muted, fontSize: 16, marginTop: 6, fontWeight: '600' },
  secure: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 5,
    backgroundColor: 'rgba(34,211,238,0.12)',
    borderColor: 'rgba(34,211,238,0.35)',
    borderWidth: 1,
    borderRadius: 12,
    paddingHorizontal: 9,
    paddingVertical: 3,
  },
  field: {
    height: 54,
    borderRadius: 16,
    backgroundColor: 'rgba(5,11,34,0.6)',
    borderColor: colors.cardBorder,
    borderWidth: 1,
    flexDirection: 'row',
    alignItems: 'center',
    gap: 10,
    paddingHorizontal: 14,
  },
  fieldFocused: { borderColor: colors.accent, backgroundColor: 'rgba(34,211,238,0.07)' },
  fieldInput: { flex: 1, color: colors.text, fontSize: 16, height: '100%' },
  feature: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 12,
    backgroundColor: 'rgba(255,255,255,0.05)',
    borderColor: 'rgba(255,255,255,0.1)',
    borderWidth: 1,
    borderRadius: 16,
    padding: 10,
  },
  featureIcon: { width: 34, height: 34, borderRadius: 11, backgroundColor: 'rgba(34,211,238,0.12)', alignItems: 'center', justifyContent: 'center' },
  footer: { color: colors.faint, fontSize: 11, textAlign: 'center', marginTop: 10 },
})
