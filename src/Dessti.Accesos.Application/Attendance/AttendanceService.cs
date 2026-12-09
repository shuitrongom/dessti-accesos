using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Application.Attendance;

/// <summary>Recalcula y guarda el resultado de asistencia de un empleado para un día laboral.</summary>
public sealed class AttendanceService(
    IEmployeeRepository employees,
    ITenantRepository tenants,
    IAccessEventRepository accessEvents,
    IAttendanceRepository attendance,
    IIncidenceRepository incidences,
    ScheduleResolver schedules,
    TimeProvider clock)
{
    /// <param name="pending">Acceso aún no guardado que debe considerarse en el cálculo.</param>
    public async Task<Result<AttendanceDay>> RecalculateAsync(
        Guid tenantId,
        Guid employeeId,
        DateOnly date,
        CancellationToken ct,
        AccessEvent? pending = null)
    {
        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        var tenant = await tenants.GetAsync(tenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var (startUtc, endUtc) = await schedules.BoundsAsync(employee, date, tz, ct);

        var events = await accessEvents.ListAsync(employeeId, startUtc, endUtc, ct);
        var punches = events.Select(e => new AccessPunch(e.Kind, e.OccurredAtUtc)).ToList();
        if (pending is not null && events.All(e => e.Id != pending.Id))
        {
            punches.Add(new AccessPunch(pending.Kind, pending.OccurredAtUtc));
        }

        var schedule = await schedules.ForAsync(employee, date, ct);
        var isHoliday = await attendance.IsHolidayAsync(date, ct);
        var now = clock.GetUtcNow();
        var dayClosed = await IsDayClosedAsync(employee, date, schedule.Day, now, tz, ct);

        // Incidencia aprobada que justifica el día (permiso, vacaciones, incapacidad o justificante).
        var justification = (await incidences.ListApprovedAsync(new HashSet<Guid> { employeeId }, date, date, ct))
            .Where(i => i.Type.JustifiesDay() && i.Covers(date))
            .Select(i => (IncidenceType?)i.Type)
            .FirstOrDefault();

        var result = AttendanceCalculator.Calculate(date, tz, schedule.Day, isHoliday, punches, dayClosed, justification);

        var existing = await attendance.GetDayAsync(employeeId, date, ct);
        if (existing is null)
        {
            existing = AttendanceDay.From(tenantId, employeeId, date, result, now);
            attendance.AddDay(existing);
        }
        else
        {
            existing.Apply(result, now);
        }

        return existing;
    }

    /// <summary>El día se considera cerrado cuando ya pasó su día laboral, o cuando ya terminó el horario programado.</summary>
    private async Task<bool> IsDayClosedAsync(
        Domain.Employees.Employee employee,
        DateOnly date,
        PolicyDay? policyDay,
        DateTimeOffset nowUtc,
        TimeZoneInfo tz,
        CancellationToken ct)
    {
        var today = await schedules.WorkDateOfAsync(employee, nowUtc, tz, ct);
        if (date < today)
        {
            return true;
        }

        if (date > today)
        {
            return false;
        }

        var localNow = TimeZoneInfo.ConvertTime(nowUtc, tz).DateTime;
        return policyDay is { IsWorkday: true } && localNow >= policyDay.ScheduledEnd(date);
    }
}
