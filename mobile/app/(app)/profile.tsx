import Constants from 'expo-constants'
import { LinearGradient } from 'expo-linear-gradient'
import { useQuery } from '@tanstack/react-query'
import { router } from 'expo-router'
import { useState } from 'react'
import { Alert, Linking, Pressable, Switch, Text, TextInput, View } from 'react-native'
import { faceStatusKey, getFaceStatus } from '../../src/api/face'
import { getMyIne, hrKeys } from '../../src/api/hr'
import { API_URL } from '../../src/api/config'
import { api, ApiError } from '../../src/api/client'
import { useAuth } from '../../src/auth/AuthContext'
import { ErrorText, GlassCard, Icon, Notice, Page, PrimaryButton, SectionTitle, type IconName } from '../../src/ui/components'
import { colors, gradients } from '../../src/ui/theme'

const inputStyle = {
  height: 50,
  borderRadius: 14,
  backgroundColor: 'rgba(5,11,34,0.6)',
  borderColor: colors.cardBorder,
  borderWidth: 1,
  color: colors.text,
  fontSize: 16,
  paddingHorizontal: 16,
} as const

function Row({ icon, title, hint, right }: { icon: IconName; title: string; hint?: string; right?: React.ReactNode }) {
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', gap: 12 }}>
      <View style={{ width: 38, height: 38, borderRadius: 12, backgroundColor: 'rgba(76,125,255,0.2)', alignItems: 'center', justifyContent: 'center' }}>
        <Icon name={icon} size={19} color={colors.accent} />
      </View>
      <View style={{ flex: 1 }}>
        <Text style={{ color: colors.text, fontSize: 15, fontWeight: '700' }}>{title}</Text>
        {hint ? <Text style={{ color: colors.muted, fontSize: 12 }}>{hint}</Text> : null}
      </View>
      {right}
    </View>
  )
}

export default function ProfileScreen() {
  const { user, logout, biometricAvailable, biometricEnabled, setBiometricEnabled, reloadUser } = useAuth()
  const face = useQuery({ queryKey: faceStatusKey, queryFn: getFaceStatus })
  const ine = useQuery({ queryKey: hrKeys.ine, queryFn: getMyIne, retry: 0 })
  const ineHint =
    ine.data?.status === 'Verified'
      ? 'Verificada'
      : ine.data?.status === 'NeedsReview'
        ? 'En revisión por RH'
        : ine.data?.status === 'Rejected'
          ? 'No validada: vuelve a registrarla'
          : 'Pendiente de registrar'
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [open, setOpen] = useState(user?.mustChangePassword ?? false)

  const initials = (user?.fullName ?? user?.email ?? '?')
    .split(' ')
    .filter(Boolean)
    .slice(0, 2)
    .map((p) => p[0]?.toUpperCase())
    .join('')

  const changePassword = async () => {
    setError(null)
    setBusy(true)
    try {
      await api('/api/auth/change-password', { method: 'POST', body: { currentPassword: current, newPassword: next } })
      setCurrent('')
      setNext('')
      setOpen(false)
      await reloadUser()
      Alert.alert('Listo', 'Tu contraseña fue actualizada.')
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'No se pudo cambiar la contraseña.')
    } finally {
      setBusy(false)
    }
  }

  const confirmLogout = () =>
    Alert.alert('Cerrar sesión', '¿Seguro que quieres salir?', [
      { text: 'Cancelar', style: 'cancel' },
      { text: 'Salir', style: 'destructive', onPress: () => void logout() },
    ])

  return (
    <Page>
      <View style={{ alignItems: 'center', gap: 6, paddingTop: 6 }}>
        <LinearGradient colors={gradients.cyan} style={{ width: 96, height: 96, borderRadius: 48, padding: 3 }}>
          <View style={{ flex: 1, borderRadius: 45, backgroundColor: '#0B1A4A', alignItems: 'center', justifyContent: 'center' }}>
            <Text style={{ color: '#fff', fontSize: 32, fontWeight: '800' }}>{initials}</Text>
          </View>
        </LinearGradient>
        <Text style={{ color: colors.text, fontSize: 22, fontWeight: '800', marginTop: 6 }}>{user?.fullName ?? user?.email}</Text>
        <Text style={{ color: colors.muted }}>{user?.email}</Text>
        {user?.tenantName ? (
          <View style={{ flexDirection: 'row', gap: 6, alignItems: 'center', backgroundColor: 'rgba(34,211,238,0.12)', borderRadius: 14, paddingHorizontal: 12, paddingVertical: 5 }}>
            <Icon name="business-outline" size={14} color={colors.accent} />
            <Text style={{ color: colors.accent, fontWeight: '700', fontSize: 13 }}>{user.tenantName}</Text>
          </View>
        ) : null}
      </View>

      {user?.mustChangePassword ? <Notice tone="warn" text="Tu contraseña es temporal. Cámbiala para proteger tu cuenta." /> : null}

      <SectionTitle>Recursos Humanos</SectionTitle>
      <GlassCard style={{ gap: 16 }}>
        <Pressable onPress={() => router.push('/rh')}>
          <Row icon="briefcase-outline" title="Mi espacio" hint="Comunicados, cuestionarios NOM-035 y expediente." right={<Icon name="chevron-forward" size={18} color={colors.muted} />} />
        </Pressable>
        <Pressable onPress={() => router.push('/ine')} disabled={ine.data?.status === 'Verified'}>
          <Row
            icon="card-outline"
            title="Mi INE"
            hint={ineHint}
            right={
              ine.data?.status === 'Verified' ? (
                <Icon name="checkmark-circle" size={20} color={colors.success} />
              ) : (
                <Text style={{ color: colors.accent, fontWeight: '700' }}>{ine.data ? 'Actualizar' : 'Registrar'}</Text>
              )
            }
          />
        </Pressable>
      </GlassCard>

      <SectionTitle>Seguridad</SectionTitle>
      <GlassCard style={{ gap: 16 }}>
        {biometricAvailable ? (
          <Row
            icon="finger-print"
            title="Desbloqueo biométrico"
            hint="Face ID o huella al abrir la app."
            right={<Switch value={biometricEnabled} onValueChange={(v) => void setBiometricEnabled(v)} trackColor={{ true: colors.primary }} />}
          />
        ) : null}
        <Row
          icon="scan-outline"
          title="Selfie de verificación"
          hint={
            face.data?.expiresAtUtc
              ? `Vigente hasta el ${new Date(face.data.expiresAtUtc).toLocaleDateString('es-MX', { day: 'numeric', month: 'long', year: 'numeric' })}`
              : 'Pendiente'
          }
          right={
            <Pressable onPress={() => router.push('/enroll?renew=1')} hitSlop={10}>
              <Text style={{ color: colors.accent, fontWeight: '700' }}>Renovar</Text>
            </Pressable>
          }
        />
        <Row icon="lock-closed-outline" title="Contraseña" hint="Mínimo 12 caracteres." />
        {open ? (
          <View style={{ gap: 10 }}>
            <TextInput value={current} onChangeText={setCurrent} placeholder="Contraseña actual" placeholderTextColor="#6B7BB0" secureTextEntry style={inputStyle} />
            <TextInput value={next} onChangeText={setNext} placeholder="Nueva contraseña" placeholderTextColor="#6B7BB0" secureTextEntry style={inputStyle} />
            <ErrorText message={error} />
            <PrimaryButton label="Guardar contraseña" onPress={changePassword} loading={busy} disabled={current.length === 0 || next.length < 12} />
            <PrimaryButton label="Cancelar" variant="ghost" onPress={() => setOpen(false)} />
          </View>
        ) : (
          <PrimaryButton label="Cambiar contraseña" variant="ghost" onPress={() => setOpen(true)} />
        )}
      </GlassCard>

      <SectionTitle>Acerca de</SectionTitle>
      <GlassCard style={{ gap: 14 }}>
        <Row icon="shield-checkmark-outline" title="Registros sellados" hint="Cada movimiento queda firmado y encadenado." />
        <Pressable onPress={() => void Linking.openURL(`${API_URL}/privacidad`)}>
          <Row icon="document-lock-outline" title="Aviso de privacidad" hint="Cómo se usan y protegen tus datos." right={<Icon name="open-outline" size={18} color={colors.muted} />} />
        </Pressable>
        <Row icon="information-circle-outline" title="Versión" hint={`Dess-TI Accesos ${Constants.expoConfig?.version ?? ''}`} />
      </GlassCard>

      <PrimaryButton label="Cerrar sesión" variant="danger" icon="log-out-outline" onPress={confirmLogout} />
    </Page>
  )
}
