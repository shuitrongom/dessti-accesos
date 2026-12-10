using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Attendance;

/// <summary>Horario efectivo de un empleado en un día laboral.</summary>
/// <param name="Day">Horario del día; null si no tiene política (sin horario).</param>
/// <param name="FromRoster">Viene del rol de turnos (tiene prioridad sobre la política del empleado).</param>
public sealed record DaySchedule(DateOnly Date, PolicyDay? Day, Guid? PolicyId, bool FromRoster)
{
    public bool IsOvernight => Day is { IsOvernight: true };
}

/// <summary>
/// Punto único que decide el horario de cada día y los límites del "día laboral":
///   • Rol de turnos de la fecha (otra política o descanso) y, si no hay, la política del empleado.
///   • El día laboral D va de las 00:00 de D a las 00:00 de D+1; si D es turno nocturno se extiende hasta las 12:00
///     de D+1, y entonces D+1 empieza a esa hora. Así los días nunca se traslapan ni dejan huecos.
/// Cachea políticas y turnos durante la petición.
/// </summary>
public sealed class ScheduleResolver(IAttendanceRepository attendance, IShiftRepository shifts)
{
    private readonly Dictionary<Guid, AttendancePolicy?> _policies = [];
    private readonly Dictionary<(Guid, DateOnly), DaySchedule> _days = [];
    private readonly Dictionary<Guid, IReadOnlyList<ShiftRule>> _rules = [];

    public async Task<DaySchedule> ForAsync(Employee employee, DateOnly date, CancellationToken ct)
    {
        if (_days.TryGetValue((employee.Id, date), out var cached))
        {
            return cached;
        }

        DaySchedule schedule;
        var assignment = await shifts.GetAsync(employee.Id, date, ct);
        if (assignment is not null)
        {
            schedule = await FromRosterAsync(date, assignment.PolicyId, ct);
        }
        else if (ShiftRule.Winner(await RulesAsync(employee.Id, ct), date) is { } rule)
        {
            // Asignación permanente (sin fecha de fin) vigente ese día.
            schedule = await FromRosterAsync(date, rule.PolicyId, ct);
        }
        else
        {
            var day = employee.PolicyId is { } policyId ? (await PolicyAsync(policyId, ct))?.DayFor(date.DayOfWeek) : null;
            schedule = new DaySchedule(date, day, employee.PolicyId, false);
        }

        _days[(employee.Id, date)] = schedule;
        return schedule;
    }

    /// <summary>Reglas de tiempo extra de la política que rige el día (las de siempre si no hay política).</summary>
    public async Task<OvertimeRules> OvertimeRulesAsync(DaySchedule schedule, CancellationToken ct) =>
        schedule.PolicyId is { } policyId && await PolicyAsync(policyId, ct) is { } policy ? policy.Overtime : OvertimeRules.Default;

    /// <summary>Inicio y fin (exclusivo) del día laboral, en UTC.</summary>
    public async Task<(DateTimeOffset StartUtc, DateTimeOffset EndUtc)> BoundsAsync(Employee employee, DateOnly date, TimeZoneInfo tz, CancellationToken ct)
    {
        var previous = await ForAsync(employee, date.AddDays(-1), ct);
        var current = await ForAsync(employee, date, ct);
        var start = previous.IsOvernight ? date.ToDateTime(AttendancePolicy.OvernightCutoff) : date.ToDateTime(TimeOnly.MinValue);
        var end = current.IsOvernight ? date.AddDays(1).ToDateTime(AttendancePolicy.OvernightCutoff) : date.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return (LocalDay.ToUtc(start, tz), LocalDay.ToUtc(end, tz));
    }

    /// <summary>Día laboral al que pertenece un instante: antes del mediodía, si ayer fue turno nocturno, cuenta para ayer.</summary>
    public async Task<DateOnly> WorkDateOfAsync(Employee employee, DateTimeOffset utc, TimeZoneInfo tz, CancellationToken ct)
    {
        var local = TimeZoneInfo.ConvertTime(utc, tz).DateTime;
        var calendar = DateOnly.FromDateTime(local);
        if (TimeOnly.FromDateTime(local) < AttendancePolicy.OvernightCutoff && (await ForAsync(employee, calendar.AddDays(-1), ct)).IsOvernight)
        {
            return calendar.AddDays(-1);
        }

        return calendar;
    }

    /// <summary>Olvida lo cacheado (después de cambiar el rol de turnos o una política en la misma petición).</summary>
    public void Invalidate()
    {
        _days.Clear();
        _policies.Clear();
        _rules.Clear();
    }

    /// <summary>Horario de un día que viene del rol de turnos: una política o un descanso (política nula).</summary>
    private async Task<DaySchedule> FromRosterAsync(DateOnly date, Guid? policyId, CancellationToken ct)
    {
        var day = policyId is { } assigned
            ? (await PolicyAsync(assigned, ct))?.DayFor(date.DayOfWeek)
            : new PolicyDay(date.DayOfWeek, false, TimeOnly.MinValue, TimeOnly.MinValue, 0, 0);
        return new DaySchedule(date, day, policyId, true);
    }

    /// <summary>Reglas permanentes del empleado (pocas): se leen una vez por petición.</summary>
    private async Task<IReadOnlyList<ShiftRule>> RulesAsync(Guid employeeId, CancellationToken ct)
    {
        if (!_rules.TryGetValue(employeeId, out var list))
        {
            list = await shifts.ListRulesAsync(new HashSet<Guid> { employeeId }, DateOnly.MinValue, DateOnly.MaxValue, ct);
            _rules[employeeId] = list;
        }

        return list;
    }

    private async Task<AttendancePolicy?> PolicyAsync(Guid id, CancellationToken ct)
    {
        if (!_policies.TryGetValue(id, out var policy))
        {
            policy = await attendance.GetPolicyAsync(id, ct);
            _policies[id] = policy;
        }

        return policy;
    }
}
