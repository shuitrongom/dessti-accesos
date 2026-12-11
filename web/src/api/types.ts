// Contratos de la API. Los enums viajan como texto.

export type AccessKind = 'CheckIn' | 'MealStart' | 'MealEnd' | 'CheckOut'
export type AccessSource = 'Mobile' | 'Web' | 'Import' | 'Correction' | 'Kiosk'
export type AttendanceStatus = 'Pending' | 'OnTime' | 'Late' | 'Absent' | 'Holiday' | 'RestDay' | 'NoSchedule' | 'Justified'
export type IncidenceType = 'MissedPunch' | 'Permission' | 'Vacation' | 'SickLeave' | 'AbsenceJustification' | 'OvertimeAuthorization'
export type IncidenceStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled'
export type Weekday = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday'

export type Role = 'SuperAdmin' | 'GroupAdmin' | 'Admin' | 'Supervisor' | 'Employee'

export type BillingCycle = 'Monthly' | 'Quarterly' | 'Semiannual' | 'Annual' | 'Lifetime'

export interface Me {
  userId: string
  tenantId: string | null
  tenantName: string | null
  employeeId: string | null
  fullName: string | null
  email: string
  roles: Role[]
  /** La contraseña actual es temporal y debe cambiarse antes de usar el sistema. */
  mustChangePassword: boolean
  /** Versión de la foto de perfil (cambia al subir otra); null si no tiene. */
  photoVersion?: string | null
  /** Administrador de grupo: id de su grupo. */
  groupId?: string | null
  /** Está en la vista del grupo (no dentro de una de sus empresas). */
  isGroupMode?: boolean
  legalName?: string | null
}

export interface GroupCompany {
  id: string
  name: string
  legalName: string | null
  rfc: string | null
  timeZoneId: string
  isActive: boolean
  primaryColor: string
  accentColor: string
  hasLogo: boolean
  activeEmployees: number
  sites: number
  onTimeToday: number
  lateToday: number
  absentToday: number
  pendingToday: number
  events7Days: number
  pendingIncidences: number
  lastEventUtc: string | null
  createdAtUtc: string
  /** Solo en la respuesta de alta con administrador: contraseña temporal (se muestra una vez). */
  temporaryPassword?: string | null
  adminEmail?: string | null
}

export interface GroupOverview {
  groupId: string
  groupName: string
  companies: number
  activeCompanies: number
  activeEmployees: number
  onTimeToday: number
  lateToday: number
  absentToday: number
  events7Days: number
  pendingIncidences: number
  subscriptionEndsOn: string | null
  subscriptionState: SubscriptionState
  subscriptionDaysLeft: number | null
  companyList: GroupCompany[]
  /** Límite de empresas del grupo (null = sin límite). */
  maxCompanies?: number | null
}

export interface AuthResponse {
  accessToken: string
  expiresAtUtc: string
}

export interface Paged<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

export interface Employee {
  id: string
  employeeNumber: string
  fullName: string
  email: string
  department: string | null
  jobTitle: string | null
  policyId: string | null
  workSiteId: string | null
  hiredOn: string
  terminatedOn: string | null
  isActive: boolean
  /** Supervisor directo. */
  managerId: string | null
  /** Nombre del supervisor directo (viene del servidor). */
  managerName?: string | null
  /** Cuenta de acceso; null si el empleado aún no puede entrar al sistema. */
  account: EmployeeAccount | null
  /** Opcional: aplica las reglas de menores de edad (sin tiempo extra). */
  birthDate: string | null
  /** Versión de la foto de perfil (cambia al subir otra); null si no tiene. */
  photoVersion?: string | null
}

export interface EmployeePhotoResult {
  employeeId: string
  photoVersion: string | null
}

export type TenantRole = 'Employee' | 'Supervisor' | 'Admin'

export interface EmployeeAccount {
  role: TenantRole
  isActive: boolean
  pendingPasswordChange: boolean
  isLockedOut?: boolean
}

export interface CreateEmployeeInput {
  employeeNumber: string
  fullName: string
  email: string
  hiredOn: string
  department: string | null
  jobTitle: string | null
  policyId: string | null
  workSiteId: string | null
  initialPassword: string | null
}

export interface UpdateEmployeeInput {
  fullName: string
  department: string | null
  jobTitle: string | null
  policyId: string | null
  workSiteId: string | null
  managerId: string | null
  birthDate: string | null
}

export interface AccessEvent {
  id: string
  kind: AccessKind
  occurredAtUtc: string
  withinGeofence: boolean | null
}

export interface Schedule {
  isWorkday: boolean
  start: string
  end: string
  lateToleranceMinutes: number
  mealMinutes: number
  /** Turno nocturno: la salida es al día siguiente. */
  overnight: boolean
  /** El horario de hoy viene del rol de turnos. */
  fromRoster: boolean
}

export interface SiteInfo {
  name: string
  latitude: number
  longitude: number
  radiusMeters: number
  requireInside: boolean
  /** Office: su sede. Home: su domicilio (home office). */
  kind: 'Office' | 'Home'
  address: string | null
}

export interface TodayAccess {
  date: string
  events: AccessEvent[]
  allowedNext: AccessKind[]
  isHoliday: boolean
  schedule: Schedule | null
  site: SiteInfo | null
  /** Modalidad de hoy según su semana de trabajo. */
  workMode: 'Office' | 'Home' | 'Anywhere'
}

export interface RegisterAccessInput {
  employeeId?: string | null
  kind: AccessKind
  occurredAtUtc?: string | null
  latitude?: number | null
  longitude?: number | null
  /** Precisión del GPS en metros (el servidor rechaza lecturas muy imprecisas en zonas estrictas). */
  accuracyMeters?: number | null
  /** Código QR rotativo escaneado en un kiosco. */
  kioskCode?: string | null
  source?: AccessSource
}

export interface AttendanceDay {
  employeeId: string
  date: string
  status: AttendanceStatus
  firstCheckInUtc: string | null
  mealStartUtc: string | null
  mealEndUtc: string | null
  lastCheckOutUtc: string | null
  workedMinutes: number
  lateMinutes: number
  earlyLeaveMinutes: number
  mealOverMinutes: number
  missingCheckOut: boolean
  /** Intentos rechazados ese día (fuera de geocerca, sin ubicación o fuera de orden). */
  rejectedAttempts: number
  /** Nombre y número de la persona (vienen del servidor: no depende de la lista de empleados). */
  employeeName?: string | null
  employeeNumber?: string | null
  department?: string | null
}

/* ───────────── Resumen del equipo (inicio del administrador y supervisor) ───────────── */

export type TeamAlertKind = 'LongShift' | 'MissedCheckOut' | 'NoSchedule'

export interface TeamAlert {
  employeeId: string
  employeeName: string
  kind: TeamAlertKind
  detail: string
}

export interface TeamOverview {
  today: string
  monthStart: string
  activeEmployees: number
  presentToday: number
  inShiftNow: number
  rejectedToday: number
  outsideZoneToday: number
  pendingIncidences: number
  month: AttendanceSummary
  daily: { date: string; onTime: number; late: number; absent: number }[]
  alerts: TeamAlert[]
  timeZoneId: string
}

/* ───────────── Incidencias ───────────── */

export interface Incidence {
  id: string
  employeeId: string
  employeeNumber: string
  employeeName: string
  type: IncidenceType
  fromDate: string
  toDate: string
  punchKind: AccessKind | null
  punchTime: string | null
  minutes: number | null
  reason: string
  status: IncidenceStatus
  requestedAtUtc: string
  requestedByMe: boolean
  reviewedByName: string | null
  reviewedAtUtc: string | null
  reviewComment: string | null
  canReview: boolean
  canCancel: boolean
}

export interface CreateIncidenceInput {
  employeeId: string | null
  type: IncidenceType
  fromDate: string
  toDate: string
  reason: string
  punchKind: AccessKind | null
  punchTime: string | null
  minutes: number | null
  /** Solo administradores: registra y aprueba en un paso (asignación directa). */
  approveNow?: boolean
}

export interface VacationBalance {
  employeeId: string
  serviceYear: number
  periodStart: string
  periodEnd: string
  entitled: number
  used: number
  pending: number
  available: number
}

/* ───────────── Cumplimiento LFT ───────────── */

export type ComplianceLevel = 'Ok' | 'Warning' | 'Violation'

export interface ComplianceFinding {
  code: string
  message: string
  level: ComplianceLevel
  date: string | null
}

export interface WeekCompliance {
  weekStart: string
  workedMinutes: number
  ordinaryMinutes: number
  doubleMinutes: number
  tripleMinutes: number
  restDayMinutes: number
  authorizedOvertimeMinutes: number
  unauthorizedOvertimeMinutes: number
  legalWeeklyMinutes: number
  overtimeCapMinutes: number
  daysWithOvertime: number
  level: ComplianceLevel
  findings: ComplianceFinding[]
  overtimeMinutes: number
}

export interface ComplianceDay {
  date: string
  workedMinutes: number
  scheduledMinutes: number
  isWorkday: boolean
  isHoliday: boolean
  extraMinutes: number
  status: AttendanceStatus | null
}

export interface ComplianceRow {
  employeeId: string
  employeeNumber: string
  employeeName: string
  department: string | null
  isMinor: boolean
  week: WeekCompliance
  days: ComplianceDay[]
}

export interface WeeklyCompliance {
  weekStart: string
  weekEnd: string
  legalWeeklyHours: number
  overtimeCapHours: number
  summary: {
    people: number
    withViolations: number
    withWarnings: number
    doubleMinutes: number
    tripleMinutes: number
    unauthorizedMinutes: number
    restDayMinutes: number
  }
  rows: ComplianceRow[]
}

export type IntegrityStatus = 'Verified' | 'Partial' | 'Tampered'

export interface IntegrityReport {
  from: string
  to: string
  status: IntegrityStatus
  eventsChecked: number
  signatureFailures: number
  withoutSignature: number
  sealedDays: number
  unsealedDays: number
  brokenSeals: number
  chainIntact: boolean
  addedAfterSeal: number
  lastDigest: string | null
  verifiedAtUtc: string
  issues: { code: string; message: string; date: string | null; accessEventId: string | null }[]
}

/* ───────────── Rol de turnos, kioscos, seguridad y auditoría ───────────── */

export type ShiftMode = 'Policy' | 'Rest' | 'Clear'

export interface RosterRow {
  employeeId: string
  employeeNumber: string
  employeeName: string
  department: string | null
  basePolicyId: string | null
  assignments: { date: string; policyId: string | null; isRest: boolean; note: string | null; permanent?: boolean }[]
}

export interface Roster {
  from: string
  to: string
  rows: RosterRow[]
}

export interface Kiosk {
  id: string
  name: string
  workSiteId: string | null
  siteName: string | null
  isActive: boolean
  createdAtUtc: string
  lastSeenUtc: string | null
}

export interface KioskDisplay {
  kioskName: string
  siteName: string | null
  companyName: string
  primaryColor: string
  accentColor: string
  checkUrl: string
  expiresAtUtc: string
  slotSeconds: number
  recent: { firstName: string; kind: AccessKind; occurredAtUtc: string }[]
}

export interface SecuritySettings {
  maxGpsAccuracyMeters: number
  requireApprovedDevices: boolean
  sendCheckInReminders: boolean
  sendWeeklySummary: boolean
}

export interface AuditEntry {
  id: string
  occurredAtUtc: string
  userId: string | null
  action: string
  entityName: string
  entityId: string
  details: string | null
  ipAddress: string | null
}

/* ───────────── Historial de accesos (bitácora) ───────────── */

export type MovementOutcome = 'Accepted' | 'Rejected'
export type AccessRejection = 'OutsideGeofence' | 'LocationRequired' | 'InvalidSequence' | 'LowAccuracy' | 'UnapprovedDevice' | 'InvalidKioskCode' | 'MockedLocation' | 'SelfieRequired'

export interface AccessMovement {
  id: string
  employeeId: string
  employeeNumber: string
  employeeName: string
  kind: AccessKind
  occurredAtUtc: string
  /** Día en la zona horaria de la empresa ("yyyy-MM-dd"). */
  localDate: string
  outcome: MovementOutcome
  source: AccessSource | null
  withinGeofence: boolean | null
  latitude: number | null
  longitude: number | null
  rejectionReason: AccessRejection | null
  distanceMeters: number | null
  deviceKind: 'WebDesktop' | 'WebMobile' | 'MobileApp' | null
  device: string | null
  ipAddress: string | null
  /** true: lo registró el propio empleado; false: administración o carga masiva; null: dato no disponible. */
  selfService: boolean | null
  /** Precisión del GPS en metros al momento del registro o del intento. */
  accuracyMeters?: number | null
  /** Zona que aplicaba en ese momento (copia: no cambia si después se mueve la sede). */
  zone?: MovementZone | null
}

/** Una fila por empleado y día (calendario de la empresa). */
export interface AccessSheetRow {
  employeeId: string
  employeeNumber: string
  employeeName: string
  department: string | null
  localDate: string
  checkInUtc: string | null
  mealStartUtc: string | null
  mealEndUtc: string | null
  checkOutUtc: string | null
  accepted: number
  rejected: number
  outsideGeofence: number
  workedMinutes: number | null
}

export interface AccessSheet {
  items: AccessSheetRow[]
  total: number
  page: number
  pageSize: number
  timeZoneId: string
}

export interface MovementZone {
  kind: 'Office' | 'Home'
  name: string
  latitude: number
  longitude: number
  radiusMeters: number
}

export interface AccessHistorySummary {
  total: number
  accepted: number
  rejected: number
  outsideGeofence: number
  web: number
  mobile: number
  imported: number
}

export interface AccessHistory {
  items: AccessMovement[]
  total: number
  page: number
  pageSize: number
  summary: AccessHistorySummary
  timeZoneId: string
}

export interface AttendanceSummary {
  onTime: number
  late: number
  absent: number
  holiday: number
  restDay: number
  pending: number
  totalWorkedMinutes: number
  /** Días con registros de alguien sin política asignada. */
  noSchedule?: number
  justified?: number
}

export interface AttendanceReport {
  days: AttendanceDay[]
  summary: AttendanceSummary
}

export interface PolicyDay {
  day: Weekday
  isWorkday: boolean
  start: string
  end: string
  lateToleranceMinutes: number
  absenceThresholdMinutes: number
  mealMinutes: number
}

/** Reglas de tiempo extra de una política (se suman a los topes de la LFT, nunca los relajan). */
export interface OvertimeRules {
  /** Solo cuenta como extra pagable lo que tenga una autorización aprobada. */
  requireAuthorization: boolean
  /** Minutos que debe superar el excedente diario para contar como extra. */
  thresholdMinutes: number
  /** Redondeo hacia abajo del excedente diario a bloques de estos minutos (0 = sin redondeo). */
  roundingMinutes: number
}

export interface Policy {
  id: string
  name: string
  isActive: boolean
  days: PolicyDay[]
  overtime?: OvertimeRules | null
}

export interface Holiday {
  id: string
  date: string
  name: string
  isActive: boolean
}

export interface WorkSite {
  id: string
  name: string
  address: string | null
  latitude: number
  longitude: number
  radiusMeters: number
  requireInside: boolean
  isActive: boolean
}

export interface CreateSiteInput {
  name: string
  address: string | null
  latitude: number
  longitude: number
  radiusMeters: number
  requireInside: boolean
}

export interface Place {
  label: string
  latitude: number
  longitude: number
}

/* ───────────── Plataforma (super administrador) ───────────── */

export interface TenantRow {
  id: string
  name: string
  timeZoneId: string
  billingCycle: BillingCycle
  billingAmount: number
  monthlyEquivalent: number
  billingStartDate: string
  nextChargeDate: string | null
  isActive: boolean
  activeEmployees: number
  adminEmail: string | null
  createdAtUtc: string
  suspendedAtUtc: string | null
  /** Empleados activos que permite el plan; null = sin límite. */
  employeeLimit: number | null
  /** Positivo: lo que debe. Negativo: saldo a favor. */
  balance: number
  /** Último día de la suscripción; null = sin vencimiento. */
  subscriptionEndsOn: string | null
  subscriptionState: SubscriptionState
  /** Días que faltan para vencer (negativo: ya venció). */
  subscriptionDaysLeft: number | null
  /** Grupo de empresas: paga el grupo y sus empresas se administran desde el panel del grupo. */
  isGroup?: boolean
  /** Empresas dentro del grupo. */
  companies?: number
  /** Grupo: límite de empresas (null = sin límite). */
  maxCompanies?: number | null
  /** Grupo: empresas que se cobrarían hoy (activas). */
  billableCompanies?: number
  /** Importe del periodo: en un grupo, precio por empresa × empresas cobrables. */
  periodAmount?: number
}

export type SubscriptionState = 'Unlimited' | 'Active' | 'Grace' | 'Expired'

/** Vigencia de la suscripción de la empresa del usuario. */
export interface SubscriptionInfo {
  endsOn: string | null
  state: SubscriptionState
  daysLeft: number | null
  graceDays: number
}

export interface BillingChange {
  id: string
  previousCycle: BillingCycle | null
  previousAmount: number | null
  newCycle: BillingCycle
  newAmount: number
  effectiveFrom: string
  reason: string | null
  changedBy: string | null
  changedAtUtc: string
}

export interface PlatformOverview {
  tenants: number
  activeTenants: number
  suspendedTenants: number
  monthlyRecurringRevenue: number
  annualRecurringRevenue: number
  lifetimeRevenue: number
  expectedNext30Days: number
  activeEmployees: number
  currency: string
  collectedLast30Days: number
  outstandingBalance: number
  tenantsWithBalance: number
  byCycle: { cycle: BillingCycle; tenants: number; monthlyRecurring: number }[]
  upcomingCharges: { tenantId: string; tenantName: string; date: string; amount: number; cycle: BillingCycle }[]
  signupsByMonth: { month: string; count: number; monthlyRecurring: number }[]
}

export type PaymentMethod = 'Transfer' | 'Cash' | 'Card' | 'Check' | 'Other'

export interface Payment {
  id: string
  amount: number
  paidOn: string
  method: PaymentMethod
  reference: string | null
  notes: string | null
  recordedBy: string | null
  recordedAtUtc: string
  isVoided: boolean
  voidReason: string | null
  voidedAtUtc: string | null
}

export interface TenantStatement {
  tenantId: string
  tenantName: string
  expected: number
  paid: number
  /** Positivo: lo que debe. Negativo: saldo a favor. */
  balance: number
  nextChargeDate: string | null
  /** En un grupo, units = empresas cobradas en ese corte y unitPrice = precio por empresa. */
  charges: { date: string; amount: number; cycle: BillingCycle; units?: number; unitPrice?: number }[]
  payments: Payment[]
  /** Cargos adicionales con concepto (venta del sistema, implementación…). */
  extraCharges: ExtraCharge[]
}

export interface ExtraCharge {
  id: string
  concept: string
  amount: number
  chargedOn: string
  recordedBy: string | null
  recordedAtUtc: string
  isVoided: boolean
  voidReason: string | null
}

export interface TenantAdmin {
  userId: string
  email: string
  tenantId: string
  tenantName: string
  isGroupAdmin: boolean
  isActive: boolean
  isLockedOut: boolean
  lockedUntilUtc: string | null
  failedAttempts: number
  mustChangePassword: boolean
}

export interface RecordPaymentInput {
  amount: number
  paidOn: string
  method: PaymentMethod
  reference: string | null
  notes: string | null
}

export type AnnouncementSeverity = 'Info' | 'Warning' | 'Maintenance'

export interface Announcement {
  id: string
  title: string
  message: string
  severity: AnnouncementSeverity
  tenantId: string | null
  tenantName: string | null
  startsAtUtc: string
  endsAtUtc: string | null
  createdAtUtc: string
  archivedAtUtc: string | null
  isVisible: boolean
}

export interface ActiveAnnouncement {
  id: string
  title: string
  message: string
  severity: AnnouncementSeverity
  startsAtUtc: string
  endsAtUtc: string | null
}

export interface CreateAnnouncementInput {
  title: string
  message: string
  severity: AnnouncementSeverity
  tenantId: string | null
  startsAtUtc: string | null
  endsAtUtc: string | null
}

export type AlertSeverity = 'Info' | 'Warning' | 'Critical'

export interface PlatformAlert {
  kind: string
  severity: AlertSeverity
  tenantId: string | null
  tenantName: string | null
  title: string
  detail: string
}

/** Uso de una empresa: solo conteos y fechas, sin datos de personas. */
export interface TenantActivity {
  tenantId: string
  tenantName: string
  isActive: boolean
  activeEmployees: number
  usersWithAccess: number
  activeSessions: number
  events24Hours: number
  events7Days: number
  lastEventUtc: string | null
  lastSealDate: string | null
}

export interface PlatformActivity {
  events24Hours: number
  events7Days: number
  activeSessions: number
  usersWithAccess: number
  daily: { date: string; events: number }[]
  tenants: TenantActivity[]
}

export interface PlatformAuditEntry {
  id: string
  tenantId: string
  tenantName: string
  action: string
  details: string | null
  actor: string | null
  ipAddress: string | null
  occurredAtUtc: string
}

export interface SystemHealth {
  databaseOnline: boolean
  databaseLatencyMs: number
  databaseVersion: string | null
  databaseSizeBytes: number | null
  appliedMigrations: number
  pendingMigrations: number
  lastMigration: string | null
  tablesWithForcedRls: number
  version: string
  runtime: string
  operatingSystem: string
  environment: string
  processorCount: number
  workingSetBytes: number
  startedAtUtc: string
  serverTimeUtc: string
  currency: string
}

export interface CreateTenantInput {
  name: string
  timeZoneId: string
  billingCycle: BillingCycle
  billingAmount: number
  billingStartDate: string | null
  adminEmail: string
  adminPassword: string
  isGroup?: boolean
  maxCompanies?: number | null
}

export interface ChangeBillingInput {
  billingCycle: BillingCycle
  billingAmount: number
  effectiveFrom: string
  reason: string | null
}
