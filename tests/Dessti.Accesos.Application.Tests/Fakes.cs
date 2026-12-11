using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

/// <summary>Firma determinista para pruebas (SHA-256 del contenido con un prefijo).</summary>
internal sealed class FakeSigner : IIntegritySigner
{
    public string Sign(string canonicalContent) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("k|" + canonicalContent)));

    public bool Verify(string canonicalContent, string signature) => Sign(canonicalContent) == signature;
}

internal sealed class FakeClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal sealed class FakeUser : ICurrentUser
{
    public Guid? UserId { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public Guid? EmployeeId { get; init; }
    public string? IpAddress => "127.0.0.1";
    public string? UserAgent { get; init; } = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Safari/537.36";
    public HashSet<string> Roles { get; init; } = [];

    public bool IsInRole(string role) => Roles.Contains(role);
}

/// <summary>
/// Almacén en memoria que imita a EF: lo agregado no es visible hasta llamar a SaveChanges.
/// </summary>
/// <summary>Arma los casos de uso con el almacén falso (un solo lugar para los constructores).</summary>
internal static class Build
{
    public static Dessti.Accesos.Application.Attendance.ScheduleResolver Schedules(FakeStore s) => new(s, s);

    public static Dessti.Accesos.Application.Attendance.AttendanceService Attendance(FakeStore s, TimeProvider clock) =>
        new(s, s, s, s, s, Schedules(s), clock);

    public static Dessti.Accesos.Application.Access.RegisterAccessHandler Register(
        FakeStore s, FakeUser user, TimeProvider clock, IRealtimeNotifier? realtime = null, Dessti.Accesos.Application.Access.IFaceRepository? faces = null) =>
        new(s, s, s, s, s, s, Attendance(s, clock), Schedules(s), user, new Dessti.Accesos.Application.Employees.TeamScope(s, user), s, realtime ?? new FakeRealtime(), clock, faces);

    public static Dessti.Accesos.Application.Access.TodayAccessHandler Today(FakeStore s, FakeUser user, TimeProvider clock) =>
        new(s, s, s, s, s, user, new Dessti.Accesos.Application.Employees.TeamScope(s, user), Schedules(s), clock);
}

internal sealed class FakeStore : IUnitOfWork,
    ITenantRepository, IEmployeeRepository, IWorkSiteRepository, IAccessEventRepository, IAttendanceRepository, IDeviceRepository,
    IIncidenceRepository, IShiftRepository, IKioskRepository, IIntegrityRepository, IReminderRepository
{
    // Integridad
    public List<Dessti.Accesos.Domain.Compliance.IntegritySeal> Seals { get; } = [];

    public Task<Dessti.Accesos.Domain.Compliance.IntegritySeal?> LastSealAsync(CancellationToken ct) =>
        Task.FromResult(Seals.OrderByDescending(s => s.Date).FirstOrDefault());

    public Task<IReadOnlyList<Dessti.Accesos.Domain.Compliance.IntegritySeal>> ListSealsAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Dessti.Accesos.Domain.Compliance.IntegritySeal>>(Seals.Where(s => s.Date >= from && s.Date <= to).OrderBy(s => s.Date).ToList());

    public Task<Dessti.Accesos.Domain.Compliance.IntegritySeal?> SealBeforeAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(Seals.Where(s => s.Date < date).OrderByDescending(s => s.Date).FirstOrDefault());

    public void AddSeal(Dessti.Accesos.Domain.Compliance.IntegritySeal seal) => Seals.Add(seal);

    public Task<IReadOnlyList<AccessEvent>> ListEventsAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AccessEvent>>(SavedEvents.Where(e => e.OccurredAtUtc >= startUtc && e.OccurredAtUtc < endUtc).OrderBy(e => e.OccurredAtUtc).ToList());

    public Task<DateTimeOffset?> FirstEventAtAsync(CancellationToken ct) =>
        Task.FromResult(SavedEvents.Count == 0 ? (DateTimeOffset?)null : SavedEvents.Min(e => e.OccurredAtUtc));

    // Recordatorios
    public List<Dessti.Accesos.Domain.Compliance.ReminderLog> Reminders { get; } = [];

    public Task<bool> WasSentAsync(Guid employeeId, DateOnly date, Dessti.Accesos.Domain.Compliance.ReminderKind kind, CancellationToken ct) =>
        Task.FromResult(Reminders.Any(r => r.EmployeeId == employeeId && r.Date == date && r.Kind == kind));

    public void Add(Dessti.Accesos.Domain.Compliance.ReminderLog log) => Reminders.Add(log);

    /// <summary>Firma los registros al guardar, como hace el contexto real.</summary>
    public IIntegritySigner? Signer { get; set; }

    // Incidencias
    public List<Incidence> IncidenceList { get; } = [];

    Task<Incidence?> IIncidenceRepository.GetAsync(Guid id, CancellationToken ct) => Task.FromResult(IncidenceList.FirstOrDefault(i => i.Id == id));

    Task<PagedResult<Incidence>> IIncidenceRepository.ListAsync(IncidenceFilter filter, int page, int pageSize, CancellationToken ct)
    {
        var items = IncidenceList
            .Where(i => filter.EmployeeIds is null || filter.EmployeeIds.Contains(i.EmployeeId))
            .Where(i => filter.Status is null || i.Status == filter.Status)
            .Where(i => filter.Type is null || i.Type == filter.Type)
            .Where(i => filter.From is null || i.ToDate >= filter.From)
            .Where(i => filter.To is null || i.FromDate <= filter.To)
            .OrderByDescending(i => i.RequestedAtUtc)
            .ToList();
        return Task.FromResult(new PagedResult<Incidence>(items.Skip((page - 1) * pageSize).Take(pageSize).ToList(), items.Count, page, pageSize));
    }

    public Task<IReadOnlyList<Incidence>> ListApprovedAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Incidence>>(IncidenceList
            .Where(i => i.Status == IncidenceStatus.Approved && i.FromDate <= to && i.ToDate >= from && (employeeIds is null || employeeIds.Contains(i.EmployeeId)))
            .ToList());

    public Task<IReadOnlyList<Incidence>> ListOpenOverlappingAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Incidence>>(IncidenceList
            .Where(i => i.EmployeeId == employeeId && i.Status is IncidenceStatus.Pending or IncidenceStatus.Approved && i.FromDate <= to && i.ToDate >= from)
            .ToList());

    public Task<int> CountPendingAsync(IReadOnlySet<Guid>? employeeIds, Guid? excludeEmployeeId, CancellationToken ct) =>
        Task.FromResult(IncidenceList.Count(i => i.Status == IncidenceStatus.Pending
            && (employeeIds is null || employeeIds.Contains(i.EmployeeId)) && i.EmployeeId != excludeEmployeeId));

    public void Add(Incidence incidence) => IncidenceList.Add(incidence);

    // Rol de turnos
    public List<ShiftAssignment> Shifts { get; } = [];

    Task<ShiftAssignment?> IShiftRepository.GetAsync(Guid employeeId, DateOnly date, CancellationToken ct) =>
        Task.FromResult(Shifts.FirstOrDefault(s => s.EmployeeId == employeeId && s.Date == date));

    Task<IReadOnlyList<ShiftAssignment>> IShiftRepository.ListAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ShiftAssignment>>(Shifts.Where(s => s.Date >= from && s.Date <= to && (employeeIds is null || employeeIds.Contains(s.EmployeeId))).ToList());

    public void Add(ShiftAssignment assignment) => Shifts.Add(assignment);

    public void Remove(ShiftAssignment assignment) => Shifts.Remove(assignment);

    public List<ShiftRule> ShiftRuleList { get; } = [];

    Task<IReadOnlyList<ShiftRule>> IShiftRepository.ListRulesAsync(IReadOnlySet<Guid>? employeeIds, DateOnly from, DateOnly to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ShiftRule>>(ShiftRuleList
            .Where(r => r.StartDate <= to && (r.EndDate is null || r.EndDate >= from) && (employeeIds is null || employeeIds.Contains(r.EmployeeId)))
            .ToList());

    public void AddRule(ShiftRule rule) => ShiftRuleList.Add(rule);

    public void RemoveRule(ShiftRule rule) => ShiftRuleList.Remove(rule);

    // Kioscos
    public List<Kiosk> Kiosks { get; } = [];

    Task<Kiosk?> IKioskRepository.GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Kiosks.FirstOrDefault(k => k.Id == id));

    Task<IReadOnlyList<Kiosk>> IKioskRepository.ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<Kiosk>>(Kiosks);

    public void Add(Kiosk kiosk) => Kiosks.Add(kiosk);

    public Task<IReadOnlyList<AccessEvent>> RecentEventsAsync(Guid kioskId, DateTimeOffset sinceUtc, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AccessEvent>>(SavedEvents.Where(e => e.KioskId == kioskId && e.RecordedAtUtc >= sinceUtc).ToList());

    public List<EmployeeDevice> Devices { get; } = [];
    public List<AccessAttempt> Attempts { get; } = [];

    public Task<EmployeeDevice?> FindAsync(Guid employeeId, string fingerprint, CancellationToken ct) =>
        Task.FromResult(Devices.FirstOrDefault(d => d.EmployeeId == employeeId && d.Fingerprint == fingerprint));

    Task<IReadOnlyList<EmployeeDevice>> IDeviceRepository.ListAsync(IReadOnlySet<Guid>? employeeIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<EmployeeDevice>>(Devices.Where(d => employeeIds is null || employeeIds.Contains(d.EmployeeId)).ToList());

    public void Add(EmployeeDevice device) => Devices.Add(device);

    Task<IReadOnlyList<EmployeeDevice>> IDeviceRepository.GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<EmployeeDevice>>(Devices.Where(d => ids.Contains(d.Id)).ToList());

    public void AddAttempt(AccessAttempt attempt) => Attempts.Add(attempt);

    public Task<IReadOnlyList<AccessAttempt>> ListAttemptsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlySet<Guid>? employeeIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AccessAttempt>>(Attempts
            .Where(a => a.AttemptedAtUtc >= fromUtc && a.AttemptedAtUtc < toUtc && (employeeIds is null || employeeIds.Contains(a.EmployeeId)))
            .ToList());

    public Tenant? Tenant { get; set; }
    public List<Employee> EmployeeList { get; } = [];
    public List<WorkSite> Sites { get; } = [];
    public List<AttendancePolicy> Policies { get; } = [];
    public List<Holiday> Holidays { get; } = [];

    public List<AccessEvent> SavedEvents { get; } = [];
    public List<AccessEvent> PendingEvents { get; } = [];
    public List<AttendanceDay> SavedDays { get; } = [];
    public List<AttendanceDay> PendingDays { get; } = [];

    public int SaveCount { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken ct)
    {
        if (Signer is not null)
        {
            foreach (var pending in PendingEvents.Where(e => e.Signature is null))
            {
                pending.Sign(Signer.Sign(pending.CanonicalContent()));
            }
        }

        SavedEvents.AddRange(PendingEvents);
        SavedDays.AddRange(PendingDays);
        PendingEvents.Clear();
        PendingDays.Clear();
        SaveCount++;
        return Task.FromResult(1);
    }

    // Tenants
    Task<Tenant?> ITenantRepository.GetAsync(Guid tenantId, CancellationToken ct) => Task.FromResult(Tenant);

    public TenantLogo? Logo { get; set; }

    public Task<TenantLogo?> GetLogoAsync(Guid tenantId, CancellationToken ct) =>
        Task.FromResult(Logo is { } logo && logo.TenantId == tenantId ? logo : null);

    public void AddLogo(TenantLogo logo) => Logo = logo;

    public void RemoveLogo(TenantLogo logo) => Logo = null;

    // Employees
    Task<Employee?> IEmployeeRepository.GetAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(EmployeeList.FirstOrDefault(e => e.Id == id));

    public Task<IReadOnlyList<Employee>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Employee>>(EmployeeList.Where(e => ids.Contains(e.Id)).ToList());

    public Task<int> CountActiveAsync(CancellationToken ct) => Task.FromResult(EmployeeList.Count(e => e.IsActive));

    public Task<IReadOnlyList<Guid>> SearchIdsAsync(string text, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>(EmployeeList
            .Where(e => e.FullName.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
                || e.EmployeeNumber.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
                || e.Email.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName)
            .Select(e => e.Id)
            .Take(limit)
            .ToList());

    // Misma semántica que el GROUP BY del repositorio real (día local de la empresa).
    public Task<PagedResult<AccessSheetRow>> ListSheetAsync(AccessMovementFilter filter, string timeZoneId, bool onlyIssues, int page, int pageSize, CancellationToken ct)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var rows = Movements(filter)
            .GroupBy(r => (r.EmployeeId, Date: DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(r.OccurredAtUtc, tz).DateTime)))
            .Select(g =>
            {
                var person = EmployeeList.First(e => e.Id == g.Key.EmployeeId);
                var accepted = g.Where(r => !r.Rejected).ToList();
                DateTimeOffset? First(AccessKind k) => accepted.Where(r => r.Kind == k).Select(r => (DateTimeOffset?)r.OccurredAtUtc).Min();
                DateTimeOffset? Last(AccessKind k) => accepted.Where(r => r.Kind == k).Select(r => (DateTimeOffset?)r.OccurredAtUtc).Max();
                return new AccessSheetRow(
                    person.Id, person.EmployeeNumber, person.FullName, person.Department, g.Key.Date,
                    First(AccessKind.CheckIn), First(AccessKind.MealStart), Last(AccessKind.MealEnd), Last(AccessKind.CheckOut),
                    accepted.Count, g.Count(r => r.Rejected), g.Count(r => r.WithinGeofence == false));
            })
            .Where(r => !onlyIssues || r.Rejected > 0 || r.OutsideGeofence > 0)
            .OrderByDescending(r => r.LocalDate)
            .ThenBy(r => r.FullName)
            .ToList();
        return Task.FromResult(new PagedResult<AccessSheetRow>(rows.Skip((page - 1) * pageSize).Take(pageSize).ToList(), rows.Count, page, pageSize));
    }

    public Task<bool> NumberExistsAsync(string employeeNumber, CancellationToken ct) =>
        Task.FromResult(EmployeeList.Any(e => e.EmployeeNumber == employeeNumber));

    public Task<bool> EmailExistsAsync(string email, CancellationToken ct) =>
        Task.FromResult(EmployeeList.Any(e => e.Email == email));

    public Task<PagedResult<Employee>> ListAsync(string? search, bool? active, int page, int pageSize, CancellationToken ct, IReadOnlySet<Guid>? onlyIds = null)
    {
        var items = EmployeeList.Where(e => onlyIds is null || onlyIds.Contains(e.Id)).ToList();
        return Task.FromResult(new PagedResult<Employee>(items, items.Count, page, pageSize));
    }

    public Task<IReadOnlyList<Employee>> FindByNumbersAsync(IReadOnlyCollection<string> employeeNumbers, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Employee>>(EmployeeList.Where(e => employeeNumbers.Contains(e.EmployeeNumber)).ToList());

    public Task<IReadOnlyList<Guid>> ListTeamIdsAsync(Guid managerId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>(EmployeeList.Where(e => e.ManagerId == managerId).Select(e => e.Id).ToList());

    // Misma regla que el repositorio real.
    public Task<IReadOnlyList<Guid>> ListIdsForClosingAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>(EmployeeList
            .Where(e => e.PolicyId != null
                && e.HiredOn <= date
                && ((e.TerminatedOn == null && e.IsActive) || (e.TerminatedOn != null && e.TerminatedOn >= date)))
            .Select(e => e.Id)
            .ToList());

    public void Add(Employee employee) => EmployeeList.Add(employee);

    public List<EmployeePhoto> Photos { get; } = [];

    public Task<EmployeePhoto?> GetPhotoAsync(Guid employeeId, CancellationToken ct) =>
        Task.FromResult(Photos.FirstOrDefault(p => p.EmployeeId == employeeId));

    public void AddPhoto(EmployeePhoto photo) => Photos.Add(photo);

    public void RemovePhoto(EmployeePhoto photo) => Photos.Remove(photo);

    // Work sites
    Task<WorkSite?> IWorkSiteRepository.GetAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Sites.FirstOrDefault(s => s.Id == id));

    Task<IReadOnlyList<WorkSite>> IWorkSiteRepository.ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<WorkSite>>(Sites);

    public void Add(WorkSite site) => Sites.Add(site);

    // Access events
    public Task<AccessKind?> LastKindAsync(Guid employeeId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        Task.FromResult(SavedEvents
            .Where(e => e.EmployeeId == employeeId && e.OccurredAtUtc >= startUtc && e.OccurredAtUtc < endUtc)
            .OrderByDescending(e => e.OccurredAtUtc)
            .Select(e => (AccessKind?)e.Kind)
            .FirstOrDefault());

    Task<IReadOnlyList<AccessEvent>> IAccessEventRepository.ListAsync(Guid employeeId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AccessEvent>>(SavedEvents
            .Where(e => e.EmployeeId == employeeId && e.OccurredAtUtc >= startUtc && e.OccurredAtUtc < endUtc)
            .OrderBy(e => e.OccurredAtUtc)
            .ToList());

    public void Add(AccessEvent accessEvent) => PendingEvents.Add(accessEvent);

    private static ZoneSnapshot? Zone(WorkZoneKind? kind, string? name, double? lat, double? lon, int? radius) =>
        kind is { } k && name is not null && lat is { } la && lon is { } lo && radius is { } r ? new ZoneSnapshot(k, name, la, lo, r) : null;

    // Misma semántica que el UNION ALL del repositorio real.
    private IEnumerable<AccessMovementRow> Movements(AccessMovementFilter f) =>
        SavedEvents
            .Where(e => e.OccurredAtUtc >= f.FromUtc && e.OccurredAtUtc < f.ToUtc)
            .Select(e => new AccessMovementRow(
                e.Id, e.EmployeeId, e.Kind, e.OccurredAtUtc, false, e.Source, e.WithinGeofence, e.Latitude, e.Longitude,
                null, null, e.DeviceId, e.IpAddress, e.SelfService, e.AccuracyMeters, Zone(e.ZoneKind, e.ZoneName, e.ZoneLatitude, e.ZoneLongitude, e.ZoneRadiusMeters)))
            .Concat(Attempts
                .Where(a => a.AttemptedAtUtc >= f.FromUtc && a.AttemptedAtUtc < f.ToUtc)
                .Select(a => new AccessMovementRow(
                    a.Id, a.EmployeeId, a.Kind, a.AttemptedAtUtc, true, null, null, a.Latitude, a.Longitude,
                    a.Reason, a.DistanceMeters, a.DeviceId, a.IpAddress, true, a.AccuracyMeters,
                    Zone(a.ZoneKind, a.ZoneName, a.ZoneLatitude, a.ZoneLongitude, a.ZoneRadiusMeters))))
            .Where(r => f.EmployeeIds is null || f.EmployeeIds.Contains(r.EmployeeId))
            .Where(r => f.Kind is null || r.Kind == f.Kind)
            .Where(r => f.Rejected is null || r.Rejected == f.Rejected);

    public Task<PagedResult<AccessMovementRow>> ListMovementsAsync(AccessMovementFilter filter, int page, int pageSize, CancellationToken ct)
    {
        var all = Movements(filter).OrderByDescending(r => r.OccurredAtUtc).ThenByDescending(r => r.Id).ToList();
        return Task.FromResult(new PagedResult<AccessMovementRow>(all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), all.Count, page, pageSize));
    }

    public Task<AccessMovementCounts> CountMovementsAsync(AccessMovementFilter filter, CancellationToken ct)
    {
        var all = Movements(filter).ToList();
        var ok = all.Where(r => !r.Rejected).ToList();
        return Task.FromResult(new AccessMovementCounts(
            ok.Count,
            all.Count - ok.Count,
            ok.Count(r => r.WithinGeofence == false),
            ok.Count(r => r.Source == AccessSource.Web),
            ok.Count(r => r.Source == AccessSource.Mobile),
            ok.Count(r => r.Source == AccessSource.Import)));
    }

    // Attendance
    public Task<AttendancePolicy?> GetPolicyAsync(Guid policyId, CancellationToken ct) =>
        Task.FromResult(Policies.FirstOrDefault(p => p.Id == policyId));

    public Task<IReadOnlyList<AttendancePolicy>> ListPoliciesAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AttendancePolicy>>(Policies);

    public void AddPolicy(AttendancePolicy policy) => Policies.Add(policy);

    public Task<bool> IsHolidayAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(Holidays.Any(h => h.Date == date && h.IsActive));

    public Task<Holiday?> GetHolidayAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Holidays.FirstOrDefault(h => h.Id == id));

    public Task<IReadOnlyList<Holiday>> ListHolidaysAsync(int year, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Holiday>>(Holidays.Where(h => h.Date.Year == year).ToList());

    public Task<bool> HolidayExistsAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(Holidays.Any(h => h.Date == date));

    public void AddHoliday(Holiday holiday) => Holidays.Add(holiday);

    public Task<AttendanceDay?> GetDayAsync(Guid employeeId, DateOnly date, CancellationToken ct) =>
        Task.FromResult(SavedDays.Concat(PendingDays).FirstOrDefault(d => d.EmployeeId == employeeId && d.Date == date));

    public Task<IReadOnlyList<AttendanceDay>> ListDaysAsync(Guid? employeeId, DateOnly from, DateOnly to, CancellationToken ct, IReadOnlySet<Guid>? onlyEmployees = null) =>
        Task.FromResult<IReadOnlyList<AttendanceDay>>(SavedDays
            .Where(d => d.Date >= from && d.Date <= to && (employeeId is null || d.EmployeeId == employeeId))
            .Where(d => employeeId is not null || onlyEmployees is null || onlyEmployees.Contains(d.EmployeeId))
            .ToList());

    public void AddDay(AttendanceDay day) => PendingDays.Add(day);
}

/// <summary>Servicio de autenticación falso: registra las llamadas para verificarlas.</summary>
internal sealed class FakeAuth : IAuthService
{
    public bool RejectNewUsers { get; set; }
    public List<NewUser> Created { get; } = [];
    public Dictionary<Guid, bool> EmployeeAccess { get; } = [];

    public Task<Dessti.Accesos.Domain.Common.Result<LoginOutcome>> LoginAsync(string email, string password, string? ipAddress, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<Dessti.Accesos.Domain.Common.Result<TokenPair>> CompleteTwoFactorLoginAsync(string challenge, string code, string? ipAddress, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<Dessti.Accesos.Domain.Common.Result<TokenPair>> RefreshAsync(string refreshToken, string? ipAddress, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<Dessti.Accesos.Domain.Common.Result> RevokeAsync(string refreshToken, string? ipAddress, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<Dessti.Accesos.Domain.Common.Result<TokenPair>> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, string? ipAddress, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<Dessti.Accesos.Domain.Common.Result> CanCreateUserAsync(string email, string password, CancellationToken ct) =>
        Task.FromResult(RejectNewUsers
            ? Dessti.Accesos.Domain.Common.Result.Failure(new Dessti.Accesos.Domain.Common.Error("auth.password_weak", "Contraseña débil."))
            : Dessti.Accesos.Domain.Common.Result.Success());

    public Task<PasswordResetRequest?> BeginPasswordResetAsync(string email, CancellationToken ct, bool shortCode = false) =>
        Task.FromResult<PasswordResetRequest?>(null);

    public Task<Dessti.Accesos.Domain.Common.Result> ResetPasswordAsync(string token, string newPassword, string? ipAddress, CancellationToken ct) =>
        Task.FromResult(Dessti.Accesos.Domain.Common.Result.Success());

    public Task<Dessti.Accesos.Domain.Common.Result<Guid>> CreateUserAsync(NewUser user, CancellationToken ct)
    {
        Created.Add(user);
        return Task.FromResult(Dessti.Accesos.Domain.Common.Result<Guid>.Success(Guid.CreateVersion7()));
    }

    public Task SetEmployeeAccessAsync(Guid employeeId, bool active, CancellationToken ct)
    {
        EmployeeAccess[employeeId] = active;
        return Task.CompletedTask;
    }

    /// <summary>Rol por empleado con cuenta; los empleados creados con contraseña entran como Employee.</summary>
    public Dictionary<Guid, string> RolesByEmployee { get; } = [];
    public List<(Guid EmployeeId, string Password)> TemporaryPasswords { get; } = [];
    public List<Guid> Unlocked { get; } = [];

    public Task<Dessti.Accesos.Domain.Common.Result<TokenPair>> SwitchCompanyAsync(Guid userId, Guid? tenantId, string? ipAddress, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<Dessti.Accesos.Domain.Common.Result> UnlockEmployeeAsync(Guid employeeId, CancellationToken ct)
    {
        Unlocked.Add(employeeId);
        return Task.FromResult(Dessti.Accesos.Domain.Common.Result.Success());
    }

    public Task<Dessti.Accesos.Domain.Common.Result> SetTemporaryPasswordForUserAsync(Guid userId, string temporaryPassword, CancellationToken ct) =>
        Task.FromResult(Dessti.Accesos.Domain.Common.Result.Success());

    public Task<IReadOnlyDictionary<Guid, EmployeeAccount>> GetEmployeeAccountsAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct)
    {
        IReadOnlyDictionary<Guid, EmployeeAccount> result = employeeIds
            .Where(id => RolesByEmployee.ContainsKey(id) || Created.Any(u => u.EmployeeId == id))
            .ToDictionary(id => id, id => new EmployeeAccount(Guid.Empty, RolesByEmployee.GetValueOrDefault(id, Roles.Employee), true, false));
        return Task.FromResult(result);
    }

    public Task<Dessti.Accesos.Domain.Common.Result> SetEmployeeRoleAsync(Guid employeeId, string role, CancellationToken ct)
    {
        if (RolesByEmployee.GetValueOrDefault(employeeId) == Roles.Admin && role != Roles.Admin
            && !RolesByEmployee.Any(kv => kv.Value == Roles.Admin && kv.Key != employeeId))
        {
            return Task.FromResult(Dessti.Accesos.Domain.Common.Result.Failure(
                Dessti.Accesos.Domain.Common.Error.Conflict("auth.last_admin", "Último administrador.")));
        }

        RolesByEmployee[employeeId] = role;
        return Task.FromResult(Dessti.Accesos.Domain.Common.Result.Success());
    }

    public Task<Dessti.Accesos.Domain.Common.Result> SetTemporaryPasswordAsync(Guid employeeId, string temporaryPassword, CancellationToken ct)
    {
        TemporaryPasswords.Add((employeeId, temporaryPassword));
        return Task.FromResult(Dessti.Accesos.Domain.Common.Result.Success());
    }
}

/// <summary>Correo falso: registra lo enviado y nunca falla.</summary>
internal sealed class FakeEmail : IEmailSender
{
    public List<EmailMessage> Sent { get; } = [];

    public Task<bool> SendAsync(EmailMessage message, CancellationToken ct)
    {
        Sent.Add(message);
        return Task.FromResult(true);
    }
}

internal sealed class FakeEmailComposer : IEmailComposer
{
    public EmailMessage Welcome(string toEmail, string toName, string companyName, string temporaryPassword, string loginUrl, string? customText = null) =>
        new(toEmail, toName, "Bienvenido", $"<p>{customText ?? "bienvenido"}</p>", customText ?? "bienvenido");

    public EmailMessage AccessSuspended(string toEmail, string toName, string companyName, string? customText = null) =>
        new(toEmail, toName, "Baja", "<p>baja</p>", customText ?? "baja");

    public EmailMessage PasswordReset(string toEmail, string toName, string companyName, string resetUrl, int expiresMinutes) =>
        new(toEmail, toName, "Restablecer", "<p>restablecer</p>", "restablecer");

    public EmailMessage TemporaryPasswordIssued(string toEmail, string toName, string companyName, string temporaryPassword, string loginUrl, string? customText = null) =>
        new(toEmail, toName, "Temporal", "<p>temporal</p>", "temporal");

    public EmailMessage Notice(
        string toEmail,
        string toName,
        string subject,
        string heading,
        IReadOnlyList<string> paragraphs,
        IReadOnlyList<(string Label, string Value)>? facts = null,
        string? buttonLabel = null,
        string? buttonUrl = null) =>
        new(toEmail, toName, subject, $"<p>{heading}</p>", string.Join("\n", paragraphs));
}

internal sealed class FakeUrls : IAppUrlProvider
{
    public string LoginUrl() => "http://localhost/login";

    public string PasswordResetUrl(string token) => $"http://localhost/restablecer?token={token}";

    public string PageUrl(string path) => $"http://localhost/{path.TrimStart('/')}";
}

internal sealed class FakeImportReader(IReadOnlyList<Dessti.Accesos.Application.Employees.EmployeeImportRow> rows)
    : Dessti.Accesos.Application.Employees.IEmployeeImportReader
{
    public Dessti.Accesos.Domain.Common.Result<IReadOnlyList<Dessti.Accesos.Application.Employees.EmployeeImportRow>> Read(Stream file) =>
        Dessti.Accesos.Domain.Common.Result<IReadOnlyList<Dessti.Accesos.Application.Employees.EmployeeImportRow>>.Success(rows);
}

internal sealed class FakePasswords : ITemporaryPasswordGenerator
{
    private int _counter;

    public string Generate() => $"Temporal-Segura-{++_counter}!";
}

internal sealed class FakeReports : Dessti.Accesos.Application.Reporting.IReportGenerator
{
    public Dessti.Accesos.Application.Reporting.ReportFile AttendancePdf(Dessti.Accesos.Application.Reporting.AttendanceReportData data) =>
        new([], "application/pdf", "r.pdf");

    public Dessti.Accesos.Application.Reporting.ReportFile AttendanceExcel(Dessti.Accesos.Application.Reporting.AttendanceReportData data) =>
        new([], "x", "r.xlsx");

    public Dessti.Accesos.Application.Reporting.ReportFile EmployeeImportTemplate() => new([], "x", "t.xlsx");

    public Dessti.Accesos.Application.Reporting.ReportFile AccessImportTemplate() => new([], "x", "a.xlsx");

    public Dessti.Accesos.Application.Reporting.ReportFile AccessHistoryExcel(Dessti.Accesos.Application.Reporting.AccessHistoryReportData data) =>
        new([], "x", "h.xlsx");

    public Dessti.Accesos.Application.Reporting.ReportFile PayrollExcel(Dessti.Accesos.Application.Compliance.PayrollReportData data) =>
        new([], "x", "p.xlsx");
}

/// <summary>Difusión en tiempo real falsa: registra los avisos enviados.</summary>
internal sealed class FakeRealtime : IRealtimeNotifier
{
    public List<(Guid TenantId, AccessActivity Activity)> Sent { get; } = [];

    public Task AccessRegisteredAsync(Guid tenantId, AccessActivity activity, CancellationToken ct)
    {
        Sent.Add((tenantId, activity));
        return Task.CompletedTask;
    }
}
