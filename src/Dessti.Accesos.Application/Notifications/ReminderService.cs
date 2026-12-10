using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Compliance;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Compliance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Services;
using Dessti.Accesos.Domain.Tenants;
using Microsoft.Extensions.Logging;

namespace Dessti.Accesos.Application.Notifications;

/// <summary>
/// Avisos automáticos por correo, idempotentes (cada aviso queda registrado y no se repite):
///   • "No has registrado tu entrada": 15 minutos después de la tolerancia, si el día es laboral y no hay incidencia.
///   • Resumen semanal: los lunes desde las 08:00, a administradores y supervisores, con la semana anterior.
/// Lo ejecuta el proceso en segundo plano por cada empresa.
/// </summary>
public sealed class ReminderService(
    ITenantRepository tenants,
    IEmployeeRepository employees,
    IAttendanceRepository attendance,
    IAccessEventRepository accessEvents,
    IIncidenceRepository incidences,
    IReminderRepository reminders,
    IAuthService auth,
    ScheduleResolver schedules,
    ComplianceHandler compliance,
    IEmailSender email,
    IEmailComposer composer,
    IAppUrlProvider urls,
    IUnitOfWork unitOfWork,
    ILogger<ReminderService> logger,
    TimeProvider clock,
    IPushNotifier? push = null)
{
    /// <summary>Minutos después de la tolerancia de retardo para recordar la entrada.</summary>
    public const int GraceMinutes = 15;

    private const int MaxPeople = 5000;

    public async Task<int> RunAsync(Guid tenantId, CancellationToken ct)
    {
        var tenant = await tenants.GetAsync(tenantId, ct);
        if (tenant is null || !tenant.IsActive)
        {
            return 0;
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var sent = await SubscriptionNoticesAsync(tenant, ct);

        // Con la suscripción vencida (pasada la tolerancia) nadie puede entrar: no tiene caso recordar la entrada.
        if (tenant.SubscriptionStateOn(tenant.LocalToday(clock.GetUtcNow())) == SubscriptionState.Expired)
        {
            if (sent > 0)
            {
                await unitOfWork.SaveChangesAsync(ct);
            }

            return sent;
        }

        if (tenant.SendCheckInReminders)
        {
            sent += await CheckInRemindersAsync(tenant.Id, tenant.Name, tz, ct);
        }

        if (tenant.SendWeeklySummary)
        {
            sent += await WeeklySummaryAsync(tenant.Id, tenant.Name, tz, ct);
        }

        if (sent > 0)
        {
            await unitOfWork.SaveChangesAsync(ct);
        }

        return sent;
    }

    /// <summary>
    /// Avisa a los administradores de la empresa cuando la suscripción vence en 7, 3 o 1 días, el día del vencimiento
    /// y cada día de la tolerancia. Un aviso por administrador y por día.
    /// </summary>
    private async Task<int> SubscriptionNoticesAsync(Tenant tenant, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = tenant.LocalToday(now);
        if (tenant.SubscriptionDaysLeft(today) is not { } daysLeft || daysLeft < -Tenant.SubscriptionGraceDays || (daysLeft > 0 && daysLeft is not (7 or 3 or 1)))
        {
            return 0;
        }

        var people = (await employees.ListAsync(null, true, 1, MaxPeople, ct)).Items.ToList();
        var accounts = await auth.GetEmployeeAccountsAsync(people.Select(p => p.Id).ToList(), ct);
        var ends = tenant.SubscriptionEndsOn!.Value;
        var sent = 0;

        foreach (var admin in people)
        {
            if (accounts.GetValueOrDefault(admin.Id) is not { IsActive: true, Role: Roles.Admin }
                || await reminders.WasSentAsync(admin.Id, today, ReminderKind.SubscriptionExpiry, ct))
            {
                continue;
            }

            reminders.Add(ReminderLog.Create(tenant.Id, admin.Id, today, ReminderKind.SubscriptionExpiry, now));
            sent++;
            var (subject, heading, text) = daysLeft switch
            {
                > 1 => ($"Tu suscripción vence en {daysLeft} días", "Tu suscripción está por vencer", $"La suscripción de {tenant.Name} vence el {ends:dd/MM/yyyy} (en {daysLeft} días)."),
                1 => ("Tu suscripción vence mañana", "Tu suscripción vence mañana", $"La suscripción de {tenant.Name} vence mañana, {ends:dd/MM/yyyy}."),
                0 => ("Tu suscripción vence hoy", "Tu suscripción vence hoy", $"La suscripción de {tenant.Name} vence hoy, {ends:dd/MM/yyyy}."),
                _ => ("Tu suscripción venció", "Tu suscripción venció", $"La suscripción de {tenant.Name} venció el {ends:dd/MM/yyyy}. El acceso se bloqueará el {ends.AddDays(Tenant.SubscriptionGraceDays + 1):dd/MM/yyyy} si no se renueva."),
            };

            await SafeSendAsync(composer.Notice(
                admin.Email,
                admin.FullName,
                $"{subject} — Dessti Accesos",
                heading,
                [
                    text,
                    "Para renovar, contacta a Dess-TI. Cuando el pago se valide, la suscripción se activa desde el panel y no pierdes ningún dato.",
                    $"Al terminar la tolerancia de {Tenant.SubscriptionGraceDays} días, ningún usuario de la empresa podrá iniciar sesión hasta que se renueve.",
                ],
                null,
                null,
                null), ct);
        }

        return sent;
    }

    private async Task<int> CheckInRemindersAsync(Guid tenantId, string companyName, TimeZoneInfo tz, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var localNow = TimeZoneInfo.ConvertTime(now, tz).DateTime;
        var people = (await employees.ListAsync(null, true, 1, MaxPeople, ct)).Items;
        var sent = 0;

        foreach (var person in people)
        {
            var date = await schedules.WorkDateOfAsync(person, now, tz, ct);
            var schedule = await schedules.ForAsync(person, date, ct);
            if (schedule.Day is not { IsWorkday: true } day)
            {
                continue;
            }

            var remindAt = day.ScheduledStart(date).AddMinutes(day.LateToleranceMinutes + GraceMinutes);
            if (localNow < remindAt || localNow >= day.ScheduledEnd(date))
            {
                continue;
            }

            if (await reminders.WasSentAsync(person.Id, date, ReminderKind.MissingCheckIn, ct)
                || await attendance.IsHolidayAsync(date, ct)
                || (await incidences.ListApprovedAsync(new HashSet<Guid> { person.Id }, date, date, ct)).Any(i => i.Type.JustifiesDay() && i.Covers(date)))
            {
                continue;
            }

            var (startUtc, endUtc) = await schedules.BoundsAsync(person, date, tz, ct);
            if (await accessEvents.LastKindAsync(person.Id, startUtc, endUtc, ct) is not null)
            {
                continue;
            }

            reminders.Add(ReminderLog.Create(tenantId, person.Id, date, ReminderKind.MissingCheckIn, now));
            sent++;
            await SafeSendAsync(composer.Notice(
                person.Email,
                person.FullName,
                "¿Ya registraste tu entrada?",
                "No hemos recibido tu entrada",
                [
                    $"Tu horario de hoy en {companyName} empezó a las {day.Start:HH\\:mm} y todavía no tenemos tu registro de entrada.",
                    "Si ya llegaste, regístrala ahora. Si olvidaste checar más temprano, solicita una incidencia de olvido de checada para que tu supervisor la apruebe.",
                ],
                null,
                "Registrar mi entrada",
                urls.PageUrl("/")), ct);

            if (push is not null)
            {
                await push.NotifyEmployeesAsync(
                    [person.Id],
                    new PushMessage("¿Ya registraste tu entrada?", $"Tu horario en {companyName} empezó a las {day.Start:HH\\:mm} y aún no hay registro.", "home"),
                    ct);
            }
        }

        return sent;
    }

    private async Task<int> WeeklySummaryAsync(Guid tenantId, string companyName, TimeZoneInfo tz, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var localNow = TimeZoneInfo.ConvertTime(now, tz).DateTime;
        var today = DateOnly.FromDateTime(localNow);
        if (today.DayOfWeek != DayOfWeek.Monday || localNow.Hour < 8)
        {
            return 0;
        }

        var weekStart = LaborLaw.WeekStart(today).AddDays(-7);
        var weekEnd = weekStart.AddDays(6);
        var people = (await employees.ListAsync(null, true, 1, MaxPeople, ct)).Items.ToList();
        var accounts = await auth.GetEmployeeAccountsAsync(people.Select(p => p.Id).ToList(), ct);
        var sent = 0;

        foreach (var manager in people)
        {
            var account = accounts.GetValueOrDefault(manager.Id);
            if (account is not { IsActive: true } || account.Role == Roles.Employee
                || await reminders.WasSentAsync(manager.Id, today, ReminderKind.WeeklySummary, ct))
            {
                continue;
            }

            var team = account.Role == Roles.Admin
                ? people
                : people.Where(p => p.ManagerId == manager.Id).ToList();
            if (team.Count == 0)
            {
                continue;
            }

            var ids = team.Select(p => p.Id).ToHashSet();
            var days = await attendance.ListDaysAsync(null, weekStart, weekEnd, ct, ids);
            var onTime = days.Count(d => d.Status == AttendanceStatus.OnTime);
            var late = days.Count(d => d.Status == AttendanceStatus.Late);
            var absent = days.Count(d => d.Status == AttendanceStatus.Absent);
            var evaluated = onTime + late + absent;
            var weekRows = await compliance.EvaluateAsync(team, weekStart, ct);
            var violations = weekRows.Count(r => r.Week.Level == ComplianceLevel.Violation);
            var overtime = weekRows.Sum(r => r.Week.OvertimeMinutes);
            var pending = await incidences.CountPendingAsync(account.Role == Roles.Admin ? null : ids, account.Role == Roles.Admin ? null : manager.Id, ct);

            reminders.Add(ReminderLog.Create(tenantId, manager.Id, today, ReminderKind.WeeklySummary, now));
            sent++;
            await SafeSendAsync(composer.Notice(
                manager.Email,
                manager.FullName,
                $"Resumen semanal de asistencia · {weekStart:dd/MM} al {weekEnd:dd/MM}",
                "Tu resumen de la semana",
                [$"Así cerró la semana del {weekStart:dd/MM/yyyy} al {weekEnd:dd/MM/yyyy} en {companyName} ({(account.Role == Roles.Admin ? "toda la empresa" : "tu equipo")})."],
                [
                    ("Personas", team.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("Puntualidad", evaluated == 0 ? "—" : $"{Math.Round(100.0 * onTime / evaluated)} %"),
                    ("Retardos", late.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("Faltas", absent.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("Tiempo extra", $"{overtime / 60} h {overtime % 60:00} min"),
                    ("Personas con alertas de la LFT", violations.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("Solicitudes por aprobar", pending.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ],
                "Ver cumplimiento",
                urls.PageUrl("/cumplimiento")), ct);
        }

        return sent;
    }

    private async Task SafeSendAsync(EmailMessage message, CancellationToken ct)
    {
        try
        {
            await email.SendAsync(message, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudo enviar un recordatorio a {Email}", message.ToEmail);
        }
    }
}
