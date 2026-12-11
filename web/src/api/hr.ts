import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, uploadForm } from './client'

/* ───────────── Recursos Humanos ───────────── */

export type ContractType = 'Indefinite' | 'FixedTerm' | 'Project' | 'Probation' | 'InitialTraining' | 'Seasonal'
export type DocumentType =
  | 'Ine'
  | 'ProofOfAddress'
  | 'BirthCertificate'
  | 'Curp'
  | 'TaxCertificate'
  | 'SocialSecurity'
  | 'StudiesCertificate'
  | 'Contract'
  | 'MedicalCertificate'
  | 'Other'
export type MovementType = 'Hire' | 'PositionChange' | 'DepartmentChange' | 'Termination' | 'Rehire' | 'Note'
export type TerminationReason =
  | 'Resignation'
  | 'JustifiedDismissal'
  | 'UnjustifiedDismissal'
  | 'ContractEnd'
  | 'MutualAgreement'
  | 'Retirement'
  | 'Death'
  | 'Abandonment'
  | 'Other'
export type ChecklistKind = 'Onboarding' | 'Offboarding'
export type ValidityStatus = 'NoExpiry' | 'Valid' | 'ExpiringSoon' | 'Expired'

export const contractLabels: Record<ContractType, string> = {
  Indefinite: 'Tiempo indeterminado',
  FixedTerm: 'Tiempo determinado',
  Project: 'Obra determinada',
  Probation: 'Periodo de prueba',
  InitialTraining: 'Capacitación inicial',
  Seasonal: 'Temporada',
}

export const documentLabels: Record<DocumentType, string> = {
  Ine: 'INE',
  ProofOfAddress: 'Comprobante de domicilio',
  BirthCertificate: 'Acta de nacimiento',
  Curp: 'CURP',
  TaxCertificate: 'Constancia de situación fiscal',
  SocialSecurity: 'NSS / IMSS',
  StudiesCertificate: 'Comprobante de estudios',
  Contract: 'Contrato',
  MedicalCertificate: 'Certificado médico',
  Other: 'Otro',
}

export const movementLabels: Record<MovementType, string> = {
  Hire: 'Alta',
  PositionChange: 'Cambio de puesto',
  DepartmentChange: 'Cambio de área',
  Termination: 'Baja',
  Rehire: 'Reingreso',
  Note: 'Nota',
}

export const terminationLabels: Record<TerminationReason, string> = {
  Resignation: 'Renuncia voluntaria',
  JustifiedDismissal: 'Rescisión justificada (art. 47 LFT)',
  UnjustifiedDismissal: 'Despido injustificado',
  ContractEnd: 'Término de contrato',
  MutualAgreement: 'Mutuo acuerdo',
  Retirement: 'Jubilación o pensión',
  Death: 'Fallecimiento',
  Abandonment: 'Abandono de empleo',
  Other: 'Otra',
}

export interface HrPerson {
  employeeId: string
  employeeNumber: string
  fullName: string
  department: string | null
  jobTitle: string | null
  date: string
  years: number
}

export interface HrDashboard {
  activeEmployees: number
  hiresThisMonth: number
  terminationsThisMonth: number
  terminations12Months: number
  turnoverPercent12Months: number
  averageSeniorityYears: number
  profilesIncomplete: number
  documentsExpired: number
  documentsExpiringSoon: number
  contractsEndingSoon: number
  trainingsExpiringSoon: number
  pendingOnboardingTasks: number
  pendingOffboardingTasks: number
  byDepartment: { label: string; count: number }[]
  bySeniority: { label: string; count: number }[]
  terminationReasons: { label: string; count: number }[]
  upcomingBirthdays: HrPerson[]
  upcomingAnniversaries: HrPerson[]
  contractsEnding: HrPerson[]
  documentAlerts: { documentId: string; employeeId: string; employeeName: string; type: DocumentType; expiresOn: string; status: ValidityStatus }[]
}

export interface HrProfile {
  curp: string | null
  rfc: string | null
  nss: string | null
  gender: string | null
  maritalStatus: string | null
  phone: string | null
  personalEmail: string | null
  address: string | null
  bloodType: string | null
  emergencyName: string | null
  emergencyPhone: string | null
  emergencyRelation: string | null
  contract: ContractType | null
  contractEndsOn: string | null
  notes: string | null
  birthDate: string | null
  completenessPercent: number
}

export interface HrDocument {
  id: string
  type: DocumentType
  fileName: string
  contentType: string
  sizeBytes: number
  expiresOn: string | null
  status: ValidityStatus
  notes: string | null
  uploadedAtUtc: string
}

export interface HrMovement {
  id: string
  type: MovementType
  effectiveOn: string
  fromValue: string | null
  toValue: string | null
  reason: TerminationReason | null
  rehireable: boolean | null
  comment: string | null
  recordedAtUtc: string
}

export interface HrTask {
  id: string
  kind: ChecklistKind
  title: string
  order: number
  done: boolean
  doneAtUtc: string | null
}

export interface HrTraining {
  id: string
  course: string
  provider: string | null
  area: string | null
  hours: number
  completedOn: string
  expiresOn: string | null
  hasDc3: boolean
  status: ValidityStatus
}

export interface EmployeeFile {
  employeeId: string
  employeeNumber: string
  fullName: string
  email: string
  department: string | null
  jobTitle: string | null
  hiredOn: string
  terminatedOn: string | null
  isActive: boolean
  managerName: string | null
  seniorityYears: number
  profile: HrProfile
  documents: HrDocument[]
  movements: HrMovement[]
  checklist: HrTask[]
  trainings: HrTraining[]
}

export interface Communication {
  id: string
  title: string
  body: string
  requiresAcknowledgement: boolean
  publishedAtUtc: string
  archived: boolean
  readers: number
  audience: number
  readByMe: boolean
}

export type ProfileInput = Omit<HrProfile, 'completenessPercent'>

const hrKeys = {
  dashboard: ['hr', 'dashboard'] as const,
  file: (id: string) => ['hr', 'file', id] as const,
  communications: ['hr', 'communications'] as const,
}

export function useHrDashboard() {
  return useQuery({ queryKey: hrKeys.dashboard, queryFn: () => api<HrDashboard>('/api/hr/dashboard') })
}

export function useEmployeeFile(employeeId: string | null) {
  return useQuery({
    queryKey: hrKeys.file(employeeId ?? ''),
    queryFn: () => api<EmployeeFile>(`/api/hr/employees/${employeeId}`),
    enabled: employeeId !== null,
  })
}

export function useMyFile(enabled = true) {
  return useQuery({ queryKey: ['hr', 'me'], queryFn: () => api<EmployeeFile>('/api/hr/me'), enabled })
}

function useHrMutation<TInput, TResult>(request: (input: TInput) => Promise<TResult>) {
  const client = useQueryClient()
  return useMutation({ mutationFn: request, onSuccess: () => client.invalidateQueries({ queryKey: ['hr'] }) })
}

export const useSaveProfile = () =>
  useHrMutation(({ id, input }: { id: string; input: ProfileInput }) => api<HrProfile>(`/api/hr/employees/${id}/profile`, { method: 'PUT', body: input }))

export const useUploadDocument = () =>
  useHrMutation(({ id, file, type, expiresOn, notes }: { id: string; file: File; type: DocumentType; expiresOn: string | null; notes: string | null }) =>
    uploadForm<HrDocument>(`/api/hr/employees/${id}/documents`, file, { type, expiresOn, notes }),
  )

export const useDeleteDocument = () => useHrMutation((id: string) => api<void>(`/api/hr/documents/${id}`, { method: 'DELETE' }))

export const useAddMovement = () =>
  useHrMutation(({ id, input }: { id: string; input: { type: MovementType; effectiveOn: string; newValue: string | null; comment: string | null } }) =>
    api<HrMovement>(`/api/hr/employees/${id}/movements`, { method: 'POST', body: input }),
  )

export const useHrTerminate = () => {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, input }: { id: string; input: { date: string; reason: TerminationReason; rehireable: boolean; comment: string | null } }) =>
      api<HrMovement>(`/api/hr/employees/${id}/terminate`, { method: 'POST', body: input }),
    onSuccess: () => Promise.all([client.invalidateQueries({ queryKey: ['hr'] }), client.invalidateQueries({ queryKey: ['employees'] })]),
  })
}

export const useStartChecklist = () =>
  useHrMutation(({ id, kind }: { id: string; kind: ChecklistKind }) => api<HrTask[]>(`/api/hr/employees/${id}/checklist/${kind}`, { method: 'POST' }))

export const useAddTask = () =>
  useHrMutation(({ id, kind, title }: { id: string; kind: ChecklistKind; title: string }) =>
    api<HrTask>(`/api/hr/employees/${id}/checklist`, { method: 'POST', body: { kind, title } }),
  )

export const useToggleTask = () =>
  useHrMutation(({ id, done }: { id: string; done: boolean }) => api<HrTask>(`/api/hr/checklist/${id}`, { method: 'PUT', body: { done } }))

export const useAddTraining = () =>
  useHrMutation(
    ({ id, input }: { id: string; input: { course: string; provider: string | null; area: string | null; hours: number; completedOn: string; expiresOn: string | null; hasDc3: boolean } }) =>
      api<HrTraining>(`/api/hr/employees/${id}/trainings`, { method: 'POST', body: input }),
  )

export const useDeleteTraining = () => useHrMutation((id: string) => api<void>(`/api/hr/trainings/${id}`, { method: 'DELETE' }))

export function useCommunications(enabled = true) {
  return useQuery({ queryKey: hrKeys.communications, queryFn: () => api<Communication[]>('/api/hr/communications'), enabled })
}

export const useCreateCommunication = () =>
  useHrMutation((input: { title: string; body: string; requiresAcknowledgement: boolean }) =>
    api<Communication>('/api/hr/communications', { method: 'POST', body: input }),
  )

export const useArchiveCommunication = () => useHrMutation((id: string) => api<void>(`/api/hr/communications/${id}/archive`, { method: 'POST' }))

export const useAcknowledge = () => useHrMutation((id: string) => api<void>(`/api/hr/communications/${id}/ack`, { method: 'POST' }))

/* ───────────── INE ───────────── */

export type IneStatus = 'Verified' | 'NeedsReview' | 'Rejected'

export interface IneVerification {
  id: string
  status: IneStatus
  fullName: string | null
  curp: string | null
  electorKey: string | null
  cic: string | null
  validUntilYear: number | null
  mrzRead: boolean
  source: string
  checks: { code: string; label: string; passed: boolean; detail: string | null; critical: boolean }[]
  frontDocumentId: string | null
  backDocumentId: string | null
  capturedAtUtc: string
  reviewNote: string | null
  reviewedAtUtc: string | null
}

export interface IneInput {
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

export const ineLook: Record<IneStatus, { label: string; chip: string }> = {
  Verified: { label: 'Verificada', chip: 'bg-emerald-100 text-emerald-700' },
  NeedsReview: { label: 'Por revisar', chip: 'bg-amber-100 text-amber-800' },
  Rejected: { label: 'Rechazada', chip: 'bg-red-100 text-red-700' },
}

export function useEmployeeIne(employeeId: string | null) {
  return useQuery({
    queryKey: ['hr', 'ine', employeeId],
    queryFn: () => api<IneVerification | null>(`/api/hr/employees/${employeeId}/ine`),
    enabled: employeeId !== null,
  })
}

export const useSubmitEmployeeIne = () =>
  useHrMutation(({ id, input }: { id: string; input: IneInput }) => api<IneVerification>(`/api/hr/employees/${id}/ine`, { method: 'POST', body: input }))

export const useReviewIne = () =>
  useHrMutation(({ id, approve, note }: { id: string; approve: boolean; note: string | null }) =>
    api<IneVerification>(`/api/hr/ine/${id}/review`, { method: 'POST', body: { approve, note } }),
  )

/* ───────────── NOM-035 ───────────── */

export type Nom035Guide = 'I' | 'II' | 'III'
export type Nom035Level = 'Null' | 'Low' | 'Medium' | 'High' | 'VeryHigh'

export const levelLook: Record<Nom035Level, { label: string; chip: string; bar: string }> = {
  Null: { label: 'Nulo', chip: 'bg-sky-100 text-sky-800', bar: 'bg-sky-400' },
  Low: { label: 'Bajo', chip: 'bg-emerald-100 text-emerald-800', bar: 'bg-emerald-500' },
  Medium: { label: 'Medio', chip: 'bg-amber-100 text-amber-800', bar: 'bg-amber-400' },
  High: { label: 'Alto', chip: 'bg-orange-100 text-orange-800', bar: 'bg-orange-500' },
  VeryHigh: { label: 'Muy alto', chip: 'bg-red-100 text-red-700', bar: 'bg-red-500' },
}

export const guideLabels: Record<Nom035Guide, string> = {
  I: 'Guía I · Acontecimientos traumáticos severos',
  II: 'Guía II · Factores de riesgo (hasta 50 trabajadores)',
  III: 'Guía III · Factores de riesgo y entorno organizacional (más de 50)',
}

export interface Survey {
  id: string
  guide: Nom035Guide
  title: string
  status: 'Open' | 'Closed'
  startsOn: string
  endsOn: string | null
  responses: number
  audience: number
  answeredByMe: boolean
}

export interface SurveyForm {
  id: string
  guide: Nom035Guide
  title: string
  scale: string[]
  items: { number: number; text: string; section: string; condition: 'Customers' | 'Supervisor' | null }[]
}

export interface SurveyResults {
  survey: Survey
  participationPercent: number
  recommendedSample: number
  averageFinalScore: number
  averageLevel: Nom035Level
  distribution: { level: Nom035Level; count: number }[]
  categories: { name: string; averageScore: number; level: Nom035Level }[]
  domains: { name: string; averageScore: number; level: Nom035Level }[]
  clinicalReferrals: HrPerson[]
  actionRequired: string
}

export function useSurveys(enabled = true) {
  return useQuery({ queryKey: ['hr', 'surveys'], queryFn: () => api<Survey[]>('/api/hr/surveys'), enabled })
}

export function useSurveyForm(id: string | null) {
  return useQuery({ queryKey: ['hr', 'survey-form', id], queryFn: () => api<SurveyForm>(`/api/hr/surveys/${id}`), enabled: id !== null })
}

export function useSurveyResults(id: string | null) {
  return useQuery({ queryKey: ['hr', 'survey-results', id], queryFn: () => api<SurveyResults>(`/api/hr/surveys/${id}/results`), enabled: id !== null })
}

export const useCreateSurvey = () =>
  useHrMutation((input: { guide: Nom035Guide; title: string | null; startsOn: string; endsOn: string | null }) =>
    api<Survey>('/api/hr/surveys', { method: 'POST', body: input }),
  )

export const useCloseSurvey = () => useHrMutation((id: string) => api<void>(`/api/hr/surveys/${id}/close`, { method: 'POST' }))

export const useSubmitSurvey = () =>
  useHrMutation(
    ({ id, input }: { id: string; input: { yesNo: boolean[] | null; options: Record<number, number> | null; servesCustomers: boolean; isSupervisor: boolean } }) =>
      api<void>(`/api/hr/surveys/${id}/answers`, { method: 'POST', body: input }),
  )

export const validityLook: Record<ValidityStatus, { label: string; chip: string }> = {
  NoExpiry: { label: 'Sin vencimiento', chip: 'bg-slate-100 text-slate-600' },
  Valid: { label: 'Vigente', chip: 'bg-emerald-100 text-emerald-700' },
  ExpiringSoon: { label: 'Por vencer', chip: 'bg-amber-100 text-amber-800' },
  Expired: { label: 'Vencido', chip: 'bg-red-100 text-red-700' },
}

/** CURP: formato oficial y dígito verificador (misma regla que el servidor). */
export function isValidCurp(value: string): boolean {
  const v = value.trim().toUpperCase()
  if (!/^[A-Z][AEIOUX][A-Z]{2}\d{2}(0[1-9]|1[0-2])(0[1-9]|[12]\d|3[01])[HMX](AS|BC|BS|CC|CL|CM|CS|CH|DF|DG|GT|GR|HG|JC|MC|MN|MS|NT|NL|OC|PL|QT|QR|SP|SL|SR|TC|TS|TL|VZ|YN|ZS|NE)[B-DF-HJ-NP-TV-Z]{3}[A-Z\d]\d$/.test(v)) return false
  const alphabet = '0123456789ABCDEFGHIJKLMNÑOPQRSTUVWXYZ'
  let sum = 0
  for (let i = 0; i < 17; i++) sum += alphabet.indexOf(v[i] ?? '') * (18 - i)
  return (10 - (sum % 10)) % 10 === Number(v[17])
}

export function isValidNss(value: string): boolean {
  const v = value.trim()
  if (!/^\d{11}$/.test(v)) return false
  let sum = 0
  for (let i = 0; i < 10; i++) {
    let d = Number(v[i]) * (i % 2 === 0 ? 1 : 2)
    if (d > 9) d -= 9
    sum += d
  }
  return (10 - (sum % 10)) % 10 === Number(v[10])
}
