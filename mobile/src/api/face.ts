import { api } from './client'
import type { FaceStatus } from './types'

export const faceStatusKey = ['face-status'] as const

export const getFaceStatus = (): Promise<FaceStatus> => api<FaceStatus>('/api/face/status')

/** La imagen viaja en base64 dentro de un JSON: es más fiable desde el teléfono que un envío multipart. */
export const enrollFace = (imageBase64: string): Promise<FaceStatus> =>
  api<FaceStatus>('/api/face/enroll/base64', { method: 'POST', body: { imageBase64, consent: true } })

/** Sube la selfie de un movimiento. `liveness`: true si pasó la prueba de vida, false si no, null si no se pudo realizar. */
export const uploadSelfie = (imageBase64: string, liveness: boolean | null): Promise<{ id: string }> =>
  api<{ id: string }>('/api/selfies/base64', { method: 'POST', body: { imageBase64, liveness } })
