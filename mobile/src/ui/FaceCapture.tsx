import { CameraView, useCameraPermissions } from 'expo-camera'
import * as Haptics from 'expo-haptics'
import { ImageManipulator, SaveFormat } from 'expo-image-manipulator'
import { useCallback, useEffect, useRef, useState } from 'react'
import { Animated, Dimensions, Easing, Linking, Pressable, StyleSheet, Text, View } from 'react-native'
import { useSafeAreaInsets } from 'react-native-safe-area-context'
import Svg, { Defs, Ellipse, Mask, Rect } from 'react-native-svg'
import { analyzeFace, frontProblem } from '../lib/face'
import { Icon, PrimaryButton } from './components'
import { colors } from './theme'

export interface CapturedFace {
  /** Foto de frente ya reducida (~960 px). */
  uri: string
  /** La misma foto en base64, lista para enviarla al servidor. */
  base64: string
  /** true: pasó la prueba de vida (parpadeo); null: el detector del teléfono no está disponible y no se pudo evaluar. */
  liveness: boolean | null
}

type Phase = 'starting' | 'scanning' | 'success' | 'failed'

const { width: SCREEN_W } = Dimensions.get('window')
const OVAL_W = Math.min(SCREEN_W * 0.7, 280)
const OVAL_H = OVAL_W * 1.25
const sleep = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms))

/** Cuadros consecutivos bien colocados antes de pedir el parpadeo. */
const ALIGN_FRAMES = 2
/** Si tras este tiempo no se logra, se ofrece la foto manual sin esperar a que falle el escaneo. */
const OFFER_MANUAL_MS = 12_000
/** Tiempo máximo del escaneo completo. */
const SCAN_TIMEOUT_MS = 40_000
const BLINK_WINDOW_MS = 12_000

/**
 * Escaneo facial automático, sin botones:
 *   1. La cámara analiza cuadros en vivo y te guía ("acércate", "centra tu rostro", "mira de frente").
 *   2. Con el rostro bien colocado pide un parpadeo: la prueba de vida (una foto fija no parpadea).
 *   3. Al detectar el parpadeo toma la foto final por sí sola.
 * El análisis se hace en el teléfono con ML Kit; solo se sube la foto de frente.
 */
export function FaceCapture({ title, subtitle, onCaptured, onCancel }: { title: string; subtitle?: string; onCaptured: (face: CapturedFace) => void; onCancel: () => void }) {
  const insets = useSafeAreaInsets()
  const [permission, requestPermission] = useCameraPermissions()
  const camera = useRef<CameraView>(null)
  const alive = useRef(true)
  const run = useRef(0)
  const [ready, setReady] = useState(false)
  const [phase, setPhase] = useState<Phase>('starting')
  const [hint, setHint] = useState('Coloca tu rostro dentro del óvalo')
  const [step, setStep] = useState<'align' | 'blink'>('align')
  const [progress, setProgress] = useState(0)
  const [problem, setProblem] = useState(false)
  const pulse = useRef(new Animated.Value(0)).current
  const scanLine = useRef(new Animated.Value(0)).current

  useEffect(() => {
    alive.current = true
    const breathe = Animated.loop(
      Animated.sequence([
        Animated.timing(pulse, { toValue: 1, duration: 1100, easing: Easing.inOut(Easing.sin), useNativeDriver: true }),
        Animated.timing(pulse, { toValue: 0, duration: 1100, easing: Easing.inOut(Easing.sin), useNativeDriver: true }),
      ]),
    )
    const sweep = Animated.loop(Animated.timing(scanLine, { toValue: 1, duration: 2200, easing: Easing.inOut(Easing.quad), useNativeDriver: true }))
    breathe.start()
    sweep.start()
    return () => {
      alive.current = false
      run.current++
      breathe.stop()
      sweep.stop()
    }
  }, [pulse, scanLine])

  /** Cuadro de análisis: pequeño y silencioso. */
  const grabFrame = async () => {
    const photo = await camera.current?.takePictureAsync({ quality: 0.3, exif: false, shutterSound: false })
    if (!photo) throw new Error('sin foto')
    const context = ImageManipulator.manipulate(photo.uri)
    context.resize({ width: 640 })
    const small = await (await context.renderAsync()).saveAsync({ compress: 0.6, format: SaveFormat.JPEG })
    return { uri: small.uri, width: small.width, height: small.height }
  }

  /** Foto final, más nítida, reducida y en base64. */
  const finalPhoto = async () => {
    const photo = await camera.current?.takePictureAsync({ quality: 0.85, exif: false, shutterSound: false })
    if (!photo) throw new Error('sin foto')
    const context = ImageManipulator.manipulate(photo.uri)
    context.resize({ width: 960 })
    const small = await (await context.renderAsync()).saveAsync({ compress: 0.78, format: SaveFormat.JPEG, base64: true })
    return { uri: small.uri, base64: small.base64 ?? '', width: small.width, height: small.height }
  }

  const [failures, setFailures] = useState(0)
  const [slow, setSlow] = useState(false)
  const lastSeenFaces = useRef(0)

  const fail = useCallback((text: string) => {
    void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error)
    setHint(text)
    setPhase('failed')
    setFailures((n) => n + 1)
  }, [])

  /**
   * Respaldo cuando el escaneo automático no logra completarse en dos intentos (poca luz, un equipo con cámara
   * lenta, etc.): foto con cuenta regresiva. Queda registrada sin prueba de vida, para que el responsable la revise.
   */
  const manual = async () => {
    try {
      run.current++
      setPhase('scanning')
      setProblem(false)
      setStep('align')
      for (let n = 3; n >= 1; n--) {
        setHint(`Mira de frente… ${n}`)
        setProgress((4 - n) / 4)
        void Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light)
        await sleep(900)
        if (!alive.current) return
      }
      const photo = await finalPhoto()
      if (!photo.base64) throw new Error('sin imagen')
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
      setPhase('success')
      setProgress(1)
      setHint('¡Foto tomada!')
      await sleep(450)
      if (alive.current) onCaptured({ uri: photo.uri, base64: photo.base64, liveness: null })
    } catch {
      fail('No se pudo tomar la foto. Revisa el permiso de la cámara e inténtalo de nuevo.')
    }
  }

  const scan = useCallback(async () => {
    const id = ++run.current
    const active = () => alive.current && run.current === id
    setPhase('scanning')
    setStep('align')
    setProgress(0)
    setProblem(false)
    setSlow(false)
    setHint('Coloca tu rostro dentro del óvalo')

    const startedAt = Date.now()
    let aligned = 0
    let stage: 'align' | 'blink' = 'align'
    let closedSeen = false
    let blinkUntil = 0

    const done = async (liveness: boolean | null) => {
      const photo = await finalPhoto()
      if (!active()) return false
      if (liveness !== null) {
        // La foto final también debe ser válida (rostro de frente, ojos abiertos).
        const check = await analyzeFace(photo.uri, photo.width, photo.height, 'accurate')
        if (check.available && frontProblem(check.reading, true)) return false
      }
      if (!photo.base64) return false
      void Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success)
      setPhase('success')
      setProgress(1)
      setHint('¡Verificado!')
      await sleep(550)
      if (alive.current) onCaptured({ uri: photo.uri, base64: photo.base64, liveness })
      return true
    }

    while (active()) {
      if (Date.now() - startedAt > OFFER_MANUAL_MS) setSlow(true)
      if (Date.now() - startedAt > SCAN_TIMEOUT_MS) {
        return fail(
          lastSeenFaces.current === 0
            ? 'No detectamos tu rostro. Ponte de frente a la luz y quítate lentes oscuros o cubrebocas. También puedes tomar la foto manualmente.'
            : 'No logramos completar la verificación. Mantén tu rostro dentro del óvalo, de frente. También puedes tomar la foto manualmente.',
        )
      }

      let reading: Awaited<ReturnType<typeof analyzeFace>>
      try {
        const frame = await grabFrame()
        if (!active()) return
        reading = await analyzeFace(frame.uri, frame.width, frame.height, 'fast')
      } catch {
        await sleep(250)
        continue
      }
      if (!active()) return

      // Sin detector en el teléfono (Expo Go): se toma la foto sola, sin prueba de vida.
      if (!reading.available) {
        setHint('Mantén tu rostro en el óvalo')
        setProgress(0.6)
        await sleep(1800)
        if (!active()) return
        try {
          if (await done(null)) return
        } catch {
          return fail('No se pudo tomar la selfie. Inténtalo de nuevo.')
        }
        continue
      }

      const r = reading.reading
      lastSeenFaces.current = r.faces

      if (stage === 'align') {
        const issue = frontProblem(r, true)
        if (issue) {
          aligned = 0
          setProblem(r.faces > 0)
          setProgress(0)
          setHint(issue)
          continue
        }
        aligned++
        setProblem(false)
        setProgress((aligned / ALIGN_FRAMES) * 0.6)
        setHint('Perfecto, no te muevas')
        if (aligned >= ALIGN_FRAMES) {
          // Sin lectura de ojos no hay parpadeo que verificar: se toma la foto y la prueba de vida queda como "no realizada".
          if (r.eyesOpen === null) {
            try {
              if (await done(null)) return
            } catch {
              return fail('No se pudo tomar la selfie. Inténtalo de nuevo.')
            }
            aligned = 0
            continue
          }
          stage = 'blink'
          closedSeen = false
          blinkUntil = Date.now() + BLINK_WINDOW_MS
          setStep('blink')
          setProgress(0.7)
          setHint('Parpadea despacio')
          void Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Medium)
        }
        continue
      }

      // Etapa de parpadeo: ojos cerrados y luego abiertos de nuevo.
      if (r.faces !== 1 || Math.abs(r.yaw) > 28) {
        setHint('Mira de frente a la cámara')
        continue
      }
      if (r.eyesOpen !== null && r.eyesOpen < 0.5) {
        closedSeen = true
        setProgress(0.85)
      } else if (closedSeen && r.eyesOpen !== null && r.eyesOpen > 0.55) {
        setHint('No te muevas…')
        try {
          if (await done(true)) return
        } catch {
          return fail('No se pudo tomar la selfie. Inténtalo de nuevo.')
        }
        // La foto final no sirvió: se vuelve a alinear.
        stage = 'align'
        aligned = 0
        closedSeen = false
        setStep('align')
        setHint('Mira de frente con los ojos abiertos')
        continue
      }
      if (Date.now() > blinkUntil) {
        // El parpadeo es muy breve y algunos equipos no lo alcanzan a captar: en lugar de dejar a la persona
        // atorada, se toma la foto y la prueba de vida queda como "no realizada" para que el responsable la revise.
        setHint('No te muevas…')
        try {
          if (await done(null)) return
        } catch {
          return fail('No se pudo tomar la selfie. Inténtalo de nuevo.')
        }
        stage = 'align'
        aligned = 0
        setStep('align')
        setProgress(0)
        setHint('Mira de frente a la cámara')
      }
    }
  }, [fail, onCaptured])

  // El escaneo arranca solo cuando la cámara está lista.
  useEffect(() => {
    if (ready && permission?.granted && phase === 'starting') void scan()
  }, [ready, permission?.granted, phase, scan])

  const ringColor = phase === 'success' ? colors.success : phase === 'failed' ? colors.danger : problem ? colors.warning : phase === 'scanning' && progress > 0 ? colors.accent : '#FFFFFF'
  const cx = SCREEN_W / 2
  const ovalTop = insets.top + 100
  const cy = ovalTop + OVAL_H / 2

  if (!permission) return <View style={styles.root} />

  if (!permission.granted) {
    return (
      <View style={[styles.root, { paddingTop: insets.top + 20, paddingHorizontal: 28, justifyContent: 'center', gap: 18 }]}>
        <View style={{ alignItems: 'center', gap: 12 }}>
          <Icon name="camera-outline" size={56} color={colors.accent} />
          <Text style={styles.title}>Permiso de cámara</Text>
          <Text style={[styles.sub, { textAlign: 'center' }]}>
            Usamos la cámara frontal solo para tu selfie de verificación al registrar tu asistencia. No accedemos a tus fotos ni a tu galería.
          </Text>
        </View>
        <PrimaryButton
          label={permission.canAskAgain ? 'Permitir cámara' : 'Abrir ajustes'}
          onPress={() => (permission.canAskAgain ? void requestPermission() : void Linking.openSettings())}
        />
        <PrimaryButton label="Cancelar" variant="ghost" onPress={onCancel} />
      </View>
    )
  }

  return (
    <View style={styles.root}>
      <CameraView ref={camera} style={StyleSheet.absoluteFill} facing="front" mirror onCameraReady={() => setReady(true)} />

      {/* Máscara: oscurece todo menos el óvalo donde debe verse el rostro. */}
      <Svg style={StyleSheet.absoluteFill} width="100%" height="100%" pointerEvents="none">
        <Defs>
          <Mask id="hole">
            <Rect width="100%" height="100%" fill="#fff" />
            <Ellipse cx={cx} cy={cy} rx={OVAL_W / 2} ry={OVAL_H / 2} fill="#000" />
          </Mask>
        </Defs>
        <Rect width="100%" height="100%" fill="rgba(3,8,24,0.86)" mask="url(#hole)" />
      </Svg>

      <Animated.View
        pointerEvents="none"
        style={{
          position: 'absolute',
          left: cx - OVAL_W / 2 - 4,
          top: ovalTop - 4,
          width: OVAL_W + 8,
          height: OVAL_H + 8,
          borderRadius: (OVAL_W + 8) / 2,
          borderWidth: 3,
          borderColor: ringColor,
          opacity: pulse.interpolate({ inputRange: [0, 1], outputRange: [0.65, 1] }),
          transform: [{ scale: pulse.interpolate({ inputRange: [0, 1], outputRange: [1, 1.02] }) }],
        }}
      />

      {/* Línea de barrido: indica que está escaneando. */}
      {phase === 'scanning' ? (
        <View pointerEvents="none" style={{ position: 'absolute', left: cx - OVAL_W / 2 + 14, width: OVAL_W - 28, top: ovalTop, height: OVAL_H, overflow: 'hidden', borderRadius: OVAL_W / 2 }}>
          <Animated.View
            style={{
              height: 3,
              borderRadius: 2,
              backgroundColor: colors.accent,
              opacity: 0.85,
              transform: [{ translateY: scanLine.interpolate({ inputRange: [0, 1], outputRange: [0, OVAL_H - 3] }) }],
            }}
          />
        </View>
      ) : null}

      <View style={[styles.header, { paddingTop: insets.top + 10 }]}>
        <View style={{ flex: 1 }}>
          <Text style={styles.title}>{title}</Text>
          {subtitle ? <Text style={styles.sub}>{subtitle}</Text> : null}
        </View>
        <Pressable onPress={onCancel} hitSlop={14} disabled={phase === 'success'} style={{ opacity: phase === 'success' ? 0.3 : 1 }}>
          <Icon name="close-circle" size={32} color="#fff" />
        </Pressable>
      </View>

      <View style={[styles.footer, { paddingBottom: insets.bottom + 18 }]}>
        <Text style={[styles.prompt, phase === 'failed' && { color: '#FCA5A5', fontSize: 18 }, problem && phase === 'scanning' && { color: '#FDE68A' }]}>{hint}</Text>

        {phase === 'scanning' || phase === 'success' ? (
          <View style={styles.track}>
            <View style={[styles.fill, { width: `${Math.round(progress * 100)}%`, backgroundColor: phase === 'success' ? colors.success : colors.accent }]} />
          </View>
        ) : null}

        {phase === 'scanning' ? (
          <View style={styles.steps}>
            <View style={[styles.dot, { backgroundColor: colors.accent }]} />
            <View style={[styles.dot, { backgroundColor: step === 'blink' ? colors.accent : 'rgba(255,255,255,0.25)' }]} />
            <Text style={styles.stepText}>{step === 'align' ? 'Paso 1 de 2 · Colocación' : 'Paso 2 de 2 · Prueba en vivo'}</Text>
          </View>
        ) : null}

        {phase === 'failed' ? <PrimaryButton label="Intentar de nuevo" icon="refresh" onPress={() => void scan()} /> : null}
        {(phase === 'failed' && failures >= 1) || (phase === 'scanning' && slow) ? (
          <PrimaryButton label="Tomar la foto manualmente" variant="ghost" onPress={() => void manual()} />
        ) : null}
        {phase !== 'success' ? <Text style={styles.privacy}>Tu rostro se analiza en el teléfono. Solo se guarda la selfie de frente.</Text> : null}
      </View>
    </View>
  )
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: '#030818' },
  header: { position: 'absolute', top: 0, left: 0, right: 0, flexDirection: 'row', alignItems: 'flex-start', gap: 12, paddingHorizontal: 20 },
  title: { color: '#fff', fontSize: 22, fontWeight: '800' },
  sub: { color: '#C7D2FE', fontSize: 14, marginTop: 2 },
  footer: { position: 'absolute', bottom: 0, left: 0, right: 0, paddingHorizontal: 22, gap: 12, alignItems: 'stretch' },
  prompt: { color: '#fff', fontSize: 24, fontWeight: '800', textAlign: 'center' },
  privacy: { color: '#8EA2D6', fontSize: 12, textAlign: 'center' },
  track: { height: 6, borderRadius: 3, backgroundColor: 'rgba(255,255,255,0.15)', overflow: 'hidden' },
  fill: { height: 6, borderRadius: 3 },
  steps: { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 6 },
  dot: { width: 8, height: 8, borderRadius: 4 },
  stepText: { color: '#C7D2FE', fontSize: 12, marginLeft: 6 },
})
