import { router } from 'expo-router'
import { useState } from 'react'
import { Text, TextInput, View } from 'react-native'
import { api, ApiError } from '../src/api/client'
import { ErrorText, GlassCard, PrimaryButton, Screen } from '../src/ui/components'
import { colors } from '../src/ui/theme'

export default function ForgotScreen() {
  const [email, setEmail] = useState('')
  const [busy, setBusy] = useState(false)
  const [sent, setSent] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const submit = async () => {
    setError(null)
    setBusy(true)
    try {
      await api('/api/auth/forgot-password', { method: 'POST', body: { email: email.trim() }, skipRefresh: true })
      setSent(true)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'No se pudo enviar la solicitud.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Screen>
      <View style={{ flex: 1, justifyContent: 'center' }}>
        <GlassCard style={{ gap: 14 }}>
          <Text style={{ color: colors.text, fontSize: 22, fontWeight: '800' }}>{sent ? 'Revisa tu correo' : 'Restablecer contraseña'}</Text>
          {sent ? (
            <Text style={{ color: colors.muted, fontSize: 15, lineHeight: 22 }}>
              Si el correo está registrado, te enviamos un enlace para crear una nueva contraseña. Revisa también la carpeta de spam.
            </Text>
          ) : (
            <>
              <Text style={{ color: colors.muted, fontSize: 15 }}>Escribe tu correo y te enviaremos un enlace.</Text>
              <TextInput
                value={email}
                onChangeText={setEmail}
                placeholder="tu@empresa.com"
                placeholderTextColor="#6B7BB0"
                autoCapitalize="none"
                keyboardType="email-address"
                style={{
                  height: 52,
                  borderRadius: 14,
                  backgroundColor: 'rgba(5,11,34,0.55)',
                  borderColor: colors.cardBorder,
                  borderWidth: 1,
                  color: colors.text,
                  fontSize: 16,
                  paddingHorizontal: 16,
                }}
              />
              <ErrorText message={error} />
              <PrimaryButton label="Enviar enlace" onPress={submit} loading={busy} disabled={email.trim().length < 4} />
            </>
          )}
          <PrimaryButton label="Volver a iniciar sesión" variant="ghost" onPress={() => router.back()} />
        </GlassCard>
      </View>
    </Screen>
  )
}
