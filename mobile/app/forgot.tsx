import * as Haptics from 'expo-haptics'
import { router } from 'expo-router'
import { useEffect, useRef, useState, type ComponentRef } from 'react'
import { KeyboardAvoidingView, Platform, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native'
import { api, ApiError } from '../src/api/client'
import { ErrorText, GlassCard, Icon, Notice, PrimaryButton, Screen, type IconName } from '../src/ui/components'
import { colors } from '../src/ui/theme'

type Step = 'email' | 'code' | 'done'

/** Misma regla que el servidor: mínimo 12 caracteres con mayúscula, minúscula, número y símbolo. */
function passwordIssues(value: string): string[] {
  const issues: string[] = []
  if (value.length < 12) issues.push('12 caracteres o más')
  if (!/[a-z]/.test(value)) issues.push('una minúscula')
  if (!/[A-Z]/.test(value)) issues.push('una mayúscula')
  if (!/\d/.test(value)) issues.push('un número')
  if (!/[^A-Za-z0-9]/.test(value)) issues.push('un símbolo')
  return issues
}

function Field({ icon, trailing, inputRef, ...props }: React.ComponentProps<typeof TextInput> & { icon: IconName; trailing?: React.ReactNode; inputRef?: React.RefObject<ComponentRef<typeof TextInput> | null> }) {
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
        style={styles.input}
      />
      {trailing}
    </View>
  )
}

/**
 * Restablecer la contraseña sin salir de la app: se pide un código por correo, se escribe aquí
 * y se crea la nueva contraseña en la misma pantalla.
 */
export default function ForgotScreen() {
  const [step, setStep] = useState<Step>('email')
  const [email, setEmail] = useState('')
  const [code, setCode] = useState('')
  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [show, setShow] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [cooldown, setCooldown] = useState(0)
  const passwordRef = useRef<ComponentRef<typeof TextInput>>(null)
  const confirmRef = useRef<ComponentRef<typeof TextInput>>(null)

  useEffect(() => {
    if (cooldown <= 0) return
    const id = setTimeout(() => setCooldown((s) => s - 1), 1000)
    return () => clearTimeout(id)
  }, [cooldown])

  const requestCode = async () => {
    setError(null)
    setBusy(true)
    try {
      await api('/api/auth/forgot-password', { method: 'POST', body: { email: email.trim() }, skipRefresh: true })
      setStep('code')
      setCooldown(45)
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'No se pudo enviar el código.')
    } finally {
      setBusy(false)
    }
  }

  const issues = passwordIssues(password)
  const mismatch = confirm.length > 0 && confirm !== password
  const codeReady = code.replace(/[^A-Za-z0-9]/g, '').length === 8
  const canReset = codeReady && issues.length === 0 && confirm === password

  const reset = async () => {
    setError(null)
    setBusy(true)
    try {
      await api('/api/auth/reset-password', { method: 'POST', body: { token: code, newPassword: password }, skipRefresh: true })
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
      setStep('done')
    } catch (e) {
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error)
      setError(e instanceof ApiError ? e.message : 'No se pudo cambiar la contraseña.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Screen>
      <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
        <ScrollView contentContainerStyle={{ flexGrow: 1, justifyContent: 'center', paddingVertical: 24 }} keyboardShouldPersistTaps="handled" showsVerticalScrollIndicator={false}>
          <GlassCard glow="rgba(127,162,255,0.6)" style={{ gap: 14, padding: 20 }}>
            <View style={{ alignItems: 'center', gap: 10 }}>
              <View style={styles.badge}>
                <Icon name={step === 'done' ? 'checkmark-circle' : step === 'code' ? 'keypad-outline' : 'mail-outline'} size={34} color={step === 'done' ? colors.success : colors.accent} />
              </View>
              <Text style={styles.title}>{step === 'done' ? '¡Contraseña actualizada!' : step === 'code' ? 'Ingresa tu código' : 'Restablecer contraseña'}</Text>
              <Text style={styles.lead}>
                {step === 'done'
                  ? 'Ya puedes iniciar sesión con tu nueva contraseña.'
                  : step === 'code'
                    ? `Enviamos un código de 8 caracteres a ${email.trim()}. Escríbelo aquí y crea tu nueva contraseña.`
                    : 'Escribe tu correo y te enviaremos un código para crear una nueva contraseña, sin salir de la app.'}
              </Text>
            </View>

            {step === 'email' ? (
              <>
                <Field
                  icon="mail-outline"
                  value={email}
                  onChangeText={setEmail}
                  placeholder="Correo electrónico"
                  autoCapitalize="none"
                  autoComplete="email"
                  keyboardType="email-address"
                  returnKeyType="send"
                  onSubmitEditing={() => email.trim().length > 3 && void requestCode()}
                />
                <ErrorText message={error} />
                <PrimaryButton label="Enviar código" icon="send-outline" onPress={() => void requestCode()} loading={busy} disabled={email.trim().length < 4} />
              </>
            ) : null}

            {step === 'code' ? (
              <>
                <Field
                  icon="keypad-outline"
                  value={code}
                  onChangeText={(value) => setCode(value.toUpperCase().replace(/[^A-Z0-9-]/g, '').slice(0, 9))}
                  placeholder="XXXX-XXXX"
                  autoCapitalize="characters"
                  autoCorrect={false}
                  autoFocus
                  returnKeyType="next"
                  onSubmitEditing={() => passwordRef.current?.focus()}
                />
                <Field
                  icon="key-outline"
                  inputRef={passwordRef}
                  value={password}
                  onChangeText={setPassword}
                  placeholder="Nueva contraseña"
                  secureTextEntry={!show}
                  autoCapitalize="none"
                  textContentType="newPassword"
                  returnKeyType="next"
                  onSubmitEditing={() => confirmRef.current?.focus()}
                  trailing={
                    <Pressable onPress={() => setShow((v) => !v)} hitSlop={12}>
                      <Icon name={show ? 'eye-off-outline' : 'eye-outline'} size={20} color={colors.muted} />
                    </Pressable>
                  }
                />
                <Field
                  icon="shield-checkmark-outline"
                  inputRef={confirmRef}
                  value={confirm}
                  onChangeText={setConfirm}
                  placeholder="Confirma la contraseña"
                  secureTextEntry={!show}
                  autoCapitalize="none"
                  textContentType="newPassword"
                  returnKeyType="go"
                  onSubmitEditing={() => canReset && void reset()}
                />
                {password.length > 0 && issues.length > 0 ? <Text style={styles.rule}>Falta: {issues.join(', ')}.</Text> : null}
                {mismatch ? <Text style={[styles.rule, { color: '#FCA5A5' }]}>Las contraseñas no coinciden.</Text> : null}
                <ErrorText message={error} />
                <PrimaryButton label="Cambiar contraseña" icon="checkmark" onPress={() => void reset()} loading={busy} disabled={!canReset} />
                <PrimaryButton label={cooldown > 0 ? `Reenviar código (${cooldown} s)` : 'Reenviar código'} variant="ghost" disabled={cooldown > 0 || busy} onPress={() => void requestCode()} />
              </>
            ) : null}

            {step === 'done' ? <Notice tone="ok" text="Por seguridad, se cerraron las sesiones abiertas de tu cuenta." /> : null}
            <PrimaryButton label={step === 'done' ? 'Ir a iniciar sesión' : 'Volver a iniciar sesión'} variant={step === 'done' ? 'primary' : 'ghost'} onPress={() => router.back()} />
          </GlassCard>
        </ScrollView>
      </KeyboardAvoidingView>
    </Screen>
  )
}

const styles = StyleSheet.create({
  badge: { width: 72, height: 72, borderRadius: 36, backgroundColor: 'rgba(34,211,238,0.12)', borderColor: 'rgba(34,211,238,0.35)', borderWidth: 1, alignItems: 'center', justifyContent: 'center' },
  title: { color: colors.text, fontSize: 22, fontWeight: '800', textAlign: 'center' },
  lead: { color: colors.muted, fontSize: 14, lineHeight: 21, textAlign: 'center' },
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
  input: { flex: 1, color: colors.text, fontSize: 16, height: '100%' },
  rule: { color: colors.warning, fontSize: 12 },
})
