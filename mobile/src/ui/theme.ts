export const colors = {
  bg: '#050B22',
  bgSoft: '#0B1A4A',
  panel: 'rgba(12,24,70,0.72)',
  card: 'rgba(255,255,255,0.06)',
  cardBorder: 'rgba(255,255,255,0.13)',
  text: '#F4F7FF',
  muted: '#9FB0DD',
  faint: '#6B7BB0',
  primary: '#4C7DFF',
  primaryDark: '#2F5BE0',
  accent: '#22D3EE',
  success: '#34D399',
  warning: '#FBBF24',
  danger: '#F87171',
  violet: '#A78BFA',
}

export const gradients = {
  background: ['#030818', '#091540', '#0E2A70'] as const,
  hero: ['#1B3A9E', '#142C7A', '#0B1A4A'] as const,
  primary: ['#5B8CFF', '#2F5BE0'] as const,
  success: ['#34D399', '#059669'] as const,
  danger: ['#F87171', '#DC2626'] as const,
  cyan: ['#22D3EE', '#4C7DFF'] as const,
}

export const kindLabels = {
  CheckIn: 'Entrada',
  MealStart: 'Salida a comer',
  MealEnd: 'Regreso de comer',
  CheckOut: 'Salida',
} as const

export const kindIcons = {
  CheckIn: 'log-in-outline',
  MealStart: 'restaurant-outline',
  MealEnd: 'return-down-back-outline',
  CheckOut: 'log-out-outline',
} as const

export const statusInfo = {
  OnTime: { label: 'Puntual', color: colors.success },
  Late: { label: 'Retardo', color: colors.warning },
  Absent: { label: 'Falta', color: colors.danger },
  Holiday: { label: 'Festivo', color: colors.accent },
  RestDay: { label: 'Descanso', color: colors.muted },
  NoSchedule: { label: 'Sin horario', color: colors.muted },
  Justified: { label: 'Justificado', color: colors.accent },
  Pending: { label: 'En curso', color: colors.primary },
} as const
