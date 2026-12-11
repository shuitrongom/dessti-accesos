import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { api, fetchBlob, uploadFile } from './client'
import type {
  EmployeePhotoResult,
  TeamOverview,
  AccessHistory,
  AccessSheet,
  AccessKind,
  AttendanceReport,
  AuditEntry,
  CreateIncidenceInput,
  Incidence,
  IncidenceStatus,
  IncidenceType,
  IntegrityReport,
  Kiosk,
  MovementOutcome,
  Roster,
  SecuritySettings,
  ShiftMode,
  VacationBalance,
  WeeklyCompliance,
  BillingChange,
  ChangeBillingInput,
  CreateEmployeeInput,
  CreateSiteInput,
  CreateTenantInput,
  Employee,
  Holiday,
  Paged,
  Place,
  ActiveAnnouncement,
  Announcement,
  CreateAnnouncementInput,
  PlatformActivity,
  PlatformAlert,
  PlatformAuditEntry,
  RecordPaymentInput,
  TenantStatement,
  TenantAdmin,
  PlatformOverview,
  Policy,
  SystemHealth,
  PolicyDay,
  RegisterAccessInput,
  TenantRole,
  GroupCompany,
  GroupOverview,
  OvertimeRules,
  SubscriptionInfo,
  TenantRow,
  TodayAccess,
  UpdateEmployeeInput,
  Weekday,
  WorkSite,
} from './types'

export const keys = {
  today: ['access', 'today'] as const,
  attendance: ['attendance'] as const,
  employees: ['employees'] as const,
  policies: ['policies'] as const,
  holidays: ['holidays'] as const,
  sites: ['sites'] as const,
  platform: ['platform'] as const,
}

/* ───────────── Empresa: accesos y asistencia ───────────── */

export function useTodayAccess(enabled: boolean) {
  return useQuery({
    queryKey: keys.today,
    queryFn: () => api<TodayAccess>('/api/access/today'),
    enabled,
  })
}

export function useRegisterAccess() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: RegisterAccessInput) =>
      api<{ id: string; kind: string; occurredAtUtc: string; withinGeofence: boolean | null }>('/api/access', {
        method: 'POST',
        body: input,
      }),
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: keys.today }),
        client.invalidateQueries({ queryKey: keys.attendance }),
      ])
    },
  })
}

export function useAttendance(params: { employeeId?: string | undefined; from: string; to: string }, enabled = true) {
  const search = new URLSearchParams({ from: params.from, to: params.to })
  if (params.employeeId) search.set('employeeId', params.employeeId)
  return useQuery({
    queryKey: [...keys.attendance, params],
    queryFn: () => api<AttendanceReport>(`/api/attendance?${search.toString()}`),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export interface AccessHistoryParams {
  employeeId?: string | undefined
  from: string
  to: string
  kind?: AccessKind | undefined
  outcome?: MovementOutcome | undefined
  /** Texto libre: nombre, número o correo (se busca en el servidor). */
  q?: string | undefined
  /** Solo en la hoja: filas con rechazos o fuera de zona. */
  onlyIssues?: boolean | undefined
  page?: number
  pageSize?: number
}

/** Parámetros de la bitácora como query string (se reutiliza para la exportación a Excel). */
export function accessHistorySearch(params: AccessHistoryParams, paged = true): string {
  const search = new URLSearchParams({ from: params.from, to: params.to })
  if (params.employeeId) search.set('employeeId', params.employeeId)
  if (params.kind) search.set('kind', params.kind)
  if (params.outcome) search.set('outcome', params.outcome)
  if (params.q?.trim()) search.set('q', params.q.trim())
  if (params.onlyIssues) search.set('onlyIssues', 'true')
  if (paged) {
    search.set('page', String(params.page ?? 1))
    search.set('pageSize', String(params.pageSize ?? 50))
  }
  return search.toString()
}

export function useAccessHistory(params: AccessHistoryParams, enabled = true) {
  return useQuery({
    // Comparte prefijo con la asistencia: registrar un acceso invalida ambas.
    queryKey: [...keys.attendance, 'access-history', params],
    queryFn: () => api<AccessHistory>(`/api/access/history?${accessHistorySearch(params)}`),
    enabled,
    placeholderData: keepPreviousData,
  })
}

/** Resumen del equipo para el inicio de administración: se refresca solo cada minuto y con los registros en vivo. */
export function useTeamOverview(enabled: boolean) {
  return useQuery({
    queryKey: [...keys.attendance, 'team-overview'],
    queryFn: () => api<TeamOverview>('/api/attendance/team-overview'),
    enabled,
    refetchInterval: 60_000,
  })
}

/** Hoja por persona y día (para equipos grandes), agrupada y paginada en el servidor. */
export function useAccessSheet(params: AccessHistoryParams, enabled = true) {
  return useQuery({
    queryKey: [...keys.attendance, 'access-sheet', params],
    queryFn: () => api<AccessSheet>(`/api/access/history/sheet?${accessHistorySearch(params)}`),
    enabled,
    placeholderData: keepPreviousData,
  })
}

/* ───────────── Empresa: empleados ───────────── */

export function useEmployees(params: { q?: string; active?: boolean | undefined; page: number; pageSize: number }, enabled = true) {
  const search = new URLSearchParams({ page: String(params.page), pageSize: String(params.pageSize) })
  if (params.q) search.set('q', params.q)
  if (params.active !== undefined) search.set('active', String(params.active))
  return useQuery({
    queryKey: [...keys.employees, params],
    queryFn: () => api<Paged<Employee>>(`/api/employees?${search.toString()}`),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export function useCreateEmployee() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: CreateEmployeeInput) => api<Employee>('/api/employees', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

export function useUpdateEmployee() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, input }: { id: string; input: UpdateEmployeeInput }) =>
      api<Employee>(`/api/employees/${id}`, { method: 'PUT', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

/** URL local (blob:) de la foto del empleado. La versión en la clave la descarga solo cuando cambia. */
export function useEmployeePhotoUrl(employeeId: string | null | undefined, version: string | null | undefined) {
  const query = useQuery({
    queryKey: ['employee-photo', employeeId, version],
    queryFn: () => fetchBlob(`/api/employees/${employeeId}/photo?v=${version ?? ''}`),
    enabled: Boolean(employeeId && version),
    staleTime: Infinity,
    gcTime: 30 * 60_000,
    retry: false,
  })
  // La caché guarda el Blob; cada componente crea su propia URL y la libera al desmontarse.
  const [url, setUrl] = useState<string | null>(null)
  useEffect(() => {
    if (!version || !query.data) {
      setUrl(null)
      return
    }
    const next = URL.createObjectURL(query.data)
    setUrl(next)
    return () => URL.revokeObjectURL(next)
  }, [query.data, version])
  return url
}

export function useUploadEmployeePhoto() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ employeeId, file }: { employeeId: string; file: File }) =>
      uploadFile<EmployeePhotoResult>(`/api/employees/${employeeId}/photo`, file, 'PUT'),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

export function useRemoveEmployeePhoto() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (employeeId: string) => api<EmployeePhotoResult>(`/api/employees/${employeeId}/photo`, { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

export function useTerminateEmployee() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<Employee>(`/api/employees/${id}/terminate`, { method: 'POST', body: {} }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

export function useGrantAccess() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<Employee>(`/api/employees/${id}/access`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

export function useSetEmployeeRole() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, role }: { id: string; role: TenantRole }) => api<Employee>(`/api/employees/${id}/role`, { method: 'PUT', body: { role } }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

export function useResetEmployeePassword() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<Employee>(`/api/employees/${id}/reset-password`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

export function useUnlockEmployee() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<Employee>(`/api/employees/${id}/unlock`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

/* ───────────── Modalidad de trabajo (oficina / casa / libre) ───────────── */

export type WorkMode = 'Office' | 'Home' | 'Anywhere'

export interface HomeLocation {
  address: string
  latitude: number
  longitude: number
  radiusMeters: number
}

export interface WorkModality {
  employeeId: string
  days: Record<Weekday, WorkMode>
  home: HomeLocation | null
  siteName: string | null
  siteRequiresInside: boolean
}

export function useWorkModality(employeeId: string) {
  return useQuery({
    queryKey: [...keys.employees, employeeId, 'modality'],
    queryFn: () => api<WorkModality>(`/api/employees/${employeeId}/work-modality`),
  })
}

export function useUpdateWorkModality() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, input }: { id: string; input: { days: Record<Weekday, WorkMode>; home: HomeLocation | null } }) =>
      api<WorkModality>(`/api/employees/${id}/work-modality`, { method: 'PUT', body: input }),
    onSuccess: (data) => {
      client.setQueryData([...keys.employees, data.employeeId, 'modality'], data)
      void client.invalidateQueries({ queryKey: keys.today })
    },
  })
}

/* ───────────── Dispositivos y acceso ───────────── */

export type DeviceKind = 'WebDesktop' | 'WebMobile' | 'MobileApp'
export type AccessStatus = 'NoAccount' | 'Active' | 'Suspended' | 'Pending'

export interface Device {
  id: string
  kind: DeviceKind
  platform: string
  browser: string
  model: string | null
  lastIpAddress: string | null
  firstSeenUtc: string
  lastSeenUtc: string
  useCount: number
  /** Solo cuenta si la empresa exige equipos autorizados. */
  approval: 'Approved' | 'Pending' | 'Blocked'
}

export interface EmployeeDevices {
  employeeId: string
  employeeNumber: string
  fullName: string
  email: string
  employeeActive: boolean
  accessStatus: AccessStatus
  role: TenantRole | null
  devices: Device[]
}

export function useDevices(q: string) {
  return useQuery({
    queryKey: ['devices', q],
    queryFn: () => api<EmployeeDevices[]>(`/api/devices${q ? `?q=${encodeURIComponent(q)}` : ''}`),
    placeholderData: keepPreviousData,
  })
}

function useAccessMutation(path: 'suspend' | 'restore' | 'grant') {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      api<Employee>(path === 'grant' ? `/api/employees/${id}/access` : `/api/employees/${id}/access/${path}`, { method: 'POST' }),
    onSuccess: () => {
      void client.invalidateQueries({ queryKey: ['devices'] })
      void client.invalidateQueries({ queryKey: keys.employees })
    },
  })
}

export const useSuspendAccess = () => useAccessMutation('suspend')
export const useRestoreAccess = () => useAccessMutation('restore')
export const useGrantDeviceAccess = () => useAccessMutation('grant')

/* ───────────── Carga masiva de entradas y salidas ───────────── */

export interface ImportedDay {
  rowNumber: number
  employeeNumber: string
  employeeName: string
  date: string
  movements: number
}

export interface AccessImportResult {
  rowsRead: number
  movementsStored: number
  stored: ImportedDay[]
  errors: ImportRowError[]
}

export function useImportAccesses() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (file: File) => uploadFile<AccessImportResult>('/api/attendance/import', file),
    onSuccess: (result) => {
      if (result.movementsStored > 0) void client.invalidateQueries({ queryKey: keys.attendance })
    },
  })
}

export function useReactivateEmployee() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<Employee>(`/api/employees/${id}/reactivate`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.employees }),
  })
}

/* ───────────── Empresa: políticas, festivos y sedes ───────────── */

export function usePolicies(enabled = true) {
  return useQuery({ queryKey: keys.policies, queryFn: () => api<Policy[]>('/api/policies'), enabled })
}

export function useCreatePolicy() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { name: string; days: PolicyDay[]; overtime?: OvertimeRules }) => api<Policy>('/api/policies', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.policies }),
  })
}

export function useUpdatePolicy() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, input }: { id: string; input: { name: string; days: PolicyDay[]; overtime?: OvertimeRules } }) =>
      api<Policy>(`/api/policies/${id}`, { method: 'PUT', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.policies }),
  })
}

export interface ImportRowError {
  rowNumber: number
  message: string
}

export interface ImportResult {
  created: number
  skipped: number
  errors: ImportRowError[]
}

export function useImportEmployees() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (file: File) => uploadFile<ImportResult>('/api/employees/import', file),
    onSuccess: (result) => {
      if (result.created > 0) void client.invalidateQueries({ queryKey: keys.employees })
    },
  })
}

export function useForgotPassword() {
  return useMutation({
    mutationFn: (email: string) => api<void>('/api/auth/forgot-password', { method: 'POST', body: { email }, skipRefresh: true }),
  })
}

export function useResetPassword() {
  return useMutation({
    mutationFn: (input: { token: string; newPassword: string }) =>
      api<void>('/api/auth/reset-password', { method: 'POST', body: input, skipRefresh: true }),
  })
}

/* ───────────── Identidad visual de la empresa ───────────── */

export interface Branding {
  companyName: string
  primaryColor: string
  accentColor: string
  logoVersion: string | null
}

const brandingKey = ['branding'] as const

export function useBranding(enabled = true) {
  return useQuery({ queryKey: brandingKey, queryFn: () => api<Branding>('/api/branding'), enabled, staleTime: 5 * 60_000 })
}

export function useUpdateBranding() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { primaryColor: string; accentColor: string }) => api<Branding>('/api/branding', { method: 'PUT', body: input }),
    onSuccess: (data) => client.setQueryData(brandingKey, data),
  })
}

export function useUploadLogo() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (file: File) => uploadFile<Branding>('/api/branding/logo', file, 'PUT'),
    onSuccess: (data) => client.setQueryData(brandingKey, data),
  })
}

export function useRemoveLogo() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: () => api<Branding>('/api/branding/logo', { method: 'DELETE' }),
    onSuccess: (data) => client.setQueryData(brandingKey, data),
  })
}

/** URL local (blob:) del logo. La versión en la clave hace que se vuelva a descargar solo cuando cambia. */
export function useLogoUrl(version: string | null | undefined) {
  const query = useQuery({
    queryKey: ['branding', 'logo', version],
    queryFn: () => fetchBlob(`/api/branding/logo?v=${version ?? ''}`),
    enabled: Boolean(version),
    staleTime: Infinity,
    gcTime: 30 * 60_000,
  })
  // La caché guarda el Blob; cada componente crea su propia URL y la libera al desmontarse.
  const [url, setUrl] = useState<string | null>(null)
  useEffect(() => {
    if (!version || !query.data) {
      setUrl(null)
      return
    }
    const next = URL.createObjectURL(query.data)
    setUrl(next)
    return () => URL.revokeObjectURL(next)
  }, [query.data, version])
  return url
}

/* ───────────── Indicadores (gráficas por empleado, departamento o equipo) ───────────── */

export type AnalyticsGroupBy = 'Employee' | 'Department' | 'Supervisor'

export interface AnalyticsRow {
  key: string
  label: string
  people: number
  workdays: number
  onTime: number
  late: number
  entryWithAbsence: number
  noRecord: number
  earlyLeave: number
  missingCheckOut: number
  lateMinutes: number
  workedMinutes: number
  rejectedAttempts: number
  punctuality: number
  attendance: number
}

export interface AttendanceAnalytics {
  from: string
  to: string
  groupBy: AnalyticsGroupBy
  rows: AnalyticsRow[]
  general: AnalyticsRow
  trend: { date: string; onTime: number; late: number; absent: number }[]
}

export function useAnalytics(params: { from: string; to: string; groupBy: AnalyticsGroupBy }, enabled = true) {
  return useQuery({
    queryKey: [...keys.attendance, 'analytics', params],
    queryFn: () => api<AttendanceAnalytics>(`/api/attendance/analytics?from=${params.from}&to=${params.to}&groupBy=${params.groupBy}`),
    enabled,
    placeholderData: keepPreviousData,
  })
}

export interface EmailTexts {
  welcome: string | null
  passwordIssued: string | null
  accessSuspended: string | null
}

export function useEmailTexts() {
  return useQuery({ queryKey: ['branding', 'emails'], queryFn: () => api<EmailTexts>('/api/branding/emails') })
}

export function useUpdateEmailTexts() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: EmailTexts) => api<EmailTexts>('/api/branding/emails', { method: 'PUT', body: input }),
    onSuccess: (data) => client.setQueryData(['branding', 'emails'], data),
  })
}

export function useHolidays(year: number, enabled = true) {
  return useQuery({
    queryKey: [...keys.holidays, year],
    queryFn: () => api<Holiday[]>(`/api/holidays?year=${year}`),
    enabled,
  })
}

export function useCreateHoliday() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { date: string; name: string }) => api<Holiday>('/api/holidays', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.holidays }),
  })
}

export function useSetHolidayActive() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, active }: { id: string; active: boolean }) =>
      api<Holiday>(`/api/holidays/${id}/${active ? 'activate' : 'deactivate'}`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.holidays }),
  })
}

export function useSites(enabled = true) {
  return useQuery({ queryKey: keys.sites, queryFn: () => api<WorkSite[]>('/api/sites'), enabled })
}

export function useCreateSite() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: CreateSiteInput) => api<WorkSite>('/api/sites', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.sites }),
  })
}

/* ───────────── Mapas: búsqueda de direcciones ───────────── */

export const searchPlaces = (query: string, signal?: AbortSignal) =>
  api<Place[]>(`/api/geo/search?q=${encodeURIComponent(query)}`, signal ? { signal } : {})

/** Dirección de un punto del mapa; null si no hay una cercana. */
export async function reversePlace(latitude: number, longitude: number, signal?: AbortSignal): Promise<Place | null> {
  const result = await api<Place | undefined>(
    `/api/geo/reverse?lat=${latitude}&lon=${longitude}`,
    signal ? { signal } : {},
  )
  return result ?? null
}

export function useSetSiteActive() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, active }: { id: string; active: boolean }) =>
      api<WorkSite>(`/api/sites/${id}/${active ? 'activate' : 'deactivate'}`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.sites }),
  })
}

/* ───────────── Plataforma (super administrador) ───────────── */

export function usePlatformOverview() {
  return useQuery({ queryKey: [...keys.platform, 'overview'], queryFn: () => api<PlatformOverview>('/api/platform/overview') })
}

/** Uso agregado por empresa; se refresca solo cada minuto mientras la pantalla está abierta. */
export function usePlatformActivity() {
  return useQuery({
    queryKey: [...keys.platform, 'activity'],
    queryFn: () => api<PlatformActivity>('/api/platform/activity'),
    refetchInterval: 60_000,
  })
}

export function usePlatformAudit(take = 100) {
  return useQuery({ queryKey: [...keys.platform, 'audit', take], queryFn: () => api<PlatformAuditEntry[]>(`/api/platform/audit?take=${take}`) })
}

/** Salud del sistema; se refresca cada 15 s para ver la latencia en vivo. */
export function useSystemHealth() {
  return useQuery({
    queryKey: [...keys.platform, 'health'],
    queryFn: () => api<SystemHealth>('/api/platform/health'),
    refetchInterval: 15_000,
  })
}

export function useTenants() {
  return useQuery({ queryKey: [...keys.platform, 'tenants'], queryFn: () => api<TenantRow[]>('/api/platform/tenants') })
}

export function useBillingHistory(tenantId: string | null) {
  return useQuery({
    queryKey: [...keys.platform, 'billing', tenantId],
    queryFn: () => api<BillingChange[]>(`/api/platform/tenants/${tenantId}/billing`),
    enabled: tenantId !== null,
  })
}

function usePlatformMutation<TInput>(request: (input: TInput) => Promise<unknown>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: request,
    onSuccess: () => client.invalidateQueries({ queryKey: keys.platform }),
  })
}

export const useCreateTenant = () =>
  usePlatformMutation((input: CreateTenantInput) => api<TenantRow>('/api/platform/tenants', { method: 'POST', body: input }))

export const useRenameTenant = () =>
  usePlatformMutation(({ id, name }: { id: string; name: string }) =>
    api<TenantRow>(`/api/platform/tenants/${id}`, { method: 'PUT', body: { name } }),
  )

export const useChangeBilling = () =>
  usePlatformMutation(({ id, input }: { id: string; input: ChangeBillingInput }) =>
    api<TenantRow>(`/api/platform/tenants/${id}/billing`, { method: 'POST', body: input }),
  )

export function useTenantStatement(tenantId: string | null) {
  return useQuery({
    queryKey: [...keys.platform, 'statement', tenantId],
    queryFn: () => api<TenantStatement>(`/api/platform/tenants/${tenantId}/payments`),
    enabled: tenantId !== null,
  })
}

export const useRecordPayment = () =>
  usePlatformMutation(({ id, input }: { id: string; input: RecordPaymentInput }) =>
    api<TenantStatement>(`/api/platform/tenants/${id}/payments`, { method: 'POST', body: input }),
  )

export const useVoidPayment = () =>
  usePlatformMutation(({ paymentId, reason }: { paymentId: string; reason: string }) =>
    api<TenantStatement>(`/api/platform/payments/${paymentId}/void`, { method: 'POST', body: { reason } }),
  )

export const useRecordCharge = () =>
  usePlatformMutation(({ id, input }: { id: string; input: { concept: string; amount: number; chargedOn: string } }) =>
    api<TenantStatement>(`/api/platform/tenants/${id}/charges`, { method: 'POST', body: input }),
  )

export const useVoidCharge = () =>
  usePlatformMutation(({ chargeId, reason }: { chargeId: string; reason: string }) =>
    api<TenantStatement>(`/api/platform/charges/${chargeId}/void`, { method: 'POST', body: { reason } }),
  )

export function useTenantAdmins(tenantId: string | null) {
  return useQuery({
    queryKey: [...keys.platform, 'admins', tenantId],
    queryFn: () => api<TenantAdmin[]>(`/api/platform/tenants/${tenantId}/admins`),
    enabled: tenantId !== null,
  })
}

export const useUnlockAdmin = () =>
  usePlatformMutation(({ tenantId, userId }: { tenantId: string; userId: string }) =>
    api<TenantAdmin[]>(`/api/platform/tenants/${tenantId}/admins/${userId}/unlock`, { method: 'POST' }),
  )

export const useResetAdminPassword = () =>
  usePlatformMutation(({ tenantId, userId }: { tenantId: string; userId: string }) =>
    api<{ email: string; password: string }>(`/api/platform/tenants/${tenantId}/admins/${userId}/reset-password`, { method: 'POST' }),
  )

export const useSetPlan = () =>
  usePlatformMutation(({ id, employeeLimit }: { id: string; employeeLimit: number | null }) =>
    api<TenantRow>(`/api/platform/tenants/${id}/plan`, { method: 'PUT', body: { employeeLimit } }),
  )

/* ───────────── Grupo de empresas ───────────── */

export function useGroupOverview(enabled = true) {
  return useQuery({ queryKey: ['group', 'overview'], queryFn: () => api<GroupOverview>('/api/group/overview'), enabled, refetchInterval: 120_000 })
}

function useGroupMutation<TInput>(request: (input: TInput) => Promise<unknown>) {
  const client = useQueryClient()
  return useMutation({ mutationFn: request, onSuccess: () => client.invalidateQueries({ queryKey: ['group'] }) })
}

export const useCreateCompany = () =>
  useGroupMutation((input: { name: string; timeZoneId: string; legalName: string | null; rfc: string | null; adminEmail: string | null }) =>
    api<GroupCompany>('/api/group/companies', { method: 'POST', body: input }),
  )

export const useUpdateCompany = () =>
  useGroupMutation(({ id, ...input }: { id: string; name: string; legalName: string | null; rfc: string | null }) =>
    api<GroupCompany>(`/api/group/companies/${id}`, { method: 'PUT', body: input }),
  )

export const useSetCompanyActive = () =>
  useGroupMutation(({ id, active }: { id: string; active: boolean }) =>
    api<GroupCompany>(`/api/group/companies/${id}/${active ? 'activate' : 'suspend'}`, { method: 'POST' }),
  )

export const useSetCompanyLimit = () =>
  usePlatformMutation(({ id, maxCompanies }: { id: string; maxCompanies: number | null }) =>
    api<TenantRow>(`/api/platform/tenants/${id}/company-limit`, { method: 'PUT', body: { maxCompanies } }),
  )

export const useSetSubscription = () =>
  usePlatformMutation(({ id, months, endsOn, notes }: { id: string; months?: number; endsOn?: string | null; notes?: string | null }) =>
    api<TenantRow>(`/api/platform/tenants/${id}/subscription`, {
      method: 'PUT',
      body: { months: months ?? null, endsOn: endsOn ?? null, notes: notes ?? null },
    }),
  )

/** Vigencia de la suscripción de la empresa del usuario; se revisa cada 10 minutos. */
export function useSubscriptionInfo(enabled: boolean) {
  return useQuery({
    queryKey: ['subscription'],
    queryFn: () => api<SubscriptionInfo>('/api/subscription'),
    enabled,
    staleTime: 10 * 60_000,
  })
}

export function useAnnouncements() {
  return useQuery({ queryKey: [...keys.platform, 'announcements'], queryFn: () => api<Announcement[]>('/api/platform/announcements') })
}

export const useCreateAnnouncement = () =>
  usePlatformMutation((input: CreateAnnouncementInput) => api<Announcement>('/api/platform/announcements', { method: 'POST', body: input }))

export const useArchiveAnnouncement = () =>
  usePlatformMutation((id: string) => api<Announcement>(`/api/platform/announcements/${id}/archive`, { method: 'POST' }))

/** Avisos automáticos de la plataforma; se recalculan cada 2 minutos. */
export function usePlatformAlerts(enabled = true) {
  return useQuery({
    queryKey: [...keys.platform, 'alerts'],
    queryFn: () => api<PlatformAlert[]>('/api/platform/alerts'),
    refetchInterval: 120_000,
    enabled,
  })
}

/** Anuncios vigentes de Dess-Ti para la empresa del usuario. */
export function useActiveAnnouncements(enabled: boolean) {
  return useQuery({
    queryKey: ['announcements', 'active'],
    queryFn: () => api<ActiveAnnouncement[]>('/api/announcements'),
    refetchInterval: 5 * 60_000,
    enabled,
  })
}

export const useSetTenantActive = () =>
  usePlatformMutation(({ id, active }: { id: string; active: boolean }) =>
    api<TenantRow>(`/api/platform/tenants/${id}/${active ? 'activate' : 'suspend'}`, { method: 'POST' }),
  )

/* ───────────── Incidencias ───────────── */

export interface IncidenceFilters {
  employeeId?: string | undefined
  status?: IncidenceStatus | undefined
  type?: IncidenceType | undefined
  from?: string | undefined
  to?: string | undefined
  toReview?: boolean
  page?: number
  pageSize?: number
}

const incidencesKey = ['incidences'] as const

export function useIncidences(filters: IncidenceFilters, enabled = true) {
  const search = new URLSearchParams({ page: String(filters.page ?? 1), pageSize: String(filters.pageSize ?? 50) })
  if (filters.employeeId) search.set('employeeId', filters.employeeId)
  if (filters.status) search.set('status', filters.status)
  if (filters.type) search.set('type', filters.type)
  if (filters.from) search.set('from', filters.from)
  if (filters.to) search.set('to', filters.to)
  if (filters.toReview) search.set('toReview', 'true')
  return useQuery({
    queryKey: [...incidencesKey, filters],
    queryFn: () => api<Paged<Incidence>>(`/api/incidences?${search.toString()}`),
    enabled,
    placeholderData: keepPreviousData,
  })
}

/** Solicitudes que el usuario puede aprobar (insignia del menú). Se refresca cada minuto. */
export function usePendingIncidences(enabled: boolean) {
  return useQuery({
    queryKey: [...incidencesKey, 'pending-count'],
    queryFn: () => api<{ count: number }>('/api/incidences/pending-count'),
    enabled,
    refetchInterval: 60_000,
  })
}

export function useVacationBalance(employeeId?: string) {
  return useQuery({
    queryKey: [...incidencesKey, 'vacations', employeeId ?? 'me'],
    queryFn: () => api<VacationBalance>(`/api/incidences/vacation-balance${employeeId ? `?employeeId=${employeeId}` : ''}`),
  })
}

function useIncidenceMutation<TInput>(request: (input: TInput) => Promise<Incidence>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: request,
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: incidencesKey }),
        client.invalidateQueries({ queryKey: keys.attendance }),
        client.invalidateQueries({ queryKey: keys.today }),
      ])
    },
  })
}

export const useCreateIncidence = () =>
  useIncidenceMutation((input: CreateIncidenceInput) => api<Incidence>('/api/incidences', { method: 'POST', body: input }))

export const useApproveIncidence = () =>
  useIncidenceMutation(({ id, comment }: { id: string; comment: string | null }) =>
    api<Incidence>(`/api/incidences/${id}/approve`, { method: 'POST', body: { comment } }),
  )

export const useRejectIncidence = () =>
  useIncidenceMutation(({ id, comment }: { id: string; comment: string }) =>
    api<Incidence>(`/api/incidences/${id}/reject`, { method: 'POST', body: { comment } }),
  )

export const useCancelIncidence = () =>
  useIncidenceMutation((id: string) => api<Incidence>(`/api/incidences/${id}/cancel`, { method: 'POST' }))

/* ───────────── Cumplimiento LFT e integridad ───────────── */

export function useWeeklyCompliance(date: string, employeeId?: string) {
  const search = new URLSearchParams({ date })
  if (employeeId) search.set('employeeId', employeeId)
  return useQuery({
    queryKey: [...keys.attendance, 'compliance', date, employeeId ?? ''],
    queryFn: () => api<WeeklyCompliance>(`/api/compliance/weekly?${search.toString()}`),
    placeholderData: keepPreviousData,
  })
}

export function useIntegrity(from: string, to: string, enabled: boolean) {
  return useQuery({
    queryKey: ['integrity', from, to],
    queryFn: () => api<IntegrityReport>(`/api/compliance/integrity?from=${from}&to=${to}`),
    enabled,
    staleTime: 60_000,
  })
}

/* ───────────── Rol de turnos ───────────── */

const shiftsKey = ['shifts'] as const

export function useRoster(from: string, to: string) {
  return useQuery({
    queryKey: [...shiftsKey, from, to],
    queryFn: () => api<Roster>(`/api/shifts?from=${from}&to=${to}`),
    placeholderData: keepPreviousData,
  })
}

export function useSetShifts() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: {
      employeeIds: string[]
      from: string
      to: string
      mode: ShiftMode
      policyId: string | null
      weekdays: Weekday[] | null
      note: string | null
      /** Sin fecha de fin: aplica desde «from» en adelante hasta que se quite. */
      permanent?: boolean
    }) => api<{ assigned: number; cleared: number; recalculated: number }>('/api/shifts', { method: 'POST', body: input }),
    onSuccess: async () => {
      await Promise.all([client.invalidateQueries({ queryKey: shiftsKey }), client.invalidateQueries({ queryKey: keys.attendance })])
    },
  })
}

/* ───────────── Kioscos ───────────── */

const kiosksKey = ['kiosks'] as const

export function useKiosks() {
  return useQuery({ queryKey: kiosksKey, queryFn: () => api<Kiosk[]>('/api/kiosks') })
}

export function useCreateKiosk() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: { name: string; workSiteId: string | null }) =>
      api<{ kiosk: Kiosk; pairingUrl: string }>('/api/kiosks', { method: 'POST', body: input }),
    onSuccess: () => client.invalidateQueries({ queryKey: kiosksKey }),
  })
}

export function usePairKiosk() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<{ kiosk: Kiosk; pairingUrl: string }>(`/api/kiosks/${id}/pair`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: kiosksKey }),
  })
}

export function useSetKioskActive() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, active }: { id: string; active: boolean }) =>
      api<Kiosk>(`/api/kiosks/${id}/${active ? 'activate' : 'deactivate'}`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: kiosksKey }),
  })
}

export function useKioskCheck(code: string | null) {
  return useQuery({
    queryKey: [...kiosksKey, 'check', code],
    queryFn: () => api<{ valid: boolean; kioskName: string | null; siteName: string | null }>(`/api/kiosks/check?code=${encodeURIComponent(code ?? '')}`),
    enabled: Boolean(code),
    staleTime: 0,
  })
}

/* ───────────── Equipos, seguridad y auditoría ───────────── */

export function useSetDeviceApproval() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: ({ id, approve }: { id: string; approve: boolean }) =>
      api<Device>(`/api/devices/${id}/${approve ? 'approve' : 'block'}`, { method: 'POST' }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['devices'] }),
  })
}

export function useSecuritySettings() {
  return useQuery({ queryKey: ['branding', 'security'], queryFn: () => api<SecuritySettings>('/api/branding/security') })
}

export function useUpdateSecuritySettings() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (input: SecuritySettings) => api<SecuritySettings>('/api/branding/security', { method: 'PUT', body: input }),
    onSuccess: (data) => client.setQueryData(['branding', 'security'], data),
  })
}

export function useAudit(params: { entity: string; page: number }) {
  const search = new URLSearchParams({ page: String(params.page), pageSize: '50' })
  if (params.entity) search.set('entity', params.entity)
  return useQuery({
    queryKey: ['audit', params],
    queryFn: () => api<Paged<AuditEntry>>(`/api/audit?${search.toString()}`),
    placeholderData: keepPreviousData,
  })
}
