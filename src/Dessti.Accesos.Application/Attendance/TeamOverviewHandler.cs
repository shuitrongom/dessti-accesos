using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Attendance;

/// <summary>Punto de la gráfica de tendencia: cuántos fueron puntuales, retardos y faltas ese día.</summary>
public sealed record DailyAttendancePoint(DateOnly Date, int OnTime, int Late, int Absent);

public enum TeamAlertKind
{
    /// <summary>Lleva demasiadas horas en turno sin registrar salida.</summary>
    LongShift,

    /// <summary>No cerró la jornada de un día anterior.</summary>
    MissedCheckOut,

    /// <summary>Tiene registros pero sin política asignada: su asistencia no se calcula.</summary>
    NoSchedule,
}

public sealed record TeamAlertDto(Guid EmployeeId, string EmployeeName, TeamAlertKind Kind, string Detail);

/// <summary>
/// Resumen del equipo para el inicio del administrador y del supervisor: hoy en vivo, el mes, la tendencia de
/// 14 días y las alertas que requieren atención. Todo se calcula en el servidor con el alcance del usuario.
/// </summary>
public sealed record TeamOverviewDto(
    DateOnly Today,
    DateOnly MonthStart,
    int ActiveEmployees,
    int PresentToday,
    int InShiftNow,
    int RejectedToday,
    int OutsideZoneToday,
    int PendingIncidences,
    AttendanceSummaryDto Month,
    IReadOnlyList<DailyAttendancePoint> Daily,
    IReadOnlyList<TeamAlertDto> Alerts,
    string TimeZoneId);

public sealed class TeamOverviewHandler(
    IAttendanceRepository attendance,
    IAccessEventRepository accessEvents,
    IEmployeeRepository employees,
    ITenantRepository tenants,
    ICurrentUser currentUser,
    Employees.TeamScope scope,
    Incidences.IncidenceHandlers incidenceHandlers,
    TimeProvider clock)
{
    public const int TrendDays = 14;
    private const int AlertsLimit = 8;
    private const double LongShiftHours = 10;

    public async Task<Result<TeamOverviewDto>> HandleAsync(CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var now = clock.GetUtcNow();
        var today = LocalDay.Of(now, tz);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var trendStart = today.AddDays(-(TrendDays - 1));

        // Una sola lectura cubre el mes y los últimos 14 días (aunque crucen de mes).
        var from = trendStart < monthStart ? trendStart : monthStart;
        var days = await attendance.ListDaysAsync(null, from, today, ct, visible);
        var month = days.Where(d => d.Date >= monthStart).ToList();
        var todayRows = days.Where(d => d.Date == today).ToList();

        var active = visible?.Count ?? await employees.CountActiveAsync(ct);
        var inShift = todayRows.Where(d => d.FirstCheckInUtc is not null && d.LastCheckOutUtc is null).ToList();

        // Rechazados y fuera de zona del día: conteos en la base, con el mismo alcance.
        var (todayFrom, _) = LocalDay.BoundsUtc(today, tz);
        var (_, todayTo) = LocalDay.BoundsUtc(today, tz);
        var counts = await accessEvents.CountMovementsAsync(new AccessMovementFilter(todayFrom, todayTo, visible, null, null), ct);

        var daily = Enumerable.Range(0, TrendDays)
            .Select(i => trendStart.AddDays(i))
            .Select(date => new DailyAttendancePoint(
                date,
                days.Count(d => d.Date == date && d.Status == AttendanceStatus.OnTime),
                days.Count(d => d.Date == date && d.Status == AttendanceStatus.Late),
                days.Count(d => d.Date == date && d.Status == AttendanceStatus.Absent)))
            .ToList();

        var alerts = await BuildAlertsAsync(todayRows, days, today, now, ct);

        return new TeamOverviewDto(
            today,
            monthStart,
            active,
            todayRows.Count(d => d.FirstCheckInUtc is not null),
            inShift.Count,
            counts.Rejected,
            counts.OutsideGeofence,
            scope.IsAdmin || scope.IsSupervisorOnly ? await incidenceHandlers.PendingToReviewAsync(ct) : 0,
            Summarize(month),
            daily,
            alerts,
            tz.Id);
    }

    private async Task<IReadOnlyList<TeamAlertDto>> BuildAlertsAsync(
        IReadOnlyList<AttendanceDay> todayRows,
        IReadOnlyList<AttendanceDay> days,
        DateOnly today,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var candidates = new List<(AttendanceDay Day, TeamAlertKind Kind, string Detail)>();

        foreach (var d in todayRows.Where(d => d.FirstCheckInUtc is { } start && d.LastCheckOutUtc is null && (now - start).TotalHours >= LongShiftHours))
        {
            candidates.Add((d, TeamAlertKind.LongShift, $"Lleva {(int)(now - d.FirstCheckInUtc!.Value).TotalHours} h en turno sin registrar salida."));
        }

        // Jornadas de días anteriores sin cierre (los últimos 7 días), una alerta por persona.
        foreach (var d in days.Where(d => d.Date < today && d.Date >= today.AddDays(-7) && d.MissingCheckOut)
                     .GroupBy(d => d.EmployeeId).Select(g => g.OrderByDescending(x => x.Date).First()))
        {
            candidates.Add((d, TeamAlertKind.MissedCheckOut, $"No registró salida el {d.Date:dd/MM}."));
        }

        foreach (var d in todayRows.Where(d => d.Status == AttendanceStatus.NoSchedule))
        {
            candidates.Add((d, TeamAlertKind.NoSchedule, "Registra sin horario asignado: no se calcula su puntualidad."));
        }

        var picked = candidates.Take(AlertsLimit).ToList();
        if (picked.Count == 0)
        {
            return [];
        }

        var people = (await employees.GetManyAsync(picked.Select(c => c.Day.EmployeeId).ToHashSet(), ct)).ToDictionary(e => e.Id);
        return picked
            .Select(c => new TeamAlertDto(c.Day.EmployeeId, people.TryGetValue(c.Day.EmployeeId, out var p) ? p.FullName : "Empleado", c.Kind, c.Detail))
            .ToList();
    }

    private static AttendanceSummaryDto Summarize(IReadOnlyList<AttendanceDay> days) => new(
        days.Count(d => d.Status == AttendanceStatus.OnTime),
        days.Count(d => d.Status == AttendanceStatus.Late),
        days.Count(d => d.Status == AttendanceStatus.Absent),
        days.Count(d => d.Status == AttendanceStatus.Holiday),
        days.Count(d => d.Status == AttendanceStatus.RestDay),
        days.Count(d => d.Status == AttendanceStatus.Pending),
        days.Sum(d => d.WorkedMinutes),
        days.Count(d => d.Status == AttendanceStatus.NoSchedule),
        days.Count(d => d.Status == AttendanceStatus.Justified));
}
