using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Dessti.Accesos.Infrastructure.Persistence;

internal sealed class TenantRepository(AppDbContext db) : ITenantRepository
{
    public Task<Tenant?> GetAsync(Guid tenantId, CancellationToken ct) =>
        db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);

    public Task<TenantLogo?> GetLogoAsync(Guid tenantId, CancellationToken ct) =>
        db.TenantLogos.FirstOrDefaultAsync(l => l.TenantId == tenantId, ct);

    public void AddLogo(TenantLogo logo) => db.TenantLogos.Add(logo);

    public void RemoveLogo(TenantLogo logo) => db.TenantLogos.Remove(logo);
}

internal sealed class DeviceRepository(AppDbContext db) : IDeviceRepository
{
    public Task<EmployeeDevice?> FindAsync(Guid employeeId, string fingerprint, CancellationToken ct) =>
        db.EmployeeDevices.FirstOrDefaultAsync(d => d.EmployeeId == employeeId && d.Fingerprint == fingerprint, ct);

    public async Task<IReadOnlyList<EmployeeDevice>> ListAsync(IReadOnlySet<Guid>? employeeIds, CancellationToken ct)
    {
        var query = db.EmployeeDevices.AsNoTracking();
        if (employeeIds is not null)
        {
            var ids = employeeIds.ToList();
            query = query.Where(d => ids.Contains(d.EmployeeId));
        }

        return await query.OrderByDescending(d => d.LastSeenUtc).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EmployeeDevice>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var list = ids.ToList();
        return await db.EmployeeDevices.AsNoTracking().Where(d => list.Contains(d.Id)).ToListAsync(ct);
    }

    public void Add(EmployeeDevice device) => db.EmployeeDevices.Add(device);

    public void AddAttempt(AccessAttempt attempt) => db.AccessAttempts.Add(attempt);

    public async Task<IReadOnlyList<AccessAttempt>> ListAttemptsAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        IReadOnlySet<Guid>? employeeIds,
        CancellationToken ct)
    {
        var query = db.AccessAttempts.AsNoTracking().Where(a => a.AttemptedAtUtc >= fromUtc && a.AttemptedAtUtc < toUtc);
        if (employeeIds is not null)
        {
            var ids = employeeIds.ToList();
            query = query.Where(a => ids.Contains(a.EmployeeId));
        }

        return await query.ToListAsync(ct);
    }
}

internal sealed class FaceRepository(AppDbContext db) : Application.Access.IFaceRepository
{
    public Task<FaceEnrollment?> GetEnrollmentAsync(Guid employeeId, CancellationToken ct) =>
        db.FaceEnrollments.FirstOrDefaultAsync(e => e.EmployeeId == employeeId, ct);

    public void AddEnrollment(FaceEnrollment enrollment) => db.FaceEnrollments.Add(enrollment);

    public Task<AccessSelfie?> GetSelfieAsync(Guid id, CancellationToken ct) =>
        db.AccessSelfies.FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<AccessSelfie?> GetSelfieOfMovementAsync(Guid movementId, CancellationToken ct) =>
        db.AccessSelfies.FirstOrDefaultAsync(s => s.AccessEventId == movementId || s.AccessAttemptId == movementId, ct);

    public void AddSelfie(AccessSelfie selfie) => db.AccessSelfies.Add(selfie);

    public Task<int> DeleteSelfiesOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct) =>
        db.AccessSelfies.Where(s => s.TakenAtUtc < cutoffUtc).ExecuteDeleteAsync(ct);
}

internal sealed class PushDeviceRepository(AppDbContext db) : Application.Notifications.IPushDeviceRepository
{
    public Task<Domain.Notifications.PushDevice?> GetByTokenAsync(string token, CancellationToken ct) =>
        db.PushDevices.FirstOrDefaultAsync(d => d.Token == token, ct);

    public async Task<IReadOnlyList<Domain.Notifications.PushDevice>> ListForEmployeesAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct) =>
        employeeIds.Count == 0
            ? []
            : await db.PushDevices.AsNoTracking().Where(d => d.EmployeeId != null && employeeIds.Contains(d.EmployeeId.Value)).ToListAsync(ct);

    public void Add(Domain.Notifications.PushDevice device) => db.PushDevices.Add(device);

    public void Remove(Domain.Notifications.PushDevice device) => db.PushDevices.Remove(device);
}

internal sealed class EmployeeRepository(AppDbContext db) : IEmployeeRepository
{
    public Task<Employee?> GetAsync(Guid id, CancellationToken ct) =>
        db.Employees.FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task<IReadOnlyList<Employee>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToListAsync(ct);
    }

    public Task<EmployeePhoto?> GetPhotoAsync(Guid employeeId, CancellationToken ct) =>
        db.EmployeePhotos.FirstOrDefaultAsync(p => p.EmployeeId == employeeId, ct);

    public void AddPhoto(EmployeePhoto photo) => db.EmployeePhotos.Add(photo);

    public void RemovePhoto(EmployeePhoto photo) => db.EmployeePhotos.Remove(photo);

    public Task<bool> NumberExistsAsync(string employeeNumber, CancellationToken ct) =>
        db.Employees.AnyAsync(e => e.EmployeeNumber == employeeNumber, ct);

    public Task<int> CountActiveAsync(CancellationToken ct) => db.Employees.CountAsync(e => e.IsActive, ct);

    public async Task<IReadOnlyList<Guid>> SearchIdsAsync(string text, int limit, CancellationToken ct)
    {
        // Comodines escapados: el texto del usuario nunca se interpreta como patrón.
        var pattern = $"%{text.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
        return await db.Employees.AsNoTracking()
            .Where(e => EF.Functions.ILike(e.FullName, pattern, @"\")
                || EF.Functions.ILike(e.EmployeeNumber, pattern, @"\")
                || EF.Functions.ILike(e.Email, pattern, @"\"))
            .OrderBy(e => e.FullName)
            .Select(e => e.Id)
            .Take(limit)
            .ToListAsync(ct);
    }

    public Task<bool> EmailExistsAsync(string email, CancellationToken ct) =>
        db.Employees.AnyAsync(e => e.Email == email, ct);

    public async Task<IReadOnlyList<Employee>> FindByNumbersAsync(IReadOnlyCollection<string> employeeNumbers, CancellationToken ct)
    {
        if (employeeNumbers.Count == 0)
        {
            return [];
        }

        var numbers = employeeNumbers.ToList();
        return await db.Employees.AsNoTracking().Where(e => numbers.Contains(e.EmployeeNumber)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListTeamIdsAsync(Guid managerId, CancellationToken ct) =>
        await db.Employees.AsNoTracking().Where(e => e.ManagerId == managerId).Select(e => e.Id).ToListAsync(ct);

    public async Task<PagedResult<Employee>> ListAsync(
        string? search,
        bool? active,
        int page,
        int pageSize,
        CancellationToken ct,
        IReadOnlySet<Guid>? onlyIds = null)
    {
        var query = db.Employees.AsNoTracking().AsQueryable();

        if (onlyIds is not null)
        {
            var ids = onlyIds.ToList();
            query = query.Where(e => ids.Contains(e.Id));
        }

        if (active is { } isActive)
        {
            query = query.Where(e => e.IsActive == isActive);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            // ILike con parámetros: sin concatenar SQL, inmune a inyección.
            var pattern = $"%{EscapeLike(search.Trim())}%";
            query = query.Where(e =>
                EF.Functions.ILike(e.FullName, pattern, "\\")
                || EF.Functions.ILike(e.EmployeeNumber, pattern, "\\")
                || EF.Functions.ILike(e.Email, pattern, "\\"));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(e => e.FullName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<Employee>(items, total, page, pageSize);
    }

    public async Task<IReadOnlyList<Guid>> ListIdsForClosingAsync(DateOnly date, CancellationToken ct) =>
        await db.Employees.AsNoTracking()
            .Where(e => e.PolicyId != null
                && e.HiredOn <= date
                && ((e.TerminatedOn == null && e.IsActive) || (e.TerminatedOn != null && e.TerminatedOn >= date)))
            .Select(e => e.Id)
            .ToListAsync(ct);

    public void Add(Employee employee) => db.Employees.Add(employee);

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}

internal sealed class WorkSiteRepository(AppDbContext db) : IWorkSiteRepository
{
    public Task<WorkSite?> GetAsync(Guid id, CancellationToken ct) =>
        db.WorkSites.FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<WorkSite>> ListAsync(CancellationToken ct) =>
        await db.WorkSites.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);

    public void Add(WorkSite site) => db.WorkSites.Add(site);
}

/// <summary>Fila cruda del historial combinado (registros aceptados ∪ intentos rechazados).</summary>
internal sealed class MovementSqlRow
{
    [Column("id")] public Guid Id { get; set; }
    [Column("employee_id")] public Guid EmployeeId { get; set; }
    [Column("kind")] public string Kind { get; set; } = string.Empty;
    [Column("occurred_at_utc")] public DateTimeOffset OccurredAtUtc { get; set; }
    [Column("rejected")] public bool Rejected { get; set; }
    [Column("source")] public string? Source { get; set; }
    [Column("within_geofence")] public bool? WithinGeofence { get; set; }
    [Column("latitude")] public double? Latitude { get; set; }
    [Column("longitude")] public double? Longitude { get; set; }
    [Column("reason")] public string? Reason { get; set; }
    [Column("distance_meters")] public int? DistanceMeters { get; set; }
    [Column("device_id")] public Guid? DeviceId { get; set; }
    [Column("ip_address")] public string? IpAddress { get; set; }
    [Column("self_service")] public bool? SelfService { get; set; }
    [Column("accuracy_meters")] public double? AccuracyMeters { get; set; }
    [Column("zone_kind")] public string? ZoneKind { get; set; }
    [Column("zone_name")] public string? ZoneName { get; set; }
    [Column("zone_latitude")] public double? ZoneLatitude { get; set; }
    [Column("zone_longitude")] public double? ZoneLongitude { get; set; }
    [Column("zone_radius_meters")] public int? ZoneRadiusMeters { get; set; }
}

/// <summary>Fila cruda de la hoja por persona y día.</summary>
internal sealed class SheetSqlRow
{
    [Column("employee_id")] public Guid EmployeeId { get; set; }
    [Column("employee_number")] public string EmployeeNumber { get; set; } = string.Empty;
    [Column("full_name")] public string FullName { get; set; } = string.Empty;
    [Column("department")] public string? Department { get; set; }
    [Column("local_date")] public DateOnly LocalDate { get; set; }
    [Column("check_in_utc")] public DateTimeOffset? CheckInUtc { get; set; }
    [Column("meal_start_utc")] public DateTimeOffset? MealStartUtc { get; set; }
    [Column("meal_end_utc")] public DateTimeOffset? MealEndUtc { get; set; }
    [Column("check_out_utc")] public DateTimeOffset? CheckOutUtc { get; set; }
    [Column("accepted")] public int Accepted { get; set; }
    [Column("rejected")] public int Rejected { get; set; }
    [Column("outside")] public int Outside { get; set; }
}

internal sealed class AccessEventRepository(AppDbContext db) : IAccessEventRepository
{
    /// <summary>
    /// UNION ALL de ambas tablas con el mismo esquema. Va parametrizado (FormattableString) y filtra por empresa de forma
    /// explícita además de la Row-Level Security. EF compone encima los filtros, el orden y la paginación.
    /// </summary>
    private IQueryable<MovementSqlRow> Movements(AccessMovementFilter filter)
    {
        var tenantId = db.CurrentTenantId;
        var from = filter.FromUtc.ToUniversalTime();
        var to = filter.ToUtc.ToUniversalTime();
        var query = db.Database.SqlQuery<MovementSqlRow>(
            $"""
            SELECT e.id, e.employee_id, e.kind, e.occurred_at_utc, FALSE AS rejected, e.source, e.within_geofence,
                   e.latitude, e.longitude, NULL::varchar AS reason, NULL::integer AS distance_meters, e.device_id,
                   e.ip_address, e.self_service, e.accuracy_meters,
                   e.zone_kind, e.zone_name, e.zone_latitude, e.zone_longitude, e.zone_radius_meters
            FROM access_events e
            WHERE e.tenant_id = {tenantId} AND e.occurred_at_utc >= {from} AND e.occurred_at_utc < {to}
            UNION ALL
            SELECT a.id, a.employee_id, a.kind, a.attempted_at_utc, TRUE, NULL::varchar, NULL::boolean,
                   a.latitude, a.longitude, a.reason, a.distance_meters, a.device_id,
                   a.ip_address, TRUE, a.accuracy_meters,
                   a.zone_kind, a.zone_name, a.zone_latitude, a.zone_longitude, a.zone_radius_meters
            FROM access_attempts a
            WHERE a.tenant_id = {tenantId} AND a.attempted_at_utc >= {from} AND a.attempted_at_utc < {to}
            """);

        if (filter.EmployeeIds is not null)
        {
            var ids = filter.EmployeeIds.ToList();
            query = query.Where(r => ids.Contains(r.EmployeeId));
        }

        if (filter.Kind is { } kind)
        {
            var text = kind.ToString();
            query = query.Where(r => r.Kind == text);
        }

        if (filter.Rejected is { } rejected)
        {
            query = query.Where(r => r.Rejected == rejected);
        }

        return query;
    }

    public async Task<PagedResult<AccessMovementRow>> ListMovementsAsync(AccessMovementFilter filter, int page, int pageSize, CancellationToken ct)
    {
        var query = Movements(filter);
        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(r => r.OccurredAtUtc)
            .ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(r => new AccessMovementRow(
                r.Id,
                r.EmployeeId,
                Enum.Parse<AccessKind>(r.Kind),
                r.OccurredAtUtc,
                r.Rejected,
                r.Source is { } source ? Enum.Parse<AccessSource>(source) : null,
                r.WithinGeofence,
                r.Latitude,
                r.Longitude,
                r.Reason is { } reason ? Enum.Parse<AccessRejection>(reason) : null,
                r.DistanceMeters,
                r.DeviceId,
                r.IpAddress,
                r.SelfService,
                r.AccuracyMeters,
                r.ZoneKind is { } zoneKind && r.ZoneName is { } zoneName && r.ZoneLatitude is { } zoneLat && r.ZoneLongitude is { } zoneLon && r.ZoneRadiusMeters is { } zoneRadius
                    ? new ZoneSnapshot(Enum.Parse<WorkZoneKind>(zoneKind), zoneName, zoneLat, zoneLon, zoneRadius)
                    : null))
            .ToList();

        return new PagedResult<AccessMovementRow>(items, total, page, pageSize);
    }

    public async Task<PagedResult<AccessSheetRow>> ListSheetAsync(
        AccessMovementFilter filter,
        string timeZoneId,
        bool onlyIssues,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var tenantId = db.CurrentTenantId;
        var from = filter.FromUtc.ToUniversalTime();
        var to = filter.ToUtc.ToUniversalTime();

        // Agrupa en la base por empleado y día local de la empresa; todo va parametrizado (incluida la zona horaria).
        IQueryable<SheetSqlRow> query = db.Database.SqlQuery<SheetSqlRow>(
            $"""
            SELECT g.employee_id, emp.employee_number, emp.full_name, emp.department, g.local_date,
                   g.check_in_utc, g.meal_start_utc, g.meal_end_utc, g.check_out_utc, g.accepted, g.rejected, g.outside
            FROM (
                SELECT m.employee_id,
                       (m.at AT TIME ZONE {timeZoneId})::date AS local_date,
                       MIN(m.at) FILTER (WHERE NOT m.rejected AND m.kind = 'CheckIn') AS check_in_utc,
                       MIN(m.at) FILTER (WHERE NOT m.rejected AND m.kind = 'MealStart') AS meal_start_utc,
                       MAX(m.at) FILTER (WHERE NOT m.rejected AND m.kind = 'MealEnd') AS meal_end_utc,
                       MAX(m.at) FILTER (WHERE NOT m.rejected AND m.kind = 'CheckOut') AS check_out_utc,
                       (COUNT(*) FILTER (WHERE NOT m.rejected))::int AS accepted,
                       (COUNT(*) FILTER (WHERE m.rejected))::int AS rejected,
                       (COUNT(*) FILTER (WHERE m.within_geofence = FALSE))::int AS outside
                FROM (
                    SELECT e.employee_id, e.kind, e.occurred_at_utc AS at, FALSE AS rejected, e.within_geofence
                    FROM access_events e
                    WHERE e.tenant_id = {tenantId} AND e.occurred_at_utc >= {from} AND e.occurred_at_utc < {to}
                    UNION ALL
                    SELECT a.employee_id, a.kind, a.attempted_at_utc, TRUE, NULL::boolean
                    FROM access_attempts a
                    WHERE a.tenant_id = {tenantId} AND a.attempted_at_utc >= {from} AND a.attempted_at_utc < {to}
                ) m
                GROUP BY m.employee_id, local_date
            ) g
            JOIN employees emp ON emp.id = g.employee_id AND emp.tenant_id = {tenantId}
            """);

        if (filter.EmployeeIds is not null)
        {
            var ids = filter.EmployeeIds.ToList();
            query = query.Where(r => ids.Contains(r.EmployeeId));
        }

        if (onlyIssues)
        {
            query = query.Where(r => r.Rejected > 0 || r.Outside > 0);
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(r => r.LocalDate)
            .ThenBy(r => r.FullName)
            .ThenBy(r => r.EmployeeId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows
            .Select(r => new AccessSheetRow(
                r.EmployeeId, r.EmployeeNumber, r.FullName, r.Department, r.LocalDate,
                r.CheckInUtc, r.MealStartUtc, r.MealEndUtc, r.CheckOutUtc, r.Accepted, r.Rejected, r.Outside))
            .ToList();
        return new PagedResult<AccessSheetRow>(items, total, page, pageSize);
    }

    public async Task<AccessMovementCounts> CountMovementsAsync(AccessMovementFilter filter, CancellationToken ct)
    {
        var web = nameof(AccessSource.Web);
        var mobile = nameof(AccessSource.Mobile);
        var import = nameof(AccessSource.Import);

        // Agrupa por aceptado/rechazado: como máximo dos filas, en una sola consulta.
        var groups = await Movements(filter)
            .GroupBy(r => r.Rejected)
            .Select(g => new
            {
                Rejected = g.Key,
                Count = g.Count(),
                Outside = g.Count(r => r.WithinGeofence == false),
                Web = g.Count(r => r.Source == web),
                Mobile = g.Count(r => r.Source == mobile),
                Imported = g.Count(r => r.Source == import),
            })
            .ToListAsync(ct);

        var accepted = groups.FirstOrDefault(g => !g.Rejected);
        var rejected = groups.FirstOrDefault(g => g.Rejected);
        return new AccessMovementCounts(
            accepted?.Count ?? 0,
            rejected?.Count ?? 0,
            accepted?.Outside ?? 0,
            accepted?.Web ?? 0,
            accepted?.Mobile ?? 0,
            accepted?.Imported ?? 0);
    }

    public async Task<AccessKind?> LastKindAsync(Guid employeeId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct)
    {
        var last = await db.AccessEvents.AsNoTracking()
            .Where(e => e.EmployeeId == employeeId && e.OccurredAtUtc >= startUtc && e.OccurredAtUtc < endUtc)
            .OrderByDescending(e => e.OccurredAtUtc)
            .Select(e => (AccessKind?)e.Kind)
            .FirstOrDefaultAsync(ct);
        return last;
    }

    public async Task<IReadOnlyList<AccessEvent>> ListAsync(Guid employeeId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        await db.AccessEvents.AsNoTracking()
            .Where(e => e.EmployeeId == employeeId && e.OccurredAtUtc >= startUtc && e.OccurredAtUtc < endUtc)
            .OrderBy(e => e.OccurredAtUtc)
            .ToListAsync(ct);

    public void Add(AccessEvent accessEvent) => db.AccessEvents.Add(accessEvent);
}

internal sealed class AttendanceRepository(AppDbContext db) : IAttendanceRepository
{
    public Task<AttendancePolicy?> GetPolicyAsync(Guid policyId, CancellationToken ct) =>
        db.Policies.Include(p => p.Days).FirstOrDefaultAsync(p => p.Id == policyId, ct);

    public async Task<IReadOnlyList<AttendancePolicy>> ListPoliciesAsync(CancellationToken ct) =>
        await db.Policies.AsNoTracking().Include(p => p.Days).OrderBy(p => p.Name).ToListAsync(ct);

    public void AddPolicy(AttendancePolicy policy) => db.Policies.Add(policy);

    public Task<bool> IsHolidayAsync(DateOnly date, CancellationToken ct) =>
        db.Holidays.AnyAsync(h => h.Date == date && h.IsActive, ct);

    public Task<Holiday?> GetHolidayAsync(Guid id, CancellationToken ct) =>
        db.Holidays.FirstOrDefaultAsync(h => h.Id == id, ct);

    public async Task<IReadOnlyList<Holiday>> ListHolidaysAsync(int year, CancellationToken ct)
    {
        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, 12, 31);
        return await db.Holidays.AsNoTracking()
            .Where(h => h.Date >= from && h.Date <= to)
            .OrderBy(h => h.Date)
            .ToListAsync(ct);
    }

    public Task<bool> HolidayExistsAsync(DateOnly date, CancellationToken ct) =>
        db.Holidays.AnyAsync(h => h.Date == date, ct);

    public void AddHoliday(Holiday holiday) => db.Holidays.Add(holiday);

    public Task<AttendanceDay?> GetDayAsync(Guid employeeId, DateOnly date, CancellationToken ct) =>
        db.AttendanceDays.FirstOrDefaultAsync(d => d.EmployeeId == employeeId && d.Date == date, ct);

    public async Task<IReadOnlyList<AttendanceDay>> ListDaysAsync(
        Guid? employeeId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct,
        IReadOnlySet<Guid>? onlyEmployees = null)
    {
        var query = db.AttendanceDays.AsNoTracking().Where(d => d.Date >= from && d.Date <= to);
        if (employeeId is { } id)
        {
            query = query.Where(d => d.EmployeeId == id);
        }
        else if (onlyEmployees is not null)
        {
            var ids = onlyEmployees.ToList();
            query = query.Where(d => ids.Contains(d.EmployeeId));
        }

        return await query.OrderBy(d => d.Date).ThenBy(d => d.EmployeeId).ToListAsync(ct);
    }

    public void AddDay(AttendanceDay day) => db.AttendanceDays.Add(day);
}
