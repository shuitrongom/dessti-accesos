import Constants from 'expo-constants'
import * as Device from 'expo-device'
import * as Notifications from 'expo-notifications'
import { Platform } from 'react-native'
import { api } from '../api/client'

Notifications.setNotificationHandler({
  handleNotification: async () => ({
    shouldShowBanner: true,
    shouldShowList: true,
    shouldPlaySound: true,
    shouldSetBadge: false,
  }),
})

let currentToken: string | null = null

/**
 * Pide permiso y registra el token nativo (FCM en Android, APNs en iOS) en el servidor.
 * Es silencioso: si falla (emulador, permiso negado, Firebase sin configurar) la app sigue funcionando.
 */
export async function registerForPush(): Promise<void> {
  try {
    if (!Device.isDevice) return
    if (Platform.OS === 'android') {
      await Notifications.setNotificationChannelAsync('default', {
        name: 'General',
        importance: Notifications.AndroidImportance.HIGH,
        lightColor: '#4C7DFF',
      })
    }
    let { status } = await Notifications.getPermissionsAsync()
    if (status !== 'granted') status = (await Notifications.requestPermissionsAsync()).status
    if (status !== 'granted') return

    const token = (await Notifications.getDevicePushTokenAsync()).data
    if (typeof token !== 'string' || token.length === 0) return
    currentToken = token
    await api('/api/push-devices', {
      method: 'POST',
      body: {
        token,
        platform: Platform.OS === 'ios' ? 'ios' : 'android',
        deviceName: Device.modelName ?? Device.deviceName ?? null,
        appVersion: Constants.expoConfig?.version ?? null,
      },
    })
  } catch {
    // Sin push no se rompe el registro de asistencia.
  }
}

export async function unregisterPush(): Promise<void> {
  if (!currentToken) return
  try {
    await api('/api/push-devices/unregister', { method: 'POST', body: { token: currentToken } })
  } catch {
    // Mejor esfuerzo.
  }
  currentToken = null
}
