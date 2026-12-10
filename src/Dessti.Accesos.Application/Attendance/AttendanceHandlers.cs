using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using FluentValidation;

namespace Dessti.Accesos.Application.Attendance;

public sealed record PolicyDayDto(
    DayOfWeek Day,
    bool IsWorkday,
    TimeOnly Start,
    TimeOnly End,
    int LateToleranceMinutes,
    int AbsenceThresholdMinutes,
    int MealMinutes);

public sealed record OvertimeRulesDto(bool RequireAuthorization, int ThresholdMinutes, int RoundingMinutes)
{
    public OvertimeRules ToRules() => new(RequireAuthorization, ThresholdMinutes, RoundingMinutes);
}

public sealed record PolicyDto(Guid Id, string Name, bool IsActive, IReadOnlyList<PolicyDayDto> Days, OvertimeRulesDto? Overtime = null)
{
    public static PolicyDto From(AttendancePolicy p) => new(
        p.Id,
        p.Name,
        p.IsActive,
        p.Days.Select(d => new PolicyDayDto(d.Day, d.IsWorkday, d.Start, d.End, d.LateToleranceMinutes, d.AbsenceThresholdMinutes, d.MealMinutes)).ToList(),
        new OvertimeRulesDto(p.RequireOvertimeAuthorization, p.OvertimeThresholdMinutes, p.OvertimeRoundingMinutes));
}

/// <param name="Overtime">Reglas de tiempo extra; null al editar conserva las que ya tenía la política.</param>
public sealed record CreatePolicyCommand(string Name, IReadOnlyList<PolicyDayDto> Days, OvertimeRulesDto? Overtime = null);

public sealed class CreatePolicyValidator : AbstractValidator<CreatePolicyCommand>
{
    public CreatePolicyValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Days).NotEmpty().Must(d => d.Count <= 7).WithMessage("Una política tiene como máximo 7 días.");
    }
}

public sealed class PolicyHandlers(IAttendanceRepository attendance, ICurrentUser currentUser, IUnitOfWork unitOfWork)
{
    public async Task<Result<PolicyDto>> CreateAsync(CreatePolicyCommand command, CancellationToken ct)
    {
        var days = command.Days.Select(d => new PolicyDay(d.Day, d.IsWorkday, d.Start, d.End, d.LateToleranceMinutes, d.AbsenceThresholdMinutes, d.MealMinutes));
        var created = AttendancePolicy.Create(currentUser.TenantId, command.Name, days, command.Overtime?.ToRules());
        if (created.IsFailure)
        {
            return created.Error!;
        }

        attendance.AddPolicy(created.Value);
        await unitOfWork.SaveChangesAsync(ct);
        return PolicyDto.From(created.Value);
    }

    public async Task<Result<PolicyDto>> UpdateAsync(Guid id, CreatePolicyCommand command, CancellationToken ct)
    {
        var policy = await attendance.GetPolicyAsync(id, ct);
        if (policy is null)
        {
            return Error.NotFound("policy.not_found", "La política no existe.");
        }

        var days = command.Days.Select(d => new PolicyDay(d.Day, d.IsWorkday, d.Start, d.End, d.LateToleranceMinutes, d.AbsenceThresholdMinutes, d.MealMinutes));
        var updated = policy.Update(command.Name, days, command.Overtime?.ToRules());
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return PolicyDto.From(policy);
    }

    public async Task<IReadOnlyList<PolicyDto>> ListAsync(CancellationToken ct) =>
        (await attendance.ListPoliciesAsync(ct)).Select(PolicyDto.From).ToList();
}

public sealed record HolidayDto(Guid Id, DateOnly Date, string Name, bool IsActive);

public sealed record CreateHolidayCommand(DateOnly Date, string Name);

public sealed class CreateHolidayValidator : AbstractValidator<CreateHolidayCommand>
{
    public CreateHolidayValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
}

public sealed class HolidayHandlers(IAttendanceRepository attendance, ICurrentUser currentUser, IUnitOfWork unitOfWork)
{
    public async Task<Result<HolidayDto>> CreateAsync(CreateHolidayCommand command, CancellationToken ct)
    {
        if (await attendance.HolidayExistsAsync(command.Date, ct))
        {
            return Error.Conflict("holiday.duplicate", "Ya existe un día festivo en esa fecha.");
        }

        var created = Holiday.Create(currentUser.TenantId, command.Date, command.Name);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        attendance.AddHoliday(created.Value);
        await unitOfWork.SaveChangesAsync(ct);
        var h = created.Value;
        return new HolidayDto(h.Id, h.Date, h.Name, h.IsActive);
    }

    /// <summary>
    /// Activa o desactiva un día festivo. No recalcula días ya cerrados: el cambio aplica a los cálculos posteriores.
    /// </summary>
    public async Task<Result<HolidayDto>> SetActiveAsync(Guid id, bool active, CancellationToken ct)
    {
        var holiday = await attendance.GetHolidayAsync(id, ct);
        if (holiday is null)
        {
            return Error.NotFound("holiday.not_found", "El día festivo no existe.");
        }

        if (active)
        {
            holiday.Activate();
        }
        else
        {
            holiday.Deactivate();
        }

        await unitOfWork.SaveChangesAsync(ct);
        return new HolidayDto(holiday.Id, holiday.Date, holiday.Name, holiday.IsActive);
    }

    public async Task<IReadOnlyList<HolidayDto>> ListAsync(int year, CancellationToken ct) =>
        (await attendance.ListHolidaysAsync(year, ct)).Select(h => new HolidayDto(h.Id, h.Date, h.Name, h.IsActive)).ToList();
}

public sealed record AttendanceDayDto(
    Guid EmployeeId,
    DateOnly Date,
    AttendanceStatus Status,
    DateTimeOffset? FirstCheckInUtc,
    DateTimeOffset? MealStartUtc,
    DateTimeOffset? MealEndUtc,
    DateTimeOffset? LastCheckOutUtc,
    int WorkedMinutes,
    int LateMinutes,
    int EarlyLeaveMinutes,
    int MealOverMinutes,
    bool MissingCheckOut,
    int RejectedAttempts = 0,
    string? EmployeeName = null,
    string? EmployeeNumber = null,
    string? Department = null)
{
    public static AttendanceDayDto From(AttendanceDay d) => new(
        d.EmployeeId, d.Date, d.Status, d.FirstCheckInUtc, d.MealStartUtc, d.MealEndUtc, d.LastCheckOutUtc,
        d.WorkedMinutes, d.LateMinutes, d.EarlyLeaveMinutes, d.MealOverMinutes, d.MissingCheckOut);
}

/// <param name="NoSchedule">Días con registros de alguien sin política asignada: no cuentan para la puntualidad pero sí existen.</param>
public sealed record AttendanceSummaryDto(
    int OnTime, int Late, int Absent, int Holiday, int RestDay, int Pending, int TotalWorkedMinutes, int NoSchedule = 0, int Justified = 0);

public sealed record AttendanceReportDto(IReadOnlyList<AttendanceDayDto> Days, AttendanceSummaryDto Summary);

public sealed class AttendanceReportHandler(
    IAttendanceRepository attendance,
    IEmployeeRepository employees,
    ITenantRepository tenants,
    ICurrentUser currentUser,
    Employees.TeamScope scope,
    IDeviceRepository devices,
    TimeProvider clock)
{
    /// <summary>Rango máximo para evitar consultas desproporcionadas.</summary>
    private const int MaxRangeDays = 366;

    /// <summary>Historial completo de una sola persona (hasta 10 años).</summary>
    private const int MaxSingleEmployeeRangeDays = 3660;

    public async Task<Result<AttendanceReportDto>> HandleAsync(Guid? employeeId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var resolved = await ResolveAsync(employeeId, from, to, ct);
        if (resolved.IsFailure)
        {
            return resolved.Error!;
        }

        var (days, _) = resolved.Value;

        // Cada día lleva el nombre de la persona: la pantalla no depende de descargar la lista de empleados.
        var people = days.Count == 0
            ? new Dictionary<Guid, Domain.Employees.Employee>()
            : (await employees.GetManyAsync(days.Select(d => d.EmployeeId).ToHashSet(), ct)).ToDictionary(e => e.Id);
        var named = days
            .Select(d => people.TryGetValue(d.EmployeeId, out var p) ? d with { EmployeeName = p.FullName, EmployeeNumber = p.EmployeeNumber, Department = p.Department } : d)
            .ToList();
        return new AttendanceReportDto(named, Summarize(named));
    }

    /// <summary>
    /// Resuelve los días del reporte con los datos de cada empleado, la identidad visual y la zona horaria
    /// de la empresa, para exportar a PDF o Excel. Las filas salen ordenadas por fecha y empleado.
    /// </summary>
    public async Task<Result<Reporting.AttendanceReportData>> BuildExportAsync(Guid? employeeId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var resolved = await ResolveAsync(employeeId, from, to, ct);
        if (resolved.IsFailure)
        {
            return resolved.Error!;
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("tenant.not_found", "La empresa no existe.");
        }

        var (days, scopedEmployeeId) = resolved.Value;
        var ids = days.Select(d => d.EmployeeId).Append(currentUser.EmployeeId ?? Guid.Empty).Where(id => id != Guid.Empty).ToHashSet();
        var people = (await employees.GetManyAsync(ids, ct)).ToDictionary(e => e.Id);

        var rows = days
            .Select(d =>
            {
                var person = people.GetValueOrDefault(d.EmployeeId);
                return new Reporting.AttendanceReportRow(
                    person?.EmployeeNumber ?? "—",
                    person?.FullName ?? "Empleado",
                    person?.Department,
                    d);
            })
            .OrderBy(r => r.Day.Date)
            .ThenBy(r => r.EmployeeName, StringComparer.CurrentCulture)
            .ToList();

        var generatedBy = currentUser.EmployeeId is { } me && people.TryGetValue(me, out var self)
            ? self.FullName
            : "Administración";

        string? scope = scopedEmployeeId is { } scoped && people.TryGetValue(scoped, out var scopedPerson)
            ? $"{scopedPerson.FullName} · {scopedPerson.EmployeeNumber}"
            : null;

        return new Reporting.AttendanceReportData(
            new Reporting.ReportBranding(
                tenant.Name,
                tenant.PrimaryColor,
                tenant.AccentColor,
                tenant.HasLogo && await tenants.GetLogoAsync(tenant.Id, ct) is { } logo ? new Reporting.ReportLogo(logo.Content, logo.ContentType) : null),
            TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId),
            from,
            to,
            clock.GetUtcNow(),
            generatedBy,
            scope,
            rows,
            Summarize(days));
    }

    private async Task<Result<(IReadOnlyList<AttendanceDayDto> Days, Guid? EmployeeId)>> ResolveAsync(
        Guid? employeeId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct)
    {
        if (to < from)
        {
            return new Error("report.invalid_range", "La fecha final no puede ser anterior a la inicial.");
        }

        if (to.DayNumber - from.DayNumber > MaxSingleEmployeeRangeDays)
        {
            return new Error("report.range_too_large", "El rango máximo es de 10 años.");
        }

        // Administrador: toda la empresa. Supervisor: su equipo. Empleado: solo él.
        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        if (visible is not null)
        {
            if (employeeId is { } requested)
            {
                if (!visible.Contains(requested))
                {
                    return Error.Forbidden("report.not_allowed", "No tienes acceso a la asistencia de ese empleado.");
                }
            }
            else if (!scope.IsSupervisorOnly)
            {
                if (currentUser.EmployeeId is null)
                {
                    return Error.Forbidden("report.not_allowed", "Tu usuario no está asociado a un empleado.");
                }

                employeeId = currentUser.EmployeeId;
            }
        }

        // El historial completo de una persona es acotado; el de varias personas se limita a un año.
        if (employeeId is null && to.DayNumber - from.DayNumber > MaxRangeDays)
        {
            return new Error("report.range_too_large", $"Para varios empleados el rango máximo es de {MaxRangeDays} días. Elige un empleado para ver su historial completo.");
        }

        var days = (await attendance.ListDaysAsync(employeeId, from, to, ct, employeeId is null ? visible : null))
            .Select(AttendanceDayDto.From)
            .ToList();

        // Intentos rechazados (fuera de geocerca, sin ubicación, secuencia inválida) por empleado y día local.
        if (days.Count > 0 && await tenants.GetAsync(currentUser.TenantId, ct) is { } tenant)
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
            var (startUtc, _) = Domain.Services.LocalDay.BoundsUtc(from, tz);
            var (_, endUtc) = Domain.Services.LocalDay.BoundsUtc(to, tz);
            IReadOnlySet<Guid>? who = employeeId is { } single ? new HashSet<Guid> { single } : visible;
            var attempts = (await devices.ListAttemptsAsync(startUtc, endUtc, who, ct))
                .GroupBy(a => (a.EmployeeId, Domain.Services.LocalDay.Of(a.AttemptedAtUtc, tz)))
                .ToDictionary(g => g.Key, g => g.Count());
            if (attempts.Count > 0)
            {
                days = days.Select(d => attempts.TryGetValue((d.EmployeeId, d.Date), out var n) ? d with { RejectedAttempts = n } : d).ToList();
            }
        }

        return (days, employeeId);
    }

    private static AttendanceSummaryDto Summarize(IReadOnlyList<AttendanceDayDto> days) => new(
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
