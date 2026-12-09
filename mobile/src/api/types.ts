export type AccessKind = 'CheckIn' | 'MealStart' | 'MealEnd' | 'CheckOut'

export interface Me {
  userId: string
  tenantId: string | null
  tenantName: string | null
  employeeId: string | null
  fullName: string | null
  email: string
  roles: string[]
  mustChangePassword: boolean
  photoVersion?: string | null
}

export interface FaceStatus {
  enrolled: boolean
  needsEnrollment: boolean
  /** "first": nunca se ha enrolado. "expired": venció a los 90 días. */
  reason: 'first' | 'expired' | null
  enrolledAtUtc: string | null
  expiresAtUtc: string | null
  validityDays: number
  consentVersion: string
}

export interface MobileAuthResponse {
  accessToken: string
  expiresAtUtc: string
  refreshToken: string
  refreshExpiresAtUtc: string
}

export interface TwoFactorRequired {
  twoFactorRequired: true
  challenge: string
}

export interface AccessEvent {
  id: string
  kind: AccessKind
  occurredAtUtc: string
  withinGeofence: boolean | null
}

export interface SiteInfo {
  name: string
  latitude: number
  longitude: number
  radiusMeters: number
  requireInside: boolean
  kind: 'Office' | 'Home'
  address: string | null
}

export interface TodayAccess {
  date: string
  events: AccessEvent[]
  allowedNext: AccessKind[]
  isHoliday: boolean
  schedule: {
    isWorkday: boolean
    start: string
    end: string
    lateToleranceMinutes: number
    mealMinutes: number
    overnight: boolean
    fromRoster: boolean
  } | null
  site: SiteInfo | null
  workMode: 'Office' | 'Home' | 'Anywhere'
}

export interface RegisterAccessInput {
  kind: AccessKind
  latitude?: number | null
  longitude?: number | null
  accuracyMeters?: number | null
  kioskCode?: string | null
  locationMocked?: boolean
  selfieId?: string
  source: 'Mobile'
}

export type AttendanceStatus = 'Pending' | 'OnTime' | 'Late' | 'Absent' | 'Holiday' | 'RestDay' | 'NoSchedule' | 'Justified'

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
  missingCheckOut: boolean
  rejectedAttempts: number
}

export interface AttendanceSummary {
  onTime: number
  late: number
  absent: number
  holiday: number
  restDay: number
  pending: number
  totalWorkedMinutes: number
  justified?: number
}

export interface AttendanceReport {
  days: AttendanceDay[]
  summary: AttendanceSummary
}

export type IncidenceType = 'MissedPunch' | 'Permission' | 'Vacation' | 'SickLeave' | 'AbsenceJustification' | 'OvertimeAuthorization'
export type IncidenceStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled'

export interface Incidence {
  id: string
  type: IncidenceType
  fromDate: string
  toDate: string
  punchKind: AccessKind | null
  punchTime: string | null
  reason: string
  status: IncidenceStatus
  requestedAtUtc: string
  reviewedByName: string | null
  reviewComment: string | null
  canCancel: boolean
}

export interface CreateIncidenceInput {
  employeeId: null
  type: IncidenceType
  fromDate: string
  toDate: string
  reason: string
  punchKind: AccessKind | null
  punchTime: string | null
  minutes: null
}

export interface VacationBalance {
  serviceYear: number
  periodStart: string
  periodEnd: string
  entitled: number
  used: number
  pending: number
  available: number
}

export interface Paged<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

export type MovementOutcome = 'Accepted' | 'Rejected'

export interface AccessMovement {
  id: string
  kind: AccessKind
  occurredAtUtc: string
  localDate: string
  outcome: MovementOutcome
  withinGeofence: boolean | null
  rejectionReason: string | null
  distanceMeters: number | null
  deviceKind: 'WebDesktop' | 'WebMobile' | 'MobileApp' | null
}

export interface AccessHistory {
  items: AccessMovement[]
  total: number
  summary: { total: number; accepted: number; rejected: number; outsideGeofence: number; web: number; mobile: number; imported: number }
}
