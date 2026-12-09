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

public sealed record ShiftCellDto(DateOnly Date, Guid? PolicyId, bool IsRest, string? Note);

public sealed record RosterRowDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, string? Department, Guid? BasePolicyId, IReadOnlyList<ShiftCellDto> Assignments);

public sealed record RosterDto(DateOnly From, DateOnly To, IReadOnlyList<RosterRowDto> Rows);

/// <param name="Weekdays">Días de la semana a los que aplica dentro del rango; vacío = todos.</param>
public sealed record SetShiftsCommand(
    IReadOnlyList<Guid> EmployeeIds,
    DateOnly From,
    DateOnly To,
    ShiftMode Mode,
    Guid? PolicyId,
    IReadOnlyList<DayOfWeek>? Weekdays,
    string? Note);

public sealed record SetShiftsResultDto(int Assigned, int Cleared, int Recalculated);

/// <summary>Rol de turnos: asignaciones por fecha que tienen prioridad sobre la política habitual del empleado.</summary>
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

    public async Task<Result<RosterDto>> ListAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
        {
            return new Error("shift.invalid_range", $"El rango del rol de turnos es de 1 a {MaxRangeDays} días.");
        }

        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        var people = (await employees.ListAsync(null, true, 1, MaxEmployees, ct, visible)).Items;
        var assignments = (await shifts.ListAsync(people.Select(p => p.Id).ToHashSet(), from, to, ct))
            .GroupBy(a => a.EmployeeId)
            .ToDictionary(g => g.Key, g => g.OrderBy(a => a.Date).Select(a => new ShiftCellDto(a.Date, a.PolicyId, a.IsRestDay, a.Note)).ToList());

        return new RosterDto(
            from,
            to,
            people.Select(p => new RosterRowDto(
                    p.Id, p.EmployeeNumber, p.FullName, p.Department, p.PolicyId,
                    assignments.GetValueOrDefault(p.Id) ?? []))
                .ToList());
    }

    public async Task<Result<SetShiftsResultDto>> SetAsync(SetShiftsCommand command, CancellationToken ct)
    {
        if (command.EmployeeIds.Count is 0 or > MaxEmployees)
        {
            return new Error("shift.employees_required", $"Elige de 1 a {MaxEmployees} empleados.");
        }

        if (command.To < command.From || command.To.DayNumber - command.From.DayNumber + 1 > MaxRangeDays)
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
        var weekdays = command.Weekdays is { Count: > 0 } list ? list.ToHashSet() : null;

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

        await unitOfWork.SaveChangesAsync(ct);

        // Días ya transcurridos (o de hoy): se recalcula su asistencia con el nuevo horario.
        schedules.Invalidate();
        var recalculated = 0;
        foreach (var (employeeId, date) in touched.Where(t => t.Date <= today))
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

        return new SetShiftsResultDto(assigned, cleared, recalculated);
    }
}
