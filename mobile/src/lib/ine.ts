import TextRecognition from '@react-native-ml-kit/text-recognition'

/** Datos leídos de la credencial. Todo se reconoce en el teléfono; el servidor vuelve a validar cada campo. */
export interface IneReading {
  fullName: string | null
  curp: string | null
  electorKey: string | null
  validUntilYear: number | null
  cic: string | null
  citizenId: string | null
  mrz: [string, string, string] | null
}

export const emptyReading: IneReading = { fullName: null, curp: null, electorKey: null, validUntilYear: null, cic: null, citizenId: null, mrz: null }

const CURP = /[A-Z][AEIOUX][A-Z]{2}\d{2}(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01])[HMX][A-Z]{5}[A-Z\d]\d/
const ELECTOR_KEY = /[A-Z]{6}\d{8}[HM]\d{3}/

/** Corrige confusiones típicas del reconocimiento en zonas numéricas (O→0, I→1, etc.). */
function digits(value: string): string {
  return value.replace(/O/g, '0').replace(/[IL]/g, '1').replace(/S/g, '5').replace(/B/g, '8')
}

async function lines(uri: string): Promise<string[]> {
  try {
    const result = await TextRecognition.recognize(uri)
    return result.blocks.flatMap((b) => b.lines.map((l) => l.text.trim())).filter(Boolean)
  } catch {
    // Sin el módulo nativo (Expo Go) no hay lectura automática: la persona captura a mano.
    return []
  }
}

/** Frente: nombre, CURP, clave de elector y vigencia. */
export async function readFront(uri: string): Promise<Partial<IneReading>> {
  const text = await lines(uri)
  const upper = text.map((t) => t.toUpperCase())
  const joined = upper.join(' ').replace(/\s+/g, ' ')
  const compact = joined.replace(/\s/g, '')

  const curp = compact.match(CURP)?.[0] ?? null
  const electorKey = compact.match(ELECTOR_KEY)?.[0] ?? null

  // Vigencia: "VIGENCIA 2030" o "2020 - 2030" (se toma el año mayor razonable).
  const years = [...joined.matchAll(/\b(20\d{2})\b/g)].map((m) => Number(m[1])).filter((y) => y >= 2015 && y <= 2050)
  const vigenciaIndex = upper.findIndex((t) => t.includes('VIGENCIA'))
  const nearVigencia = vigenciaIndex >= 0 ? [...(upper.slice(vigenciaIndex, vigenciaIndex + 2).join(' ').matchAll(/\b(20\d{2})\b/g))].map((m) => Number(m[1])) : []
  const validUntilYear = (nearVigencia.length ? Math.max(...nearVigencia) : years.length ? Math.max(...years) : null) ?? null

  // Nombre: renglones entre "NOMBRE" y "DOMICILIO" (apellido paterno, materno y nombres).
  const start = upper.findIndex((t) => t.startsWith('NOMBRE'))
  const end = upper.findIndex((t, i) => i > start && t.startsWith('DOMICILIO'))
  let fullName: string | null = null
  if (start >= 0) {
    const parts = upper
      .slice(start, end > start ? end : start + 4)
      .map((t) => t.replace(/^NOMBRE/, '').replace(/SEXO\s*[HM]/, '').trim())
      .filter((t) => /^[A-ZÁÉÍÓÚÑÜ ]{2,}$/.test(t))
    if (parts.length) fullName = parts.join(' ')
  }

  return { fullName, curp, electorKey, validUntilYear }
}

/** Reverso: los tres renglones de la zona de lectura mecánica (IDMEX…). */
export async function readBack(uri: string): Promise<Partial<IneReading>> {
  const text = await lines(uri)
  const candidates = text.map((t) => t.toUpperCase().replace(/\s/g, '').replace(/[«‹]/g, '<'))
  const start = candidates.findIndex((t) => t.startsWith('IDMEX'))
  if (start < 0) return { mrz: null }

  const mrz = candidates.slice(start, start + 3).map((t) => t.replace(/[^A-Z0-9<]/g, '').padEnd(30, '<').slice(0, 30)) as [string, string, string]
  if (mrz.length !== 3) return { mrz: null }

  // Las dos primeras líneas son mayormente numéricas: se corrigen confusiones de letras por dígitos.
  mrz[0] = `IDMEX${digits(mrz[0].slice(5, 15))}${mrz[0].slice(15)}`
  mrz[1] = `${digits(mrz[1].slice(0, 7))}${mrz[1][7] ?? '<'}${digits(mrz[1].slice(8, 15))}${mrz[1].slice(15)}`

  const cic = mrz[0].slice(5, 14).replace(/</g, '')
  const citizenId = mrz[0].slice(15).replace(/</g, '') || null
  return { mrz, cic: /^\d{9}$/.test(cic) ? cic : null, citizenId }
}
