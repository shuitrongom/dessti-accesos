/** Reglas de contraseña, alineadas con la política de Identity en el servidor. */
export const passwordRules: { label: string; test: (value: string) => boolean }[] = [
  { label: '12 caracteres o más', test: (v) => v.length >= 12 },
  { label: 'Una mayúscula', test: (v) => /[A-Z]/.test(v) },
  { label: 'Una minúscula', test: (v) => /[a-z]/.test(v) },
  { label: 'Un número', test: (v) => /\d/.test(v) },
  { label: 'Un símbolo', test: (v) => /[^a-zA-Z0-9]/.test(v) },
]

export function passwordChecks(value: string): { label: string; ok: boolean }[] {
  return passwordRules.map((rule) => ({ label: rule.label, ok: rule.test(value) }))
}
