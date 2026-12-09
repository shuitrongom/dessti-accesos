using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Access;

public sealed record AccessEventDto(Guid Id, AccessKind Kind, DateTimeOffset OccurredAtUtc, bool? WithinGeofence);

/// <summary>Horario programado del día para el empleado; null cuando no tiene política asignada.</summary>
/// <param name="Overnight">Turno nocturno: la salida es al día siguiente.</param>
/// <param name="FromRoster">El horario viene del rol de turnos de esa fecha.</param>
public sealed record ScheduleDto(
    bool IsWorkday,
    TimeOnly Start,
    TimeOnly End,
    int LateToleranceMinutes,
    int MealMinutes,
    bool Overnight = false,
    bool FromRoster = false);

/// <summary>Zona donde debe registrar hoy (su sede u, en home office, su domicilio), para validar la ubicación antes de registrar.</summary>
public sealed record SiteDto(
    string Name,
    double Latitude,
    double Longitude,
    int RadiusMeters,
    bool RequireInside,
    Domain.Employees.WorkZoneKind Kind = Domain.Employees.WorkZoneKind.Office,
    string? Address = null);

/// <summary>Estado del día laboral local de un empleado y qué registros puede hacer a continuación.</summary>
/// <param name="WorkMode">Modalidad de hoy: Office, Home o Anywhere.</param>
public sealed record TodayAccessDto(
    DateOnly Date,
    IReadOnlyList<AccessEventDto> Events,
    IReadOnlyList<AccessKind> AllowedNext,
    bool IsHoliday,
    ScheduleDto? Schedule,
    SiteDto? Site,
    Domain.Employees.WorkMode WorkMode = Domain.Employees.WorkMode.Office);

public sealed class TodayAccessHandler(
    ITenantRepository tenants,
    IEmployeeRepository employees,
    IAttendanceRepository attendance,
    IWorkSiteRepository workSites,
    IAccessEventRepository accessEvents,
    ICurrentUser currentUser,
    Employees.TeamScope scope,
    Attendance.ScheduleResolver schedules,
    TimeProvider clock)
{
    public async Task<Result<TodayAccessDto>> HandleAsync(Guid? employeeId, CancellationToken ct)
    {
        var target = employeeId ?? currentUser.EmployeeId;
        if (target is null)
        {
            return new Error("access.employee_required", "Indica el empleado: tu usuario no está asociado a uno.");
        }

        if (!await scope.CanSeeAsync(target.Value, ct))
        {
            return Error.Forbidden("access.not_allowed", "No puedes consultar accesos de ese empleado.");
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var employee = await employees.GetAsync(target.Value, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var date = await schedules.WorkDateOfAsync(employee, clock.GetUtcNow(), tz, ct);
        var (startUtc, endUtc) = await schedules.BoundsAsync(employee, date, tz, ct);

        var events = await accessEvents.ListAsync(target.Value, startUtc, endUtc, ct);
        var last = events.Count > 0 ? events[^1].Kind : (AccessKind?)null;

        var allowed = Enum.GetValues<AccessKind>()
            .Where(kind => AccessSequence.Validate(last, kind).IsSuccess)
            .ToList();

        ScheduleDto? schedule = null;
        var day = await schedules.ForAsync(employee, date, ct);
        if (day.Day is { } policyDay)
        {
            schedule = new ScheduleDto(policyDay.IsWorkday, policyDay.Start, policyDay.End, policyDay.LateToleranceMinutes, policyDay.MealMinutes, policyDay.IsOvernight, day.FromRoster);
        }

        var workSite = employee.WorkSiteId is { } siteId ? await workSites.GetAsync(siteId, ct) : null;
        var zone = Domain.Employees.WorkZone.Resolve(employee, workSite, date.DayOfWeek);
        var site = zone is null
            ? null
            : new SiteDto(zone.Name, zone.Latitude, zone.Longitude, zone.RadiusMeters, zone.Strict, zone.Kind, zone.Address);

        var isHoliday = await attendance.IsHolidayAsync(date, ct);

        return new TodayAccessDto(
            date,
            events.Select(e => new AccessEventDto(e.Id, e.Kind, e.OccurredAtUtc, e.WithinGeofence)).ToList(),
            allowed,
            isHoliday,
            schedule,
            site,
            employee.WorkWeek.For(date.DayOfWeek));
    }
}
