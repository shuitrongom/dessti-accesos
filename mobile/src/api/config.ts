import Constants from 'expo-constants'

/** URL base de la API: variable de entorno EXPO_PUBLIC_API_URL o la de app.json (extra.apiUrl). */
export const API_URL: string = (
  process.env.EXPO_PUBLIC_API_URL ??
  (Constants.expoConfig?.extra?.apiUrl as string | undefined) ??
  'https://dess-ti.ddns.net:8011'
).replace(/\/+$/, '')
