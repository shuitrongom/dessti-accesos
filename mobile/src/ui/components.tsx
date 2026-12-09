import { Ionicons } from '@expo/vector-icons'
import { LinearGradient } from 'expo-linear-gradient'
import { useEffect, useRef, type ComponentProps, type ReactNode } from 'react'
import {
  ActivityIndicator,
  Animated,
  Easing,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  View,
  type StyleProp,
  type ViewStyle,
} from 'react-native'
import { useSafeAreaInsets } from 'react-native-safe-area-context'
import Svg, { Circle, Defs, G, Line, LinearGradient as SvgLinearGradient, Path, RadialGradient, Stop } from 'react-native-svg'
import { colors, gradients } from './theme'

export type IconName = ComponentProps<typeof Ionicons>['name']

export function Icon({ name, size = 20, color = colors.text }: { name: IconName; size?: number; color?: string }) {
  return <Ionicons name={name} size={size} color={color} />
}

/* ───────────── Fondo ───────────── */

/** Mancha de luz con degradado radial (sin bordes duros). Flota despacio con el driver nativo. */
function Glow({ id, size, color, top, left, delay, opacity = 0.5 }: { id: string; size: number; color: string; top: number; left: number; delay: number; opacity?: number }) {
  const t = useRef(new Animated.Value(0)).current
  useEffect(() => {
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(t, { toValue: 1, duration: 9000, delay, easing: Easing.inOut(Easing.sin), useNativeDriver: true }),
        Animated.timing(t, { toValue: 0, duration: 9000, easing: Easing.inOut(Easing.sin), useNativeDriver: true }),
      ]),
    )
    loop.start()
    return () => loop.stop()
  }, [t, delay])
  return (
    <Animated.View
      pointerEvents="none"
      style={{
        position: 'absolute',
        top,
        left,
        transform: [
          { translateY: t.interpolate({ inputRange: [0, 1], outputRange: [0, 36] }) },
          { translateX: t.interpolate({ inputRange: [0, 1], outputRange: [0, -24] }) },
        ],
      }}
    >
      <Svg width={size} height={size}>
        <Defs>
          <RadialGradient id={id} cx="50%" cy="50%" r="50%">
            <Stop offset="0" stopColor={color} stopOpacity={opacity} />
            <Stop offset="1" stopColor={color} stopOpacity={0} />
          </RadialGradient>
        </Defs>
        <Circle cx={size / 2} cy={size / 2} r={size / 2} fill={`url(#${id})`} />
      </Svg>
    </Animated.View>
  )
}

/** Trazos de circuito muy tenues: dan la textura "tecnológica" sin competir con el contenido. */
export function CircuitLines({ width, height, opacity = 0.14 }: { width: number; height: number; opacity?: number }) {
  const stroke = '#7FB2FF'
  return (
    <Svg width={width} height={height} style={StyleSheet.absoluteFill} pointerEvents="none">
      <G stroke={stroke} strokeWidth={1} opacity={opacity} fill="none">
        <Path d={`M0 ${height * 0.3} H${width * 0.25} L${width * 0.32} ${height * 0.18} H${width * 0.62}`} />
        <Path d={`M${width} ${height * 0.62} H${width * 0.74} L${width * 0.68} ${height * 0.78} H${width * 0.4}`} />
        <Path d={`M${width * 0.1} ${height} V${height * 0.84} L${width * 0.18} ${height * 0.76} H${width * 0.44}`} />
        <Path d={`M${width * 0.86} 0 V${height * 0.2} L${width * 0.92} ${height * 0.28} V${height * 0.4}`} />
      </G>
      <G fill={stroke} opacity={opacity * 2}>
        <Circle cx={width * 0.62} cy={height * 0.18} r={2.5} />
        <Circle cx={width * 0.4} cy={height * 0.78} r={2.5} />
        <Circle cx={width * 0.44} cy={height * 0.76} r={2.5} />
        <Circle cx={width * 0.92} cy={height * 0.4} r={2.5} />
      </G>
      <G stroke={stroke} strokeWidth={0.5} opacity={opacity * 0.6}>
        {Array.from({ length: 8 }).map((_, i) => (
          <Line key={i} x1={0} y1={(height / 8) * i} x2={width} y2={(height / 8) * i} />
        ))}
      </G>
    </Svg>
  )
}

export function Screen({ children, padded = true, top = true }: { children: ReactNode; padded?: boolean; top?: boolean }) {
  const insets = useSafeAreaInsets()
  return (
    <View style={{ flex: 1, backgroundColor: colors.bg }}>
      <LinearGradient colors={gradients.background} style={StyleSheet.absoluteFill} />
      <Glow id="g1" size={460} color="#2F5BE0" top={-170} left={-170} delay={0} opacity={0.55} />
      <Glow id="g2" size={420} color="#22D3EE" top={380} left={150} delay={2500} opacity={0.22} />
      <Glow id="g3" size={380} color="#7C3AED" top={640} left={-190} delay={4500} opacity={0.2} />
      <View style={{ flex: 1, paddingTop: top ? insets.top + 6 : 0, paddingHorizontal: padded ? 20 : 0 }}>{children}</View>
    </View>
  )
}

/** Contenedor con scroll y padding uniforme para las pantallas de las pestañas. */
export function Page({ children, refreshControl }: { children: ReactNode; refreshControl?: ComponentProps<typeof ScrollView>['refreshControl'] }) {
  return (
    <Screen padded={false}>
      <ScrollView
        contentContainerStyle={{ paddingHorizontal: 18, paddingBottom: 36, gap: 14 }}
        showsVerticalScrollIndicator={false}
        {...(refreshControl ? { refreshControl } : {})}
      >
        {children}
      </ScrollView>
    </Screen>
  )
}

/* ───────────── Superficies ───────────── */

export function GlassCard({ children, style, glow }: { children: ReactNode; style?: StyleProp<ViewStyle>; glow?: string }) {
  return (
    <LinearGradient
      colors={[glow ?? 'rgba(255,255,255,0.28)', 'rgba(255,255,255,0.05)', 'rgba(255,255,255,0.12)']}
      start={{ x: 0, y: 0 }}
      end={{ x: 1, y: 1 }}
      style={{ borderRadius: 22, padding: 1 }}
    >
      <View style={[{ backgroundColor: colors.panel, borderRadius: 21, padding: 16 }, style]}>{children}</View>
    </LinearGradient>
  )
}

/** Encabezado de pantalla, equivalente al banner azul de la web. */
export function Hero({ eyebrow, title, subtitle, right }: { eyebrow?: string; title: string; subtitle?: string; right?: ReactNode }) {
  return (
    <LinearGradient colors={gradients.hero} start={{ x: 0, y: 0 }} end={{ x: 1, y: 1 }} style={styles.hero}>
      <CircuitLines width={360} height={150} />
      {eyebrow ? (
        <View style={styles.eyebrow}>
          <View style={styles.eyebrowDot} />
          <Text style={styles.eyebrowText}>{eyebrow}</Text>
        </View>
      ) : null}
      <View style={{ flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 10 }}>
        <View style={{ flex: 1 }}>
          <Text style={styles.heroTitle}>{title}</Text>
          {subtitle ? <Text style={styles.heroSub}>{subtitle}</Text> : null}
        </View>
        {right}
      </View>
    </LinearGradient>
  )
}

export function SectionTitle({ children, right }: { children: ReactNode; right?: ReactNode }) {
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', marginTop: 4 }}>
      <Text style={styles.sectionTitle}>{children}</Text>
      {right}
    </View>
  )
}

export function StatCard({ icon, label, value, sub, tint = colors.primary }: { icon: IconName; label: string; value: string; sub?: string; tint?: string }) {
  return (
    <View style={styles.stat}>
      <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'flex-start' }}>
        <Text style={styles.statLabel}>{label}</Text>
        <View style={[styles.statIcon, { backgroundColor: `${tint}26` }]}>
          <Icon name={icon} size={16} color={tint} />
        </View>
      </View>
      <Text style={styles.statValue}>{value}</Text>
      {sub ? <Text style={styles.statSub}>{sub}</Text> : null}
    </View>
  )
}

export function Chips<T extends string>({ options, value, onChange }: { options: { key: T; label: string }[]; value: T; onChange: (key: T) => void }) {
  return (
    <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: 8, paddingRight: 18 }}>
      {options.map((o) => {
        const active = o.key === value
        return (
          <Pressable key={o.key} onPress={() => onChange(o.key)} style={[styles.chip, active && styles.chipActive]}>
            <Text style={{ color: active ? '#fff' : colors.muted, fontWeight: '700', fontSize: 13 }}>{o.label}</Text>
          </Pressable>
        )
      })}
    </ScrollView>
  )
}

export function Pill({ label, color }: { label: string; color: string }) {
  return (
    <View style={{ backgroundColor: `${color}26`, borderColor: `${color}55`, borderWidth: 1, paddingHorizontal: 10, paddingVertical: 3, borderRadius: 10 }}>
      <Text style={{ color, fontSize: 12, fontWeight: '800' }}>{label}</Text>
    </View>
  )
}

/* ───────────── Gráficas ───────────── */

const AnimatedCircle = Animated.createAnimatedComponent(Circle)

/** Anillo de progreso con degradado. */
export function Ring({ size, stroke, progress, children, from = '#5B8CFF', to = '#22D3EE' }: { size: number; stroke: number; progress: number; children?: ReactNode; from?: string; to?: string }) {
  const radius = (size - stroke) / 2
  const circumference = 2 * Math.PI * radius
  const value = useRef(new Animated.Value(0)).current
  useEffect(() => {
    Animated.timing(value, { toValue: Math.min(1, Math.max(0, progress)), duration: 900, easing: Easing.out(Easing.cubic), useNativeDriver: false }).start()
  }, [progress, value])
  const offset = value.interpolate({ inputRange: [0, 1], outputRange: [circumference, 0] })
  return (
    <View style={{ width: size, height: size, alignItems: 'center', justifyContent: 'center' }}>
      <Svg width={size} height={size} style={StyleSheet.absoluteFill}>
        <Defs>
          <SvgLinearGradient id="ringGrad" x1="0" y1="0" x2="1" y2="1">
            <Stop offset="0" stopColor={from} />
            <Stop offset="1" stopColor={to} />
          </SvgLinearGradient>
        </Defs>
        <Circle cx={size / 2} cy={size / 2} r={radius} stroke="rgba(255,255,255,0.1)" strokeWidth={stroke} fill="none" />
        <AnimatedCircle
          cx={size / 2}
          cy={size / 2}
          r={radius}
          stroke="url(#ringGrad)"
          strokeWidth={stroke}
          strokeLinecap="round"
          fill="none"
          strokeDasharray={`${circumference} ${circumference}`}
          strokeDashoffset={offset}
          rotation={-90}
          origin={`${size / 2}, ${size / 2}`}
        />
      </Svg>
      {children}
    </View>
  )
}

/** Dona con varios segmentos. */
export function Donut({ size, stroke, segments, children }: { size: number; stroke: number; segments: { value: number; color: string }[]; children?: ReactNode }) {
  const radius = (size - stroke) / 2
  const circumference = 2 * Math.PI * radius
  const total = segments.reduce((s, x) => s + x.value, 0)
  let consumed = 0
  return (
    <View style={{ width: size, height: size, alignItems: 'center', justifyContent: 'center' }}>
      <Svg width={size} height={size} style={StyleSheet.absoluteFill}>
        <Circle cx={size / 2} cy={size / 2} r={radius} stroke="rgba(255,255,255,0.1)" strokeWidth={stroke} fill="none" />
        {total > 0
          ? segments.map((s, i) => {
            const length = (s.value / total) * circumference
            const dash = `${Math.max(0, length - 3)} ${circumference}`
            const rotation = -90 + (consumed / total) * 360
            consumed += s.value
            return s.value > 0 ? (
              <Circle
                key={i}
                cx={size / 2}
                cy={size / 2}
                r={radius}
                stroke={s.color}
                strokeWidth={stroke}
                strokeLinecap="round"
                fill="none"
                strokeDasharray={dash}
                rotation={rotation}
                origin={`${size / 2}, ${size / 2}`}
              />
            ) : null
          })
          : null}
      </Svg>
      {children}
    </View>
  )
}

/* ───────────── Controles ───────────── */

export function PrimaryButton({
  label,
  onPress,
  loading,
  disabled,
  variant = 'primary',
  icon,
}: {
  label: string
  onPress: () => void
  loading?: boolean
  disabled?: boolean
  variant?: 'primary' | 'success' | 'danger' | 'ghost'
  icon?: IconName
}) {
  const inactive = disabled || loading
  if (variant === 'ghost') {
    return (
      <Pressable onPress={onPress} disabled={inactive} style={({ pressed }) => [styles.ghost, { opacity: inactive ? 0.5 : pressed ? 0.7 : 1 }]}>
        <Text style={styles.ghostText}>{label}</Text>
      </Pressable>
    )
  }
  return (
    <Pressable onPress={onPress} disabled={inactive} style={({ pressed }) => ({ opacity: inactive ? 0.55 : 1, transform: [{ scale: pressed ? 0.98 : 1 }] })}>
      <LinearGradient colors={gradients[variant]} start={{ x: 0, y: 0 }} end={{ x: 1, y: 1 }} style={styles.button}>
        {loading ? (
          <ActivityIndicator color="#fff" />
        ) : (
          <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
            {icon ? <Icon name={icon} size={20} color="#fff" /> : null}
            <Text style={styles.buttonText}>{label}</Text>
          </View>
        )}
      </LinearGradient>
    </Pressable>
  )
}

export function ErrorText({ message }: { message: string | null }) {
  if (!message) return null
  return (
    <View style={styles.error}>
      <Icon name="alert-circle-outline" size={18} color="#FECACA" />
      <Text style={{ color: '#FECACA', fontSize: 14, flex: 1 }}>{message}</Text>
    </View>
  )
}

export function Notice({ text, tone }: { text: string; tone: 'ok' | 'warn' }) {
  const color = tone === 'ok' ? colors.success : colors.warning
  return (
    <View style={{ flexDirection: 'row', gap: 8, alignItems: 'center', backgroundColor: `${color}1F`, borderColor: `${color}55`, borderWidth: 1, borderRadius: 14, padding: 12 }}>
      <Icon name={tone === 'ok' ? 'checkmark-circle-outline' : 'warning-outline'} size={18} color={color} />
      <Text style={{ color, fontSize: 14, flex: 1, fontWeight: '600' }}>{text}</Text>
    </View>
  )
}

export function Empty({ icon, title, hint }: { icon: IconName; title: string; hint?: string }) {
  return (
    <View style={{ alignItems: 'center', paddingVertical: 28, gap: 6 }}>
      <Icon name={icon} size={34} color={colors.faint} />
      <Text style={{ color: colors.text, fontWeight: '700', fontSize: 16 }}>{title}</Text>
      {hint ? <Text style={{ color: colors.muted, fontSize: 13, textAlign: 'center' }}>{hint}</Text> : null}
    </View>
  )
}

const styles = StyleSheet.create({
  hero: { borderRadius: 24, padding: 18, overflow: 'hidden', borderWidth: 1, borderColor: 'rgba(255,255,255,0.14)', gap: 10 },
  eyebrow: {
    alignSelf: 'flex-start',
    flexDirection: 'row',
    alignItems: 'center',
    gap: 6,
    backgroundColor: 'rgba(255,255,255,0.1)',
    borderColor: 'rgba(255,255,255,0.2)',
    borderWidth: 1,
    borderRadius: 20,
    paddingHorizontal: 10,
    paddingVertical: 4,
  },
  eyebrowDot: { width: 6, height: 6, borderRadius: 3, backgroundColor: colors.accent },
  eyebrowText: { color: '#BFD3FF', fontSize: 11, fontWeight: '800', letterSpacing: 1 },
  heroTitle: { color: '#fff', fontSize: 26, fontWeight: '800', letterSpacing: 0.2 },
  heroSub: { color: '#BFD3FF', fontSize: 13, marginTop: 2 },
  sectionTitle: { color: colors.muted, fontSize: 12, fontWeight: '800', letterSpacing: 1, textTransform: 'uppercase' },
  stat: {
    flexGrow: 1,
    flexBasis: '47%',
    backgroundColor: colors.panel,
    borderColor: colors.cardBorder,
    borderWidth: 1,
    borderRadius: 18,
    padding: 14,
    gap: 6,
  },
  statLabel: { color: colors.muted, fontSize: 12, fontWeight: '700' },
  statIcon: { width: 28, height: 28, borderRadius: 9, alignItems: 'center', justifyContent: 'center' },
  statValue: { color: colors.text, fontSize: 24, fontWeight: '800' },
  statSub: { color: colors.faint, fontSize: 11 },
  chip: {
    paddingHorizontal: 14,
    height: 36,
    borderRadius: 18,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: colors.card,
    borderColor: colors.cardBorder,
    borderWidth: 1,
  },
  chipActive: { backgroundColor: colors.primaryDark, borderColor: '#7FA2FF' },
  button: { height: 54, borderRadius: 16, alignItems: 'center', justifyContent: 'center', paddingHorizontal: 20 },
  buttonText: { color: '#fff', fontSize: 16, fontWeight: '800', letterSpacing: 0.3 },
  ghost: { height: 46, alignItems: 'center', justifyContent: 'center' },
  ghostText: { color: colors.muted, fontSize: 15, fontWeight: '700' },
  error: {
    flexDirection: 'row',
    gap: 8,
    alignItems: 'center',
    backgroundColor: 'rgba(248,113,113,0.16)',
    borderColor: 'rgba(248,113,113,0.4)',
    borderWidth: 1,
    borderRadius: 14,
    padding: 12,
  },
})
