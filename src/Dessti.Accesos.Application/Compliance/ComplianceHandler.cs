using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Compliance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Compliance;

public sealed record ComplianceDayDto(DateOnly Date, int WorkedMinutes, int ScheduledMinutes, bool IsWorkday, bool IsHoliday, int ExtraMinutes, AttendanceStatus? Status);

public sealed record ComplianceRowDto(
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    string? Department,
    bool IsMinor,
    WeekCompliance Week,
    IReadOnlyList<ComplianceDayDto> Days);

public sealed record ComplianceSummaryDto(
    int People,
    int WithViolations,
    int WithWarnings,
    int DoubleMinutes,
    int TripleMinutes,
    int UnauthorizedMinutes,
    int RestDayMinutes);

/// <param name="LegalWeeklyHours">Jornada ordinaria máxima del año de la semana.</param>
/// <param name="OvertimeCapHours">Tope semanal de horas extra dobles del año.</param>
public sealed record WeeklyComplianceDto(
    DateOnly WeekStart,
    DateOnly WeekEnd,
    int LegalWeeklyHours,
    int OvertimeCapHours,
    ComplianceSummaryDto Summary,
    IReadOnlyList<ComplianceRowDto> Rows);

/// <summary>
/// Cumplimiento de la jornada (LFT, reforma de 2026): por persona y semana, el tiempo ordinario, las horas extra dobles
/// y triples, el trabajo en descanso o festivo y los hallazgos (rebasar 12 h diarias, 4 h extra por día, 4 días con extra,
/// el tope semanal, la jornada legal, menores con tiempo extra o semanas sin descanso).
/// </summary>
public sealed class ComplianceHandler(
    IEmployeeRepository employees,
    IAttendanceRepository attendance,
    IIncidenceRepository incidences,
    ITenantRepository tenants,
    ScheduleResolver schedules,
    ICurrentUser currentUser,
    TeamScope scope,
    TimeProvider clock)
{
    public const int MaxPeople = 2000;

    public async Task<Result<WeeklyComplianceDto>> WeekAsync(DateOnly anyDate, Guid? employeeId, CancellationToken ct)
    {
        var people = await PeopleAsync(employeeId, ct);
        if (people.IsFailure)
        {
            return people.Error!;
        }

        var weekStart = LaborLaw.WeekStart(anyDate);
        var rows = await EvaluateAsync(people.Value, weekStart, ct);
        var year = weekStart.AddDays(3).Year;

        return new WeeklyComplianceDto(
            weekStart,
            weekStart.AddDays(6),
            LaborLaw.MaxWeeklyHours(year),
            LaborLaw.MaxWeeklyOvertimeHours(year),
            new ComplianceSummaryDto(
                rows.Count,
                rows.Count(r => r.Week.Level == ComplianceLevel.Violation),
                rows.Count(r => r.Week.Level == ComplianceLevel.Warning),
                rows.Sum(r => r.Week.DoubleMinutes),
                rows.Sum(r => r.Week.TripleMinutes),
                rows.Sum(r => r.Week.UnauthorizedOvertimeMinutes),
                rows.Sum(r => r.Week.RestDayMinutes)),
            rows
                .OrderByDescending(r => r.Week.Level)
                .ThenByDescending(r => r.Week.OvertimeMinutes)
                .ThenBy(r => r.EmployeeName, StringComparer.CurrentCulture)
                .ToList());
    }

    /// <summary>Evalúa a las personas indicadas en la semana que inicia en <paramref name="weekStart"/> (lunes).</summary>
    public async Task<IReadOnlyList<ComplianceRowDto>> EvaluateAsync(IReadOnlyList<Employee> people, DateOnly weekStart, CancellationToken ct)
    {
        var weekEnd = weekStart.AddDays(6);
        var ids = people.Select(p => p.Id).ToHashSet();
        var days = (await attendance.ListDaysAsync(null, weekStart, weekEnd, ct, ids))
            .ToDictionary(d => (d.EmployeeId, d.Date));
        var authorizations = (await incidences.ListApprovedAsync(ids, weekStart, weekEnd, ct))
            .Where(i => i.Type == IncidenceType.OvertimeAuthorization)
            .ToList();

        var holidays = new HashSet<DateOnly>();
        for (var date = weekStart; date <= weekEnd; date = date.AddDays(1))
        {
            if (await attendance.IsHolidayAsync(date, ct))
            {
                holidays.Add(date);
            }
        }

        var rows = new List<ComplianceRowDto>(people.Count);
        foreach (var person in people)
        {
            var inputs = new List<ComplianceDayInput>(7);
            var detail = new List<ComplianceDayDto>(7);
            for (var date = weekStart; date <= weekEnd; date = date.AddDays(1))
            {
                if (date < person.HiredOn || (person.TerminatedOn is { } end && date > end))
                {
                    continue;
                }

                var schedule = await schedules.ForAsync(person, date, ct);
                var isHoliday = holidays.Contains(date);
                var isWorkday = schedule.Day is { IsWorkday: true } && !isHoliday;
                var scheduled = isWorkday ? schedule.Day!.ScheduledMinutes : 0;
                var day = days.GetValueOrDefault((person.Id, date));
                var worked = day?.WorkedMinutes ?? 0;
                var authorized = authorizations
                    .Where(a => a.EmployeeId == person.Id && a.Covers(date))
                    .Sum(a => a.Minutes ?? 0);

                inputs.Add(new ComplianceDayInput(date, worked, scheduled, isWorkday, authorized, await schedules.OvertimeRulesAsync(schedule, ct)));
                detail.Add(new ComplianceDayDto(date, worked, scheduled, isWorkday, isHoliday, isWorkday ? Math.Max(0, worked - scheduled) : 0, day?.Status));
            }

            var isMinor = person.IsMinorOn(weekStart);
            rows.Add(new ComplianceRowDto(
                person.Id,
                person.EmployeeNumber,
                person.FullName,
                person.Department,
                isMinor,
                OvertimeCalculator.Evaluate(weekStart, inputs, isMinor),
                detail));
        }

        return rows;
    }

    /// <summary>Personas del alcance (o una sola), activas o con fecha de baja reciente.</summary>
    public async Task<Result<IReadOnlyList<Employee>>> PeopleAsync(Guid? employeeId, CancellationToken ct)
    {
        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        if (employeeId is { } requested)
        {
            if (visible is not null && !visible.Contains(requested))
            {
                return Error.Forbidden("compliance.not_allowed", "No tienes acceso a ese empleado.");
            }

            var single = await employees.GetAsync(requested, ct);
            return single is null
                ? Error.NotFound("employee.not_found", "El empleado no existe.")
                : Result<IReadOnlyList<Employee>>.Success([single]);
        }

        if (visible is not null && !scope.IsSupervisorOnly)
        {
            // Empleado: solo él mismo.
            if (currentUser.EmployeeId is not { } me || await employees.GetAsync(me, ct) is not { } self)
            {
                return Error.Forbidden("compliance.not_allowed", "Tu usuario no está asociado a un empleado.");
            }

            return Result<IReadOnlyList<Employee>>.Success([self]);
        }

        var list = await employees.ListAsync(null, null, 1, MaxPeople, ct, visible);
        var today = await TodayAsync(ct);
        return Result<IReadOnlyList<Employee>>.Success(
            list.Items.Where(e => e.IsActive || (e.TerminatedOn is { } end && end >= today.AddDays(-60))).ToList());
    }

    private async Task<DateOnly> TodayAsync(CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant?.TimeZoneId ?? "America/Mexico_City");
        return LocalDay.Of(clock.GetUtcNow(), tz);
    }
}
