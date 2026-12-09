/**
 * Identidad visual de la empresa en la interfaz. A partir de sus dos colores se derivan todos los tonos
 * que usa la aplicación (fondos, botones, resaltados) sobreescribiendo las variables de la paleta.
 * Las reglas de contraste replican las del servidor para avisar antes de guardar.
 */

const BRAND_VARS = ['50', '100', '600', '700', '800', '900', '950'] as const
const ACCENT_VARS = ['50', '100', '400', '500', '600', '700'] as const

/** Identidad de Dess-Ti (proveedor de la plataforma): el azul de su logo. Inicio de sesión, super administrador y pantallas públicas. */
export const DESSTI_PRIMARY = '#1E3A8A'
export const DESSTI_ACCENT = '#60A5FA'

/** Colores con los que arranca una empresa nueva hasta que elige los suyos: los de Dess-Ti. */
export const DEFAULT_PRIMARY = DESSTI_PRIMARY
export const DEFAULT_ACCENT = DESSTI_ACCENT
export const DESSTI_LOGO = '/brand/dessti-logo.png'
export const MIN_TEXT_CONTRAST = 4.5
export const MIN_GRAPHIC_CONTRAST = 3

export function isHex(value: string): boolean {
  return /^#[0-9a-fA-F]{6}$/.test(value)
}

function luminance(hex: string): number {
  const channel = (start: number) => {
    const c = parseInt(hex.slice(start, start + 2), 16) / 255
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
  }
  return 0.2126 * channel(1) + 0.7152 * channel(3) + 0.0722 * channel(5)
}

/** Contraste WCAG 2.1 entre dos colores (#RRGGBB). */
export function contrast(a: string, b: string): number {
  const la = luminance(a)
  const lb = luminance(b)
  return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05)
}

export interface BrandingProblem {
  field: 'primary' | 'accent'
  message: string
}

/** Mismas reglas que el servidor: texto blanco legible sobre el principal y acento distinguible. */
export function brandingProblems(primary: string, accent: string): BrandingProblem[] {
  const problems: BrandingProblem[] = []
  if (!isHex(primary)) problems.push({ field: 'primary', message: 'Usa el formato #RRGGBB.' })
  if (!isHex(accent)) problems.push({ field: 'accent', message: 'Usa el formato #RRGGBB.' })
  if (problems.length > 0) return problems
  if (contrast(primary, '#FFFFFF') < MIN_TEXT_CONTRAST) {
    problems.push({ field: 'primary', message: 'Es muy claro: el texto blanco no se leería encima. Elige un tono más oscuro.' })
  }
  if (contrast(accent, primary) < MIN_GRAPHIC_CONTRAST) {
    problems.push({ field: 'accent', message: 'Se confunde con el color principal. Elige un tono más brillante.' })
  }
  return problems
}

const mix = (color: string, other: 'white' | 'black', percent: number) =>
  `color-mix(in oklab, ${color} ${percent}%, ${other})`

/** Escalas derivadas de los colores de la empresa, en el formato de variables de Tailwind. */
export function brandingVariables(primary: string, accent: string): Record<string, string> {
  return {
    '--color-brand-950': mix(primary, 'black', 72),
    '--color-brand-900': primary,
    '--color-brand-800': mix(primary, 'white', 88),
    '--color-brand-700': mix(primary, 'white', 78),
    '--color-brand-600': mix(primary, 'white', 66),
    '--color-brand-100': mix(primary, 'white', 14),
    '--color-brand-50': mix(primary, 'white', 7),
    '--color-accent-400': mix(accent, 'white', 80),
    '--color-accent-500': accent,
    '--color-accent-600': mix(accent, 'black', 86),
    '--color-accent-700': mix(accent, 'black', 70),
    '--color-accent-100': mix(accent, 'white', 22),
    '--color-accent-50': mix(accent, 'white', 10),
  }
}

/** Aplica los colores sobre un elemento (por defecto, toda la página). */
export function applyBranding(primary: string, accent: string, target: HTMLElement = document.documentElement): void {
  for (const [name, value] of Object.entries(brandingVariables(primary, accent))) target.style.setProperty(name, value)
}

/** Vuelve a la identidad de Dessti (al cerrar sesión o para el super administrador). */
export function resetBranding(target: HTMLElement = document.documentElement): void {
  for (const shade of BRAND_VARS) target.style.removeProperty(`--color-brand-${shade}`)
  for (const shade of ACCENT_VARS) target.style.removeProperty(`--color-accent-${shade}`)
}
