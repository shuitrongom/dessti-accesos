using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Application.Attendance;

public enum AnalyticsGroupBy
{
    Employee,
    Department,
    Supervisor,
}

/// <summary>
/// Indicadores de un grupo (un empleado, un departamento o el equipo de un supervisor) en el periodo.
/// Los porcentajes se calculan sobre los días laborales (puntual + retardo + falta), como en el sistema anterior.
/// </summary>
/// <param name="EntryWithAbsence">Llegó, pero después del umbral de falta ("entrada con falta").</param>
/// <param name="NoRecord">No registró entrada en un día laboral ("sin registro").</param>
/// <param name="EarlyLeave">Días que salió antes de su hora ("salida temprana").</param>
/// <param name="MissingCheckOut">Días sin registrar salida.</param>
public sealed record AnalyticsRowDto(
    string Key,
    string Label,
    int People,
    int Workdays,
    int OnTime,
    int Late,
    int EntryWithAbsence,
    int NoRecord,
    int EarlyLeave,
    int MissingCheckOut,
    int LateMinutes,
    int WorkedMinutes,
    int RejectedAttempts)
{
    public double Rate(int count) => Workdays == 0 ? 0 : (double)count / Workdays;

    /// <summary>Puntualidad: días a tiempo sobre días laborales.</summary>
    public double Punctuality => Rate(OnTime);

    /// <summary>Asistencia: días que se presentó (a tiempo o con retardo) sobre días laborales.</summary>
    public double Attendance => Rate(OnTime + Late);
}

public sealed record AnalyticsTrendDto(DateOnly Date, int OnTime, int Late, int Absent);

public sealed record AttendanceAnalyticsDto(
    DateOnly From,
    DateOnly To,
    AnalyticsGroupBy GroupBy,
    IReadOnlyList<AnalyticsRowDto> Rows,
    AnalyticsRowDto General,
    IReadOnlyList<AnalyticsTrendDto> Trend);

/// <summary>Indicadores de asistencia por empleado, departamento o equipo, con fila general y tendencia diaria.</summary>
public sealed class AttendanceAnalyticsHandler(AttendanceReportHandler report, IEmployeeRepository employees)
{
    public async Task<Result<AttendanceAnalyticsDto>> HandleAsync(DateOnly from, DateOnly to, AnalyticsGroupBy groupBy, CancellationToken ct)
    {
        var resolved = await report.HandleAsync(null, from, to, ct);
        if (resolved.IsFailure)
        {
            return resolved.Error!;
        }

        var days = resolved.Value.Days;
        var people = (await employees.GetManyAsync(days.Select(d => d.EmployeeId).ToHashSet(), ct)).ToDictionary(e => e.Id);

        // Nombres de supervisores para agrupar por equipo.
        var managerIds = people.Values.Select(p => p.ManagerId).OfType<Guid>().Where(id => !people.ContainsKey(id)).ToHashSet();
        var managers = (await employees.GetManyAsync(managerIds, ct)).ToDictionary(e => e.Id, e => e.FullName);
        foreach (var p in people.Values)
        {
            managers.TryAdd(p.Id, p.FullName);
        }

        (string Key, string Label) GroupOf(Guid employeeId)
        {
            var person = people.GetValueOrDefault(employeeId);
            return groupBy switch
            {
                AnalyticsGroupBy.Department => person?.Department is { Length: > 0 } dept ? (dept.ToUpperInvariant(), dept) : ("-", "Sin departamento"),
                AnalyticsGroupBy.Supervisor => person?.ManagerId is { } m ? (m.ToString(), $"Equipo de {managers.GetValueOrDefault(m, "supervisor")}") : ("-", "Sin supervisor"),
                _ => (employeeId.ToString(), person?.FullName ?? "Empleado"),
            };
        }

        var rows = days
            .GroupBy(d => GroupOf(d.EmployeeId))
            .Select(g => Aggregate(g.Key.Key, g.Key.Label, g.ToList()))
            .OrderByDescending(r => r.Workdays > 0)
            .ThenBy(r => r.Label, StringComparer.CurrentCulture)
            .ToList();

        var trend = days
            .GroupBy(d => d.Date)
            .OrderBy(g => g.Key)
            .Select(g => new AnalyticsTrendDto(
                g.Key,
                g.Count(d => d.Status == AttendanceStatus.OnTime),
                g.Count(d => d.Status == AttendanceStatus.Late),
                g.Count(d => d.Status == AttendanceStatus.Absent)))
            .ToList();

        return new AttendanceAnalyticsDto(from, to, groupBy, rows, Aggregate("general", "General", days), trend);
    }

    private static AnalyticsRowDto Aggregate(string key, string label, IReadOnlyCollection<AttendanceDayDto> days)
    {
        var workdays = days.Where(d => d.Status is AttendanceStatus.OnTime or AttendanceStatus.Late or AttendanceStatus.Absent).ToList();
        return new AnalyticsRowDto(
            key,
            label,
            days.Select(d => d.EmployeeId).Distinct().Count(),
            workdays.Count,
            workdays.Count(d => d.Status == AttendanceStatus.OnTime),
            workdays.Count(d => d.Status == AttendanceStatus.Late),
            workdays.Count(d => d.Status == AttendanceStatus.Absent && d.FirstCheckInUtc is not null),
            workdays.Count(d => d.Status == AttendanceStatus.Absent && d.FirstCheckInUtc is null),
            workdays.Count(d => d.EarlyLeaveMinutes > 0),
            workdays.Count(d => d.MissingCheckOut),
            workdays.Sum(d => d.LateMinutes),
            days.Sum(d => d.WorkedMinutes),
            days.Sum(d => d.RejectedAttempts));
    }
}
