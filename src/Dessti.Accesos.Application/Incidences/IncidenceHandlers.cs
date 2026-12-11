using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Services;
using Microsoft.Extensions.Logging;

namespace Dessti.Accesos.Application.Incidences;

public sealed record IncidenceDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    IncidenceType Type,
    DateOnly FromDate,
    DateOnly ToDate,
    AccessKind? PunchKind,
    TimeOnly? PunchTime,
    int? Minutes,
    string Reason,
    IncidenceStatus Status,
    DateTimeOffset RequestedAtUtc,
    bool RequestedByMe,
    string? ReviewedByName,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewComment,
    bool CanReview,
    bool CanCancel);

/// <param name="EmployeeId">Null: para mí mismo. Un supervisor o administrador puede registrarla por alguien de su alcance.</param>
public sealed record CreateIncidenceCommand(
    Guid? EmployeeId,
    IncidenceType Type,
    DateOnly FromDate,
    DateOnly ToDate,
    string Reason,
    AccessKind? PunchKind = null,
    TimeOnly? PunchTime = null,
    int? Minutes = null,
    bool ApproveNow = false);

public sealed record IncidenceQuery(
    Guid? EmployeeId,
    IncidenceStatus? Status,
    IncidenceType? Type,
    DateOnly? From,
    DateOnly? To,
    bool ToReview = false,
    int Page = 1,
    int PageSize = 50);

/// <param name="Entitled">Días que corresponden en el año de servicio en curso.</param>
/// <param name="Used">Días hábiles ya aprobados en ese periodo.</param>
/// <param name="Pending">Días hábiles en solicitudes pendientes.</param>
public sealed record VacationBalanceDto(
    Guid EmployeeId,
    int ServiceYear,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    int Entitled,
    int Used,
    int Pending,
    int Available);

/// <summary>
/// Incidencias: permisos, vacaciones, incapacidades, justificantes, olvidos de checada y autorizaciones de tiempo extra.
/// Nunca se edita un registro de acceso; la incidencia aprobada agrega un movimiento o justifica el día, y todo queda
/// con quién lo pidió, quién lo aprobó y cuándo.
/// Aprueba el supervisor directo o un administrador; nadie aprueba sus propias solicitudes salvo un administrador.
/// </summary>
public sealed class IncidenceHandlers(
    IIncidenceRepository incidences,
    IEmployeeRepository employees,
    ITenantRepository tenants,
    IAccessEventRepository accessEvents,
    IAttendanceRepository attendance,
    AttendanceService attendanceService,
    ScheduleResolver schedules,
    ICurrentUser currentUser,
    TeamScope scope,
    IUnitOfWork unitOfWork,
    IEmailSender email,
    IEmailComposer composer,
    IAppUrlProvider urls,
    ILogger<IncidenceHandlers> logger,
    TimeProvider clock,
    Notifications.IPushNotifier? push = null)
{
    public const int MaxPageSize = 100;

    public static readonly IReadOnlyDictionary<IncidenceType, string> TypeLabels = new Dictionary<IncidenceType, string>
    {
        [IncidenceType.MissedPunch] = "Olvido de checada",
        [IncidenceType.Permission] = "Permiso",
        [IncidenceType.Vacation] = "Vacaciones",
        [IncidenceType.SickLeave] = "Incapacidad",
        [IncidenceType.AbsenceJustification] = "Justificante",
        [IncidenceType.OvertimeAuthorization] = "Autorización de tiempo extra",
    };

    public async Task<Result<IncidenceDto>> CreateAsync(CreateIncidenceCommand command, CancellationToken ct)
    {
        var target = command.EmployeeId ?? currentUser.EmployeeId;
        if (target is null)
        {
            return new Error("incidence.employee_required", "Indica el empleado: tu usuario no está asociado a uno.");
        }

        if (!await scope.CanSeeAsync(target.Value, ct))
        {
            return Error.Forbidden("incidence.not_allowed", "No puedes registrar incidencias de ese empleado.");
        }

        // Asignación directa (por ejemplo, horas extra que da la administración): solo un administrador la aprueba al registrarla.
        if (command.ApproveNow && !currentUser.IsInRole(Roles.Admin))
        {
            return Error.Forbidden("incidence.approve_now_forbidden", "Solo un administrador puede registrar y aprobar en un solo paso.");
        }

        var employee = await employees.GetAsync(target.Value, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (!employee.IsActive)
        {
            return Error.Conflict("employee.inactive", "El empleado está dado de baja.");
        }

        var tz = await TimeZoneAsync(ct);
        var now = clock.GetUtcNow();
        var today = LocalDay.Of(now, tz);

        if (command.FromDate < employee.HiredOn)
        {
            return new Error("incidence.before_hire", $"{employee.FullName} ingresó el {employee.HiredOn:dd/MM/yyyy}; la solicitud no puede ser anterior.");
        }

        var created = Incidence.Create(
            currentUser.TenantId,
            employee.Id,
            command.Type,
            command.FromDate,
            command.ToDate,
            command.Reason,
            currentUser.UserId,
            now,
            today,
            command.PunchKind,
            command.PunchTime,
            command.Minutes);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var incidence = created.Value;

        // Sin duplicados: no se piden dos justificaciones del mismo día ni el mismo olvido dos veces.
        var open = await incidences.ListOpenOverlappingAsync(employee.Id, incidence.FromDate, incidence.ToDate, ct);
        var duplicate = incidence.Type.JustifiesDay()
            ? open.FirstOrDefault(o => o.Type.JustifiesDay())
            : open.FirstOrDefault(o => o.Type == incidence.Type && (o.Type != IncidenceType.MissedPunch || o.PunchKind == incidence.PunchKind));
        if (duplicate is not null)
        {
            return Error.Conflict(
                "incidence.duplicate",
                $"Ya existe una solicitud de {TypeLabels[duplicate.Type].ToLowerInvariant()} {(duplicate.Status == IncidenceStatus.Pending ? "pendiente" : "aprobada")} para esas fechas.");
        }

        if (incidence.Type == IncidenceType.Vacation)
        {
            var balance = await BalanceForAsync(employee, today, ct);
            var requested = await WorkdaysAsync(employee, incidence.FromDate, incidence.ToDate, ct);
            if (requested == 0)
            {
                return new Error("incidence.no_workdays", "El periodo no incluye días laborales: no se descuentan vacaciones.");
            }

            if (requested > balance.Available)
            {
                return Error.Conflict(
                    "incidence.vacation_exceeded",
                    $"La solicitud abarca {requested} días hábiles y {employee.FullName} tiene {balance.Available} disponibles.");
            }
        }

        if (incidence.Type == IncidenceType.MissedPunch && await ValidatePunchAsync(employee, incidence, tz, ct) is { } punchError)
        {
            return punchError;
        }

        incidences.Add(incidence);
        await unitOfWork.SaveChangesAsync(ct);

        if (command.ApproveNow)
        {
            // Mismo camino que una aprobación normal: recalcula los días y deja quién y cuándo en el historial.
            return await ApproveAsync(incidence.Id, "Asignada directamente por la administración.", ct);
        }

        await NotifyReviewerAsync(employee, incidence, ct);
        return await ToDtoAsync(incidence, employee, ct);
    }

    public async Task<Result<IncidenceDto>> ApproveAsync(Guid id, string? comment, CancellationToken ct)
    {
        var loaded = await LoadForReviewAsync(id, ct);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var (incidence, employee) = loaded.Value;
        var tz = await TimeZoneAsync(ct);
        var now = clock.GetUtcNow();

        // Olvido de checada: se agrega el movimiento faltante, revalidando el orden del día con los registros actuales.
        AccessEvent? correction = null;
        if (incidence.Type == IncidenceType.MissedPunch)
        {
            if (await ValidatePunchAsync(employee, incidence, tz, ct) is { } punchError)
            {
                return punchError;
            }

            var at = await PunchInstantAsync(employee, incidence, tz, ct);
            correction = AccessEvent.Create(
                currentUser.TenantId,
                employee.Id,
                incidence.PunchKind!.Value,
                at,
                now,
                AccessSource.Correction,
                ipAddress: currentUser.IpAddress,
                selfService: false,
                incidenceId: incidence.Id);
        }

        if (incidence.Type == IncidenceType.Vacation)
        {
            var balance = await BalanceForAsync(employee, LocalDay.Of(now, tz), ct, excluding: incidence.Id);
            var requested = await WorkdaysAsync(employee, incidence.FromDate, incidence.ToDate, ct);
            if (requested > balance.Available)
            {
                return Error.Conflict("incidence.vacation_exceeded", $"Ya no alcanzan los días: solicita {requested} y tiene {balance.Available} disponibles.");
            }
        }

        var reviewer = await ReviewerNameAsync(ct);
        var approved = incidence.Approve(currentUser.UserId, reviewer, comment, now);
        if (approved.IsFailure)
        {
            return approved.Error!;
        }

        if (correction is not null)
        {
            accessEvents.Add(correction);
            incidence.LinkAccessEvent(correction.Id);
        }

        await unitOfWork.SaveChangesAsync(ct);

        // Con la incidencia ya aprobada se recalculan los días cubiertos (hasta hoy).
        var today = LocalDay.Of(now, tz);
        for (var date = incidence.FromDate; date <= incidence.ToDate && date <= today; date = date.AddDays(1))
        {
            if (incidence.Type == IncidenceType.OvertimeAuthorization)
            {
                break;
            }

            var recalculated = await attendanceService.RecalculateAsync(currentUser.TenantId, employee.Id, date, ct);
            if (recalculated.IsFailure)
            {
                return recalculated.Error!;
            }
        }

        await unitOfWork.SaveChangesAsync(ct);
        await NotifyEmployeeAsync(employee, incidence, ct);
        return await ToDtoAsync(incidence, employee, ct);
    }

    public async Task<Result<IncidenceDto>> RejectAsync(Guid id, string? comment, CancellationToken ct)
    {
        var loaded = await LoadForReviewAsync(id, ct);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var (incidence, employee) = loaded.Value;
        var rejected = incidence.Reject(currentUser.UserId, await ReviewerNameAsync(ct), comment, clock.GetUtcNow());
        if (rejected.IsFailure)
        {
            return rejected.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);
        await NotifyEmployeeAsync(employee, incidence, ct);
        return await ToDtoAsync(incidence, employee, ct);
    }

    public async Task<Result<IncidenceDto>> CancelAsync(Guid id, CancellationToken ct)
    {
        var incidence = await incidences.GetAsync(id, ct);
        if (incidence is null || !await scope.CanSeeAsync(incidence.EmployeeId, ct))
        {
            return Error.NotFound("incidence.not_found", "La solicitud no existe.");
        }

        var cancelled = incidence.Cancel(currentUser.UserId, clock.GetUtcNow());
        if (cancelled.IsFailure)
        {
            return cancelled.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);
        var employee = await employees.GetAsync(incidence.EmployeeId, ct);
        return await ToDtoAsync(incidence, employee, ct);
    }

    public async Task<Result<PagedResult<IncidenceDto>>> ListAsync(IncidenceQuery query, CancellationToken ct)
    {
        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        IReadOnlySet<Guid>? who = visible;
        if (query.EmployeeId is { } requested)
        {
            if (visible is not null && !visible.Contains(requested))
            {
                return Error.Forbidden("incidence.not_allowed", "No tienes acceso a las incidencias de ese empleado.");
            }

            who = new HashSet<Guid> { requested };
        }
        else if (visible is not null && !scope.IsSupervisorOnly && currentUser.EmployeeId is { } me)
        {
            who = new HashSet<Guid> { me };
        }

        // Bandeja "por aprobar": pendientes de mi alcance, sin las mías (salvo administradores).
        if (query.ToReview && who is not null && !scope.IsAdmin && currentUser.EmployeeId is { } self)
        {
            who = who.Where(e => e != self).ToHashSet();
        }

        var status = query.ToReview ? IncidenceStatus.Pending : query.Status;
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var result = await incidences.ListAsync(new IncidenceFilter(who, status, query.Type, query.From, query.To), page, pageSize, ct);

        var people = (await employees.GetManyAsync(result.Items.Select(i => i.EmployeeId).ToHashSet(), ct)).ToDictionary(e => e.Id);
        var items = new List<IncidenceDto>(result.Items.Count);
        foreach (var incidence in result.Items)
        {
            items.Add(await ToDtoAsync(incidence, people.GetValueOrDefault(incidence.EmployeeId), ct));
        }

        return new PagedResult<IncidenceDto>(items, result.Total, page, pageSize);
    }

    /// <summary>Solicitudes pendientes que el usuario puede aprobar (para la insignia del menú).</summary>
    public async Task<int> PendingToReviewAsync(CancellationToken ct)
    {
        if (!scope.IsAdmin && !scope.IsSupervisorOnly)
        {
            return 0;
        }

        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        return await incidences.CountPendingAsync(visible, scope.IsAdmin ? null : currentUser.EmployeeId, ct);
    }

    public async Task<Result<VacationBalanceDto>> VacationBalanceAsync(Guid? employeeId, CancellationToken ct)
    {
        var target = employeeId ?? currentUser.EmployeeId;
        if (target is null || !await scope.CanSeeAsync(target.Value, ct))
        {
            return Error.Forbidden("incidence.not_allowed", "No tienes acceso a ese empleado.");
        }

        var employee = await employees.GetAsync(target.Value, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        var tz = await TimeZoneAsync(ct);
        return await BalanceForAsync(employee, LocalDay.Of(clock.GetUtcNow(), tz), ct);
    }

    /* ───────────── Reglas internas ───────────── */

    private async Task<Result<(Incidence Incidence, Employee Employee)>> LoadForReviewAsync(Guid id, CancellationToken ct)
    {
        var incidence = await incidences.GetAsync(id, ct);
        if (incidence is null || !await scope.CanSeeAsync(incidence.EmployeeId, ct))
        {
            return Error.NotFound("incidence.not_found", "La solicitud no existe.");
        }

        if (!CanReview(incidence))
        {
            return Error.Forbidden("incidence.cannot_review", "No puedes aprobar ni rechazar tus propias solicitudes; las revisa tu supervisor o un administrador.");
        }

        var employee = await employees.GetAsync(incidence.EmployeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        return (incidence, employee);
    }

    /// <summary>Revisan administradores y supervisores; un supervisor no revisa las suyas.</summary>
    private bool CanReview(Incidence incidence) =>
        incidence.Status == IncidenceStatus.Pending
        && (scope.IsAdmin || (scope.IsSupervisorOnly && incidence.EmployeeId != currentUser.EmployeeId));

    /// <summary>El movimiento olvidado debe caer dentro del día laboral y dejar el día en un orden válido.</summary>
    private async Task<Error?> ValidatePunchAsync(Employee employee, Incidence incidence, TimeZoneInfo tz, CancellationToken ct)
    {
        var at = await PunchInstantAsync(employee, incidence, tz, ct);
        if (at > clock.GetUtcNow())
        {
            return new Error("incidence.future_punch", "La hora del movimiento todavía no ocurre.");
        }

        var (startUtc, endUtc) = await schedules.BoundsAsync(employee, incidence.FromDate, tz, ct);
        var existing = await accessEvents.ListAsync(employee.Id, startUtc, endUtc, ct);
        var kinds = existing.Select(e => (e.Kind, e.OccurredAtUtc))
            .Append((incidence.PunchKind!.Value, at))
            .OrderBy(p => p.Item2)
            .Select(p => p.Item1)
            .ToList();

        AccessKind? last = null;
        foreach (var kind in kinds)
        {
            if (AccessSequence.Validate(last, kind).IsFailure)
            {
                return Error.Conflict(
                    "incidence.punch_out_of_order",
                    "Con ese movimiento el día quedaría fuera de orden (entrada, salida a comer, regreso, salida). Revisa la hora o el tipo de movimiento.");
            }

            last = kind;
        }

        return null;
    }

    /// <summary>Hora local del olvido → instante UTC. En turno nocturno, una hora antes del mediodía es del día siguiente.</summary>
    private async Task<DateTimeOffset> PunchInstantAsync(Employee employee, Incidence incidence, TimeZoneInfo tz, CancellationToken ct)
    {
        var date = incidence.FromDate;
        var time = incidence.PunchTime!.Value;
        if ((await schedules.ForAsync(employee, date, ct)).IsOvernight && time < AttendancePolicy.OvernightCutoff)
        {
            date = date.AddDays(1);
        }

        return LocalDay.ToUtc(date.ToDateTime(time), tz);
    }

    private async Task<VacationBalanceDto> BalanceForAsync(Employee employee, DateOnly today, CancellationToken ct, Guid? excluding = null)
    {
        // Las vacaciones corresponden al cumplir cada año de servicio; el periodo vigente va de un aniversario al siguiente.
        var completed = VacationLaw.CompletedYears(employee.HiredOn, today);
        var serviceYear = Math.Max(1, completed);
        var periodStart = employee.HiredOn.AddYears(serviceYear);
        var periodEnd = periodStart.AddYears(1).AddDays(-1);
        var entitled = completed >= 1 ? VacationLaw.DaysForServiceYear(serviceYear) : 0;

        var requests = (await incidences.ListOpenOverlappingAsync(employee.Id, completed >= 1 ? periodStart : employee.HiredOn, periodEnd, ct))
            .Where(i => i.Type == IncidenceType.Vacation && i.Id != excluding)
            .ToList();

        var used = 0;
        var pending = 0;
        foreach (var request in requests)
        {
            var days = await WorkdaysAsync(employee, request.FromDate, request.ToDate, ct);
            if (request.Status == IncidenceStatus.Approved)
            {
                used += days;
            }
            else
            {
                pending += days;
            }
        }

        return new VacationBalanceDto(
            employee.Id,
            serviceYear,
            completed >= 1 ? periodStart : employee.HiredOn,
            periodEnd,
            entitled,
            used,
            pending,
            Math.Max(0, entitled - used - pending));
    }

    /// <summary>Días laborales (según su horario y sin festivos) dentro del rango.</summary>
    private async Task<int> WorkdaysAsync(Employee employee, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var count = 0;
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var schedule = await schedules.ForAsync(employee, date, ct);
            if (schedule.Day is { IsWorkday: true } && !await attendance.IsHolidayAsync(date, ct))
            {
                count++;
            }
        }

        return count;
    }

    private async Task<TimeZoneInfo> TimeZoneAsync(CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        return TimeZoneInfo.FindSystemTimeZoneById(tenant?.TimeZoneId ?? "America/Mexico_City");
    }

    private async Task<string> ReviewerNameAsync(CancellationToken ct) =>
        currentUser.EmployeeId is { } me && await employees.GetAsync(me, ct) is { } reviewer ? reviewer.FullName : "Administración";

    private Task<IncidenceDto> ToDtoAsync(Incidence i, Employee? employee, CancellationToken ct)
    {
        _ = ct;
        return Task.FromResult(new IncidenceDto(
            i.Id,
            i.EmployeeId,
            employee?.EmployeeNumber ?? "—",
            employee?.FullName ?? "Empleado",
            i.Type,
            i.FromDate,
            i.ToDate,
            i.PunchKind,
            i.PunchTime,
            i.Minutes,
            i.Reason,
            i.Status,
            i.RequestedAtUtc,
            i.RequestedByUserId is not null && i.RequestedByUserId == currentUser.UserId,
            i.ReviewedByName,
            i.ReviewedAtUtc,
            i.ReviewComment,
            CanReview(i),
            i.Status == IncidenceStatus.Pending && i.RequestedByUserId is not null && i.RequestedByUserId == currentUser.UserId));
    }

    /* ───────────── Avisos por correo (si fallan, la operación no se pierde) ───────────── */

    private async Task NotifyReviewerAsync(Employee employee, Incidence incidence, CancellationToken ct)
    {
        try
        {
            if (employee.ManagerId is not { } managerId || managerId == currentUser.EmployeeId || await employees.GetAsync(managerId, ct) is not { IsActive: true } manager)
            {
                return;
            }

            var message = composer.Notice(
                manager.Email,
                manager.FullName,
                $"Solicitud por aprobar: {TypeLabels[incidence.Type]} de {employee.FullName}",
                "Nueva solicitud por aprobar",
                [$"{employee.FullName} registró una solicitud de {TypeLabels[incidence.Type].ToLowerInvariant()}."],
                Facts(incidence),
                "Revisar solicitud",
                urls.PageUrl("/incidencias"));
            await email.SendAsync(message, ct);
            if (push is not null)
            {
                await push.NotifyEmployeesAsync(
                    [manager.Id],
                    new Notifications.PushMessage("Nueva solicitud por aprobar", $"{employee.FullName}: {TypeLabels[incidence.Type].ToLowerInvariant()}", "incidences"),
                    ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudo avisar al supervisor de la incidencia {IncidenceId}", incidence.Id);
        }
    }

    private async Task NotifyEmployeeAsync(Employee employee, Incidence incidence, CancellationToken ct)
    {
        try
        {
            var approved = incidence.Status == IncidenceStatus.Approved;
            var message = composer.Notice(
                employee.Email,
                employee.FullName,
                $"Tu solicitud de {TypeLabels[incidence.Type].ToLowerInvariant()} fue {(approved ? "aprobada" : "rechazada")}",
                approved ? "Solicitud aprobada" : "Solicitud rechazada",
                incidence.ReviewComment is { } comment
                    ? [$"{incidence.ReviewedByName} {(approved ? "aprobó" : "rechazó")} tu solicitud.", $"Comentario: {comment}"]
                    : [$"{incidence.ReviewedByName} {(approved ? "aprobó" : "rechazó")} tu solicitud."],
                Facts(incidence),
                "Ver mis incidencias",
                urls.PageUrl("/incidencias"));
            await email.SendAsync(message, ct);
            if (push is not null)
            {
                await push.NotifyEmployeesAsync(
                    [employee.Id],
                    new Notifications.PushMessage(
                        approved ? "Solicitud aprobada" : "Solicitud rechazada",
                        $"Tu solicitud de {TypeLabels[incidence.Type].ToLowerInvariant()} fue {(approved ? "aprobada" : "rechazada")}.",
                        "incidences"),
                    ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudo avisar al empleado de la incidencia {IncidenceId}", incidence.Id);
        }
    }

    private static List<(string, string)> Facts(Incidence incidence)
    {
        var facts = new List<(string, string)>
        {
            ("Tipo", TypeLabels[incidence.Type]),
            ("Fechas", incidence.FromDate == incidence.ToDate ? $"{incidence.FromDate:dd/MM/yyyy}" : $"{incidence.FromDate:dd/MM/yyyy} al {incidence.ToDate:dd/MM/yyyy}"),
        };
        if (incidence.PunchTime is { } time)
        {
            facts.Add(("Hora", time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (incidence.Minutes is { } minutes)
        {
            facts.Add(("Tiempo extra autorizado", $"{minutes / 60} h {minutes % 60:00} min por día"));
        }

        facts.Add(("Motivo", incidence.Reason));
        return facts;
    }
}
