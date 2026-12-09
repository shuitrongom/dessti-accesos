using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Application.Attendance;

public enum ShiftMode
{
    /// <summary>Trabaja ese día con la política indicada.</summary>
    Policy,

    /// <summary>Descansa ese día.</summary>
    Rest,

    /// <summary>Quita la asignación: vuelve a su política habitual.</summary>
    Clear,
}

/// <param name="Permanent">La celda viene de una asignación permanente (sin fecha de fin), no de un periodo.</param>
public sealed record ShiftCellDto(DateOnly Date, Guid? PolicyId, bool IsRest, string? Note, bool Permanent = false);

public sealed record RosterRowDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, string? Department, Guid? BasePolicyId, IReadOnlyList<ShiftCellDto> Assignments);

public sealed record RosterDto(DateOnly From, DateOnly To, IReadOnlyList<RosterRowDto> Rows);

/// <param name="Weekdays">Días de la semana a los que aplica dentro del rango; vacío = todos.</param>
/// <param name="Permanent">
/// Sin fecha de fin: aplica desde <paramref name="From"/> en adelante hasta que se quite (<paramref name="To"/> se ignora).
/// Con <see cref="ShiftMode.Clear"/> quita todo lo asignado desde <paramref name="From"/> en adelante.
/// </param>
public sealed record SetShiftsCommand(
    IReadOnlyList<Guid> EmployeeIds,
    DateOnly From,
    DateOnly To,
    ShiftMode Mode,
    Guid? PolicyId,
    IReadOnlyList<DayOfWeek>? Weekdays,
    string? Note,
    bool Permanent = false);

public sealed record SetShiftsResultDto(int Assigned, int Cleared, int Recalculated);

/// <summary>
/// Rol de turnos: asignaciones por fecha (o permanentes) que tienen prioridad sobre la política habitual del empleado.
/// </summary>
public sealed class ShiftHandlers(
    IShiftRepository shifts,
    IEmployeeRepository employees,
    IAttendanceRepository attendance,
    ITenantRepository tenants,
    AttendanceService attendanceService,
    ScheduleResolver schedules,
    ICurrentUser currentUser,
    TeamScope scope,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int MaxRangeDays = 62;
    public const int MaxEmployees = 500;

    /// <summary>Hasta cuántos años en el futuro puede empezar una asignación permanente.</summary>
    public const int MaxStartYearsAhead = 2;

    public async Task<Result<RosterDto>> ListAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
        {
            return new Error("shift.invalid_range", $"El rango del rol de turnos es de 1 a {MaxRangeDays} días.");
        }

        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        var people = (await employees.ListAsync(null, true, 1, MaxEmployees, ct, visible)).Items;
        var ids = people.Select(p => p.Id).ToHashSet();
        var assignments = (await shifts.ListAsync(ids, from, to, ct))
            .GroupBy(a => a.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(a => a.Date, a => new ShiftCellDto(a.Date, a.PolicyId, a.IsRestDay, a.Note)));
        var rules = (await shifts.ListRulesAsync(ids, from, to, ct))
            .GroupBy(r => r.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return new RosterDto(
            from,
            to,
            people.Select(p =>
                {
                    var cells = assignments.GetValueOrDefault(p.Id)?.Values.ToList() ?? [];

                    // Los días sin asignación propia toman la regla permanente vigente, si la hay.
                    if (rules.TryGetValue(p.Id, out var own))
                    {
                        var explicitDates = cells.Select(c => c.Date).ToHashSet();
                        for (var date = from; date <= to; date = date.AddDays(1))
                        {
                            if (!explicitDates.Contains(date) && ShiftRule.Winner(own, date) is { } rule)
                            {
                                cells.Add(new ShiftCellDto(date, rule.PolicyId, rule.IsRestDay, rule.Note, Permanent: true));
                            }
                        }
                    }

                    return new RosterRowDto(p.Id, p.EmployeeNumber, p.FullName, p.Department, p.PolicyId, cells.OrderBy(c => c.Date).ToList());
                })
                .ToList());
    }

    public async Task<Result<SetShiftsResultDto>> SetAsync(SetShiftsCommand command, CancellationToken ct)
    {
        if (command.EmployeeIds.Count is 0 or > MaxEmployees)
        {
            return new Error("shift.employees_required", $"Elige de 1 a {MaxEmployees} empleados.");
        }

        if (!command.Permanent && (command.To < command.From || command.To.DayNumber - command.From.DayNumber + 1 > MaxRangeDays))
        {
            return new Error("shift.invalid_range", $"El rango es de 1 a {MaxRangeDays} días.");
        }

        if (command.Mode == ShiftMode.Policy)
        {
            if (command.PolicyId is not { } policyId || await attendance.GetPolicyAsync(policyId, ct) is not { IsActive: true })
            {
                return new Error("shift.policy_required", "Elige una política activa para el turno.");
            }
        }

        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        if (visible is not null && command.EmployeeIds.Any(id => !visible.Contains(id)))
        {
            return Error.Forbidden("shift.not_allowed", "Solo puedes asignar turnos a tu equipo.");
        }

        var people = await employees.GetManyAsync(command.EmployeeIds.ToHashSet(), ct);
        if (people.Count != command.EmployeeIds.Distinct().Count())
        {
            return Error.NotFound("employee.not_found", "Algún empleado no existe.");
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant?.TimeZoneId ?? "America/Mexico_City");
        var now = clock.GetUtcNow();
        var today = LocalDay.Of(now, tz);

        if (command.Permanent && (command.From < today.AddDays(-MaxRangeDays) || command.From > today.AddYears(MaxStartYearsAhead)))
        {
            return new Error(
                "shift.invalid_start",
                $"Una asignación permanente puede empezar desde {MaxRangeDays} días atrás hasta {MaxStartYearsAhead} años adelante.");
        }

        var weekdays = command.Weekdays is { Count: > 0 } list ? list.ToHashSet() : null;
        var result = command.Permanent
            ? await SetPermanentAsync(command, people, weekdays, now, today, ct)
            : await SetPeriodAsync(command, people, weekdays, now, ct);
        if (result.IsFailure)
        {
            return result.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);

        // Días ya transcurridos (o de hoy): se recalcula su asistencia con el nuevo horario.
        schedules.Invalidate();
        var recalculated = 0;
        foreach (var (employeeId, date) in result.Value.Touched.Where(t => t.Date <= today))
        {
            if ((await attendanceService.RecalculateAsync(currentUser.TenantId, employeeId, date, ct)).IsSuccess)
            {
                recalculated++;
            }
        }

        if (recalculated > 0)
        {
            await unitOfWork.SaveChangesAsync(ct);
        }

        return new SetShiftsResultDto(result.Value.Assigned, result.Value.Cleared, recalculated);
    }

    private sealed record Applied(int Assigned, int Cleared, List<(Guid EmployeeId, DateOnly Date)> Touched);

    /// <summary>Asignación por periodo: una fila por persona y día dentro del rango.</summary>
    private async Task<Result<Applied>> SetPeriodAsync(
        SetShiftsCommand command, IReadOnlyList<Domain.Employees.Employee> people, HashSet<DayOfWeek>? weekdays, DateTimeOffset now, CancellationToken ct)
    {
        var assigned = 0;
        var cleared = 0;
        var touched = new List<(Guid EmployeeId, DateOnly Date)>();
        foreach (var person in people)
        {
            for (var date = command.From; date <= command.To; date = date.AddDays(1))
            {
                if (weekdays is not null && !weekdays.Contains(date.DayOfWeek))
                {
                    continue;
                }

                var existing = await shifts.GetAsync(person.Id, date, ct);
                if (command.Mode == ShiftMode.Clear)
                {
                    if (existing is not null)
                    {
                        shifts.Remove(existing);
                        cleared++;
                        touched.Add((person.Id, date));
                    }

                    continue;
                }

                var policyId = command.Mode == ShiftMode.Policy ? command.PolicyId : null;
                if (existing is null)
                {
                    var created = ShiftAssignment.Create(currentUser.TenantId, person.Id, date, policyId, command.Note, now);
                    if (created.IsFailure)
                    {
                        return created.Error!;
                    }

                    shifts.Add(created.Value);
                }
                else
                {
                    existing.Change(policyId, command.Note, now);
                }

                assigned++;
                touched.Add((person.Id, date));
            }
        }

        return new Applied(assigned, cleared, touched);
    }

    /// <summary>
    /// Asignación permanente: una sola regla por persona que vale desde la fecha de inicio en adelante. Lo que ya estaba
    /// asignado por fecha de ahí en adelante se reemplaza (la nueva regla manda). Con "quitar", se cortan las reglas
    /// vigentes un día antes y se borran las asignaciones de ahí en adelante.
    /// </summary>
    private async Task<Result<Applied>> SetPermanentAsync(
        SetShiftsCommand command, IReadOnlyList<Domain.Employees.Employee> people, HashSet<DayOfWeek>? weekdays, DateTimeOffset now, DateOnly today, CancellationToken ct)
    {
        var clear = command.Mode == ShiftMode.Clear;

        // Quitar siempre vale para todos los días: la regla se corta completa, no por día de la semana.
        var rowDays = clear ? null : weekdays;
        var code = clear ? null : ShiftRule.CodeOf(command.Weekdays);
        var ids = people.Select(p => p.Id).ToHashSet();
        var futureRows = await shifts.ListAsync(ids, command.From, DateOnly.MaxValue, ct);
        var rules = await shifts.ListRulesAsync(ids, command.From, DateOnly.MaxValue, ct);

        var assigned = 0;
        var cleared = 0;
        var touched = new List<(Guid EmployeeId, DateOnly Date)>();

        foreach (var person in people)
        {
            // Las asignaciones por fecha de ahí en adelante estorbarían a la regla: tendrían prioridad sobre ella.
            foreach (var row in futureRows.Where(r => r.EmployeeId == person.Id && (rowDays is null || rowDays.Contains(r.Date.DayOfWeek))))
            {
                shifts.Remove(row);
                cleared++;
            }

            if (clear)
            {
                foreach (var rule in rules.Where(r => r.EmployeeId == person.Id))
                {
                    if (rule.StartDate >= command.From)
                    {
                        shifts.RemoveRule(rule);
                    }
                    else
                    {
                        rule.EndOn(command.From.AddDays(-1), now);
                    }

                    cleared++;
                }
            }
            else
            {
                var policyId = command.Mode == ShiftMode.Policy ? command.PolicyId : null;
                var same = rules.FirstOrDefault(r => r.EmployeeId == person.Id && r.StartDate == command.From && r.WeekdaysCode == code);
                if (same is not null)
                {
                    same.Change(policyId, command.Note, now);
                }
                else
                {
                    var created = ShiftRule.Create(currentUser.TenantId, person.Id, command.From, policyId, command.Weekdays, command.Note, now);
                    if (created.IsFailure)
                    {
                        return created.Error!;
                    }

                    shifts.AddRule(created.Value);
                }

                assigned++;
            }

            // Solo importan los días que ya pasaron (o hoy): los futuros se calcularán cuando lleguen.
            for (var date = command.From; date <= today; date = date.AddDays(1))
            {
                if (rowDays is null || rowDays.Contains(date.DayOfWeek))
                {
                    touched.Add((person.Id, date));
                }
            }
        }

        return new Applied(assigned, cleared, touched);
    }
}
