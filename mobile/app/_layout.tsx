import { QueryClient, QueryClientProvider, useQueryClient } from '@tanstack/react-query'
import * as Notifications from 'expo-notifications'
import { router, Stack } from 'expo-router'
import * as SplashScreen from 'expo-splash-screen'
import { StatusBar } from 'expo-status-bar'
import { useEffect } from 'react'
import { SafeAreaProvider } from 'react-native-safe-area-context'
import { AuthProvider, useAuth } from '../src/auth/AuthContext'

void SplashScreen.preventAutoHideAsync()

const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: 1, staleTime: 15_000 } },
})

function Gate() {
  const { status } = useAuth()
  const client = useQueryClient()
  const lastResponse = Notifications.useLastNotificationResponse()

  // Al cerrar sesión no se conserva nada en memoria (selfie, estado facial, historial).
  useEffect(() => {
    if (status === 'signedOut') client.clear()
  }, [status, client])

  // Al tocar una notificación se abre la pantalla correspondiente (solo con sesión activa).
  useEffect(() => {
    if (status !== 'signedIn' || !lastResponse) return
    const route = lastResponse.notification.request.content.data?.route
    if (route === 'incidences') router.navigate('/incidences')
    else if (route === 'communications' || route === 'surveys') router.navigate('/rh')
    else router.navigate('/')
  }, [status, lastResponse])

  useEffect(() => {
    if (status !== 'loading') void SplashScreen.hideAsync()
  }, [status])

  if (status === 'loading') return null

  return (
    <Stack screenOptions={{ headerShown: false, animation: 'fade', contentStyle: { backgroundColor: '#071233' } }}>
      <Stack.Protected guard={status === 'signedIn'}>
        <Stack.Screen name="(app)" />
        <Stack.Screen name="enroll" options={{ gestureEnabled: false, animation: 'fade' }} />
        <Stack.Screen name="ine" options={{ animation: 'slide_from_right' }} />
        <Stack.Screen name="rh" options={{ animation: 'slide_from_right' }} />
        <Stack.Screen name="survey" options={{ animation: 'slide_from_right' }} />
      </Stack.Protected>
      <Stack.Protected guard={status === 'locked'}>
        <Stack.Screen name="locked" />
      </Stack.Protected>
      <Stack.Protected guard={status === 'signedOut'}>
        <Stack.Screen name="login" />
        <Stack.Screen name="forgot" options={{ animation: 'slide_from_right' }} />
      </Stack.Protected>
    </Stack>
  )
}

export default function RootLayout() {
  return (
    <SafeAreaProvider>
      <QueryClientProvider client={queryClient}>
        <AuthProvider>
          <StatusBar style="light" />
          <Gate />
        </AuthProvider>
      </QueryClientProvider>
    </SafeAreaProvider>
  )
}
