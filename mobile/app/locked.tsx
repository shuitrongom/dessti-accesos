import * as Haptics from 'expo-haptics'
import { useEffect, useRef, useState } from 'react'
import { Animated, Easing, Pressable, Text, View } from 'react-native'
import { useAuth } from '../src/auth/AuthContext'
import { PrimaryButton, Screen } from '../src/ui/components'
import { colors } from '../src/ui/theme'

export default function LockedScreen() {
  const { unlock, logout } = useAuth()
  const [failed, setFailed] = useState(false)
  const [busy, setBusy] = useState(false)
  const pulse = useRef(new Animated.Value(0)).current

  const attempt = async () => {
    if (busy) return
    setBusy(true)
    setFailed(false)
    const ok = await unlock()
    if (!ok) {
      setFailed(true)
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error)
    }
    setBusy(false)
  }

  useEffect(() => {
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(pulse, { toValue: 1, duration: 1800, easing: Easing.inOut(Easing.sin), useNativeDriver: true }),
        Animated.timing(pulse, { toValue: 0, duration: 1800, easing: Easing.inOut(Easing.sin), useNativeDriver: true }),
      ]),
    )
    loop.start()
    void attempt()
    return () => loop.stop()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  return (
    <Screen>
      <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', gap: 18 }}>
        <Pressable onPress={attempt}>
          <Animated.View
            style={{
              width: 120,
              height: 120,
              borderRadius: 60,
              backgroundColor: 'rgba(76,125,255,0.18)',
              borderColor: colors.primary,
              borderWidth: 2,
              alignItems: 'center',
              justifyContent: 'center',
              transform: [{ scale: pulse.interpolate({ inputRange: [0, 1], outputRange: [1, 1.08] }) }],
            }}
          >
            <Text style={{ fontSize: 52 }}>🔒</Text>
          </Animated.View>
        </Pressable>
        <Text style={{ color: colors.text, fontSize: 24, fontWeight: '800' }}>Sesión protegida</Text>
        <Text style={{ color: failed ? colors.danger : colors.muted, fontSize: 15, textAlign: 'center', paddingHorizontal: 30 }}>
          {failed ? 'No se pudo verificar tu identidad. Toca el candado para reintentar.' : 'Verifica tu identidad para continuar.'}
        </Text>
        <View style={{ width: '70%', marginTop: 16 }}>
          <PrimaryButton label="Usar otra cuenta" variant="ghost" onPress={() => void logout()} />
        </View>
      </View>
    </Screen>
  )
}
