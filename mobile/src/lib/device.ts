import Constants from 'expo-constants'
import * as Device from 'expo-device'
import * as SecureStore from 'expo-secure-store'
import { Platform } from 'react-native'

const INSTALLATION_KEY = 'dessti.installation'

let userAgent: string | null = null

function randomHex(length: number): string {
  let out = ''
  while (out.length < length) out += Math.floor(Math.random() * 16).toString(16)
  return out
}

/** Identificador estable de esta instalación: el servidor reconoce el mismo teléfono aunque la app se actualice. */
async function installationId(): Promise<string> {
  const stored = await SecureStore.getItemAsync(INSTALLATION_KEY)
  if (stored) return stored
  const created = randomHex(24)
  await SecureStore.setItemAsync(INSTALLATION_KEY, created)
  return created
}

/**
 * Agente de usuario propio de la app. El servidor lo usa para distinguir "App móvil" de "Web",
 * y para mostrar al administrador el modelo y sistema del teléfono:
 *   DesstiAccesosApp/1.0.0 (iOS 18.2; iPhone 15 Pro; id=abc123...)
 */
export async function getUserAgent(): Promise<string> {
  if (userAgent) return userAgent
  const os = Platform.OS === 'ios' ? 'iOS' : 'Android'
  // Los encabezados HTTP solo admiten ASCII: un acento o un espacio especial en el nombre del equipo haría fallar toda petición.
  const model = (Device.modelName ?? 'Telefono').replace(/[^\x20-\x7E]/g, ' ').replace(/[;()]/g, ' ').replace(/\s+/g, ' ').trim() || 'Telefono'
  const version = Constants.expoConfig?.version ?? '1.0.0'
  userAgent = `DesstiAccesosApp/${version} (${os} ${String(Platform.Version)}; ${model}; id=${await installationId()})`
  return userAgent
}
