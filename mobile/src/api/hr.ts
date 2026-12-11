import { api } from './client'

/* Recursos Humanos desde la app: comunicados, cuestionarios NOM-035, expediente propio e INE. */

export interface Communication {
  id: string
  title: string
  body: string
  requiresAcknowledgement: boolean
  publishedAtUtc: string
  archived: boolean
  readByMe: boolean
}

export interface Survey {
  id: string
  guide: 'I' | 'II' | 'III'
  title: string
  status: 'Open' | 'Closed'
  answeredByMe: boolean
}

export interface SurveyForm {
  id: string
  guide: 'I' | 'II' | 'III'
  title: string
  scale: string[]
  items: { number: number; text: string; section: string; condition: 'Customers' | 'Supervisor' | null }[]
}

export interface MyFile {
  employeeNumber: string
  fullName: string
  jobTitle: string | null
  department: string | null
  hiredOn: string
  seniorityYears: number
  profile: { curp: string | null; nss: string | null }
  documents: { id: string; type: string; fileName: string; expiresOn: string | null; status: 'NoExpiry' | 'Valid' | 'ExpiringSoon' | 'Expired' }[]
  trainings: { id: string; course: string; hours: number; completedOn: string; hasDc3: boolean }[]
}

export type IneStatus = 'Verified' | 'NeedsReview' | 'Rejected'

export interface IneVerification {
  id: string
  status: IneStatus
  fullName: string | null
  curp: string | null
  electorKey: string | null
  validUntilYear: number | null
  checks: { code: string; label: string; passed: boolean; detail: string | null; critical: boolean }[]
  capturedAtUtc: string
}

export interface IneSubmission {
  frontBase64: string
  backBase64: string
  fullName: string | null
  curp: string | null
  electorKey: string | null
  cic: string | null
  citizenId: string | null
  validUntilYear: number | null
  mrzLine1: string | null
  mrzLine2: string | null
  mrzLine3: string | null
  consent: boolean
}

export const hrKeys = {
  communications: ['hr', 'communications'] as const,
  surveys: ['hr', 'surveys'] as const,
  myFile: ['hr', 'me'] as const,
  ine: ['hr', 'ine'] as const,
}

export const getCommunications = () => api<Communication[]>('/api/hr/communications')
export const acknowledge = (id: string) => api<void>(`/api/hr/communications/${id}/ack`, { method: 'POST' })
export const getSurveys = () => api<Survey[]>('/api/hr/surveys')
export const getSurveyForm = (id: string) => api<SurveyForm>(`/api/hr/surveys/${id}`)
export const submitSurvey = (id: string, body: { yesNo: boolean[] | null; options: Record<number, number> | null; servesCustomers: boolean; isSupervisor: boolean }) =>
  api<void>(`/api/hr/surveys/${id}/answers`, { method: 'POST', body })
export const getMyFile = () => api<MyFile>('/api/hr/me')
export const getMyIne = () => api<IneVerification | null>('/api/hr/me/ine')
export const submitIne = (body: IneSubmission) => api<IneVerification>('/api/hr/me/ine', { method: 'POST', body })
