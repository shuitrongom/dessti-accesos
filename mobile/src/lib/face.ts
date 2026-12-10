import FaceDetection from '@react-native-ml-kit/face-detection'

/** Lectura de un rostro en una foto, calculada en el teléfono con ML Kit (nada sale del dispositivo para analizarla). */
export interface FaceReading {
  /** Cuántos rostros se ven en la foto. */
  faces: number
  /** Giro de la cabeza a los lados, en grados (0 = mirando de frente). */
  yaw: number
  /** Inclinación lateral de la cabeza, en grados. */
  roll: number
  /** Probabilidad (0 a 1) de que ambos ojos estén abiertos; null si el sistema no la calcula. */
  eyesOpen: number | null
  /** Ancho del rostro respecto al ancho de la foto (0 a 1). */
  size: number
  /** Distancia del centro del rostro al centro de la foto, como fracción del ancho (0 = centrado). */
  offCenter: number
}

export type FaceAnalysis = { available: true; reading: FaceReading } | { available: false }

/**
 * Analiza una foto. Si el detector nativo no está en la app (por ejemplo, en Expo Go) devuelve `available: false`
 * y el flujo continúa sin la prueba de vida: el servidor la registra como "no realizada".
 */
export async function analyzeFace(uri: string, imageWidth: number, imageHeight: number, mode: 'fast' | 'accurate' = 'fast'): Promise<FaceAnalysis> {
  try {
    const faces = await FaceDetection.detect(uri, {
      performanceMode: mode,
      classificationMode: 'all',
      landmarkMode: 'none',
      contourMode: 'none',
      minFaceSize: 0.1,
    })

    const main = [...faces].sort((a, b) => b.frame.width * b.frame.height - a.frame.width * a.frame.height)[0]
    if (!main) {
      return { available: true, reading: { faces: 0, yaw: 0, roll: 0, eyesOpen: null, size: 0, offCenter: 1 } }
    }

    const eyes = [main.leftEyeOpenProbability, main.rightEyeOpenProbability].filter((v): v is number => typeof v === 'number' && v >= 0)
    const dx = (main.frame.left + main.frame.width / 2 - imageWidth / 2) / imageWidth
    const dy = (main.frame.top + main.frame.height / 2 - imageHeight / 2) / imageWidth

    return {
      available: true,
      reading: {
        faces: faces.length,
        yaw: main.rotationY,
        roll: main.rotationZ,
        eyesOpen: eyes.length === 2 ? Math.min(eyes[0] as number, eyes[1] as number) : null,
        size: main.frame.width / imageWidth,
        offCenter: Math.hypot(dx, dy),
      },
    }
  } catch {
    return { available: false }
  }
}

/** Indicación en vivo para el usuario si el rostro aún no está bien colocado; null cuando ya es válido. */
export function frontProblem(r: FaceReading, requireEyesOpen = true): string | null {
  if (r.faces === 0) return 'Buscando tu rostro…'
  if (r.faces > 1) return 'Debes aparecer solo tú'
  // La foto del sensor es más ancha que lo que se ve en pantalla (la vista previa se recorta), por eso un rostro
  // bien colocado en el óvalo ocupa una fracción moderada del ancho de la foto: los límites son holgados a propósito.
  if (r.size < 0.17) return 'Acércate un poco'
  if (r.size > 0.95) return 'Aléjate un poco'
  if (r.offCenter > 0.32) return 'Centra tu rostro en el óvalo'
  if (Math.abs(r.yaw) > 22 || Math.abs(r.roll) > 28) return 'Mira de frente, sin inclinar la cabeza'
  if (requireEyesOpen && r.eyesOpen !== null && r.eyesOpen < 0.3) return 'Mantén los ojos abiertos'
  return null
}
