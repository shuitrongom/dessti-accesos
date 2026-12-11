using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Application.Hr;
using Dessti.Accesos.Application.Notifications;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Hr;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dessti.Accesos.Infrastructure.Hr;

/// <summary>
/// Recursos Humanos de la empresa activa. Todas las consultas pasan por el filtro por empresa y la RLS de PostgreSQL,
/// así que una empresa nunca ve el expediente de otra (tampoco dentro de un grupo).
/// </summary>
internal sealed class HrService(
    AppDbContext db,
    ICurrentUser currentUser,
    EmployeeAdminHandlers employeeAdmin,
    TimeProvider clock,
    IPushNotifier? push = null) : IHrService
{
    private static readonly Error EmployeeNotFound = Error.NotFound("employee.not_found", "El empleado no existe.");
    private const int UpcomingDays = 30;

    private DateOnly Today
    {
        get
        {
            var tenant = db.Tenants.AsNoTracking().FirstOrDefault(t => t.Id == db.CurrentTenantId);
            return tenant?.LocalToday(clock.GetUtcNow()) ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        }
    }

    public async Task<Result<HrDashboardDto>> DashboardAsync(CancellationToken ct)
    {
        var today = Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var yearAgo = today.AddYears(-1);
        var people = await db.Employees.AsNoTracking().ToListAsync(ct);
        var active = people.Where(e => e.IsActive).ToList();
        var profiles = await db.EmployeeProfiles.AsNoTracking().ToDictionaryAsync(p => p.EmployeeId, ct);
        var documents = await db.EmployeeDocuments.AsNoTracking()
            .Where(d => d.ExpiresOn != null)
            .Select(d => new { d.Id, d.EmployeeId, d.Type, d.ExpiresOn })
            .ToListAsync(ct);
        var trainings = await db.TrainingRecords.AsNoTracking().Where(t => t.ExpiresOn != null).Select(t => t.ExpiresOn).ToListAsync(ct);
        var tasks = await db.ChecklistTasks.AsNoTracking().Where(t => t.DoneAtUtc == null).Select(t => t.Kind).ToListAsync(ct);
        var terminations = await db.EmployeeMovements.AsNoTracking()
            .Where(m => m.Type == MovementType.Termination && m.EffectiveOn >= yearAgo)
            .Select(m => m.Reason)
            .ToListAsync(ct);

        var activeIds = active.Select(e => e.Id).ToHashSet();
        var terminated12 = people.Count(e => e.TerminatedOn is { } t && t >= yearAgo && t <= today);
        var averageHeadcount = Math.Max(1, (active.Count + active.Count + terminated12) / 2.0);

        var alerts = documents
            .Where(d => activeIds.Contains(d.EmployeeId) && d.ExpiresOn <= today.AddDays(UpcomingDays))
            .OrderBy(d => d.ExpiresOn)
            .Take(20)
            .Select(d => new HrDocumentAlertDto(
                d.Id,
                d.EmployeeId,
                people.First(e => e.Id == d.EmployeeId).FullName,
                d.Type,
                d.ExpiresOn!.Value,
                d.ExpiresOn < today ? "Expired" : "ExpiringSoon"))
            .ToList();

        var contractsEnding = active
            .Where(e => profiles.TryGetValue(e.Id, out var p) && p.ContractEndsOn is { } end && end >= today && end <= today.AddDays(UpcomingDays))
            .Select(e => Person(e, profiles[e.Id].ContractEndsOn!.Value, 0))
            .OrderBy(p => p.Date)
            .ToList();

        return new HrDashboardDto(
            active.Count,
            people.Count(e => e.HiredOn >= monthStart && e.HiredOn <= today),
            people.Count(e => e.TerminatedOn is { } t && t >= monthStart && t <= today),
            terminated12,
            Math.Round(terminated12 / averageHeadcount * 100, 1),
            active.Count == 0 ? 0 : Math.Round(active.Average(e => (today.DayNumber - e.HiredOn.DayNumber) / 365.25), 1),
            active.Count(e => Completeness(profiles.GetValueOrDefault(e.Id), e) < 100),
            alerts.Count(a => a.Status == "Expired"),
            alerts.Count(a => a.Status == "ExpiringSoon"),
            contractsEnding.Count,
            trainings.Count(t => t >= today && t <= today.AddDays(UpcomingDays)),
            tasks.Count(k => k == ChecklistKind.Onboarding),
            tasks.Count(k => k == ChecklistKind.Offboarding),
            active.GroupBy(e => e.Department ?? "Sin área").Select(g => new HrCountDto(g.Key, g.Count())).OrderByDescending(c => c.Count).ToList(),
            SeniorityBuckets(active, today),
            terminations.GroupBy(r => r?.ToString() ?? "Other").Select(g => new HrCountDto(g.Key, g.Count())).OrderByDescending(c => c.Count).ToList(),
            active.Where(e => e.BirthDate is not null)
                .Select(e => (e, next: NextAnniversary(e.BirthDate!.Value, today)))
                .Where(x => x.next <= today.AddDays(UpcomingDays))
                .OrderBy(x => x.next)
                .Select(x => Person(x.e, x.next, x.next.Year - x.e.BirthDate!.Value.Year))
                .ToList(),
            active.Select(e => (e, next: NextAnniversary(e.HiredOn, today)))
                .Where(x => x.next <= today.AddDays(UpcomingDays) && x.next.Year > x.e.HiredOn.Year)
                .OrderBy(x => x.next)
                .Select(x => Person(x.e, x.next, x.next.Year - x.e.HiredOn.Year))
                .ToList(),
            contractsEnding,
            alerts);
    }

    public async Task<Result<EmployeeFileDto>> FileAsync(Guid employeeId, CancellationToken ct) =>
        await BuildFileAsync(employeeId, includeInternal: true, ct);

    public async Task<Result<EmployeeFileDto>> MyFileAsync(CancellationToken ct) =>
        currentUser.EmployeeId is { } id
            ? await BuildFileAsync(id, includeInternal: false, ct)
            : Error.NotFound("hr.no_employee", "Tu cuenta no está ligada a un empleado.");

    private async Task<Result<EmployeeFileDto>> BuildFileAsync(Guid employeeId, bool includeInternal, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == employeeId, ct);
        if (employee is null)
        {
            return EmployeeNotFound;
        }

        var today = Today;
        var profile = await db.EmployeeProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.EmployeeId == employeeId, ct);
        var manager = employee.ManagerId is { } managerId
            ? await db.Employees.AsNoTracking().Where(e => e.Id == managerId).Select(e => e.FullName).FirstOrDefaultAsync(ct)
            : null;
        var documents = await db.EmployeeDocuments.AsNoTracking()
            .Where(d => d.EmployeeId == employeeId)
            .OrderBy(d => d.Type).ThenByDescending(d => d.UploadedAtUtc)
            .Select(d => new { d.Id, d.Type, d.FileName, d.ContentType, d.SizeBytes, d.ExpiresOn, d.Notes, d.UploadedAtUtc })
            .ToListAsync(ct);
        var movements = await db.EmployeeMovements.AsNoTracking().Where(m => m.EmployeeId == employeeId).OrderByDescending(m => m.EffectiveOn).ThenByDescending(m => m.RecordedAtUtc).ToListAsync(ct);
        var checklist = includeInternal
            ? await db.ChecklistTasks.AsNoTracking().Where(t => t.EmployeeId == employeeId).OrderBy(t => t.Kind).ThenBy(t => t.Order).ToListAsync(ct)
            : [];
        var trainings = await db.TrainingRecords.AsNoTracking().Where(t => t.EmployeeId == employeeId).OrderByDescending(t => t.CompletedOn).ToListAsync(ct);

        // El alta siempre aparece en el historial, aunque la persona se haya dado de alta antes del módulo de RH.
        var movementDtos = movements.Select(ToDto).ToList();
        if (!movements.Any(m => m.Type == MovementType.Hire))
        {
            movementDtos.Add(new MovementDto(Guid.Empty, MovementType.Hire, employee.HiredOn, null, employee.JobTitle, null, null, null, employee.CreatedAtUtc));
        }

        return new EmployeeFileDto(
            employee.Id,
            employee.EmployeeNumber,
            employee.FullName,
            employee.Email,
            employee.Department,
            employee.JobTitle,
            employee.HiredOn,
            employee.TerminatedOn,
            employee.IsActive,
            manager,
            VacationLaw.CompletedYears(employee.HiredOn, employee.TerminatedOn ?? today),
            ToDto(profile, employee, includeInternal),
            documents.Select(d => new DocumentDto(
                d.Id, d.Type, d.FileName, d.ContentType, d.SizeBytes, d.ExpiresOn,
                d.ExpiresOn is not { } end ? "NoExpiry" : end < today ? "Expired" : end <= today.AddDays(UpcomingDays) ? "ExpiringSoon" : "Valid",
                includeInternal ? d.Notes : null, d.UploadedAtUtc)).ToList(),
            movementDtos,
            checklist.Select(t => new ChecklistTaskDto(t.Id, t.Kind, t.Title, t.Order, t.IsDone, t.DoneAtUtc)).ToList(),
            trainings.Select(t => ToDto(t, today)).ToList());
    }

    public async Task<Result<ProfileDto>> SaveProfileAsync(Guid employeeId, SaveProfileCommand command, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId, ct);
        if (employee is null)
        {
            return EmployeeNotFound;
        }

        var now = clock.GetUtcNow();
        var birth = employee.SetBirthDate(command.BirthDate, Today);
        if (birth.IsFailure)
        {
            return birth.Error!;
        }

        var profile = await db.EmployeeProfiles.FirstOrDefaultAsync(p => p.EmployeeId == employeeId, ct);
        if (profile is null)
        {
            profile = EmployeeProfile.Create(db.CurrentTenantId, employeeId, now);
            db.EmployeeProfiles.Add(profile);
        }

        var updated = profile.Update(
            new ProfileData(
                command.Curp, command.Rfc, command.Nss, command.Gender, command.MaritalStatus, command.Phone, command.PersonalEmail,
                command.Address, command.BloodType, command.EmergencyName, command.EmergencyPhone, command.EmergencyRelation,
                command.Contract, command.ContractEndsOn, command.Notes),
            now);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        if (profile.Curp is { } curp
            && await db.EmployeeProfiles.AnyAsync(p => p.Curp == curp && p.EmployeeId != employeeId, ct))
        {
            return Error.Conflict("hr.curp_duplicate", "Otro empleado de la empresa ya tiene esa CURP.");
        }

        await db.SaveChangesAsync(ct);
        return ToDto(profile, employee, includeInternal: true);
    }

    public async Task<Result<DocumentDto>> UploadDocumentAsync(
        Guid employeeId, DocumentType type, string fileName, string contentType, byte[] content, DateOnly? expiresOn, string? notes, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId, ct))
        {
            return EmployeeNotFound;
        }

        var created = EmployeeDocument.Create(db.CurrentTenantId, employeeId, type, fileName, contentType, content, expiresOn, notes, currentUser.UserId, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return created.Error!;
        }

        db.EmployeeDocuments.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var d = created.Value;
        return new DocumentDto(d.Id, d.Type, d.FileName, d.ContentType, d.SizeBytes, d.ExpiresOn, d.StatusOn(Today), d.Notes, d.UploadedAtUtc);
    }

    public async Task<Result<DocumentFile>> DownloadDocumentAsync(Guid documentId, CancellationToken ct)
    {
        var document = await db.EmployeeDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId, ct);
        if (document is null)
        {
            return Error.NotFound("hr.document_not_found", "El documento no existe.");
        }

        // El empleado solo descarga los suyos; RH (administrador) los de cualquiera de su empresa.
        if (!currentUser.IsInRole(Roles.Admin) && document.EmployeeId != currentUser.EmployeeId)
        {
            return Error.Forbidden("hr.document_forbidden", "No tienes acceso a este documento.");
        }

        return new DocumentFile(document.FileName, document.ContentType, document.Content);
    }

    public async Task<Result> DeleteDocumentAsync(Guid documentId, CancellationToken ct)
    {
        var deleted = await db.EmployeeDocuments.Where(d => d.Id == documentId).ExecuteDeleteAsync(ct);
        return deleted == 0 ? Error.NotFound("hr.document_not_found", "El documento no existe.") : Result.Success();
    }

    public async Task<Result<MovementDto>> AddMovementAsync(Guid employeeId, AddMovementCommand command, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId, ct);
        if (employee is null)
        {
            return EmployeeNotFound;
        }

        string? from = null;
        var value = string.IsNullOrWhiteSpace(command.NewValue) ? null : command.NewValue.Trim();
        switch (command.Type)
        {
            case MovementType.PositionChange:
                if (value is null)
                {
                    return new Error("hr.movement_value_required", "Indica el nuevo puesto.");
                }

                from = employee.JobTitle;
                employee.Update(employee.FullName, employee.Department, value);
                break;
            case MovementType.DepartmentChange:
                if (value is null)
                {
                    return new Error("hr.movement_value_required", "Indica la nueva área.");
                }

                from = employee.Department;
                employee.Update(employee.FullName, value, employee.JobTitle);
                break;
            case MovementType.Note:
                if (string.IsNullOrWhiteSpace(command.Comment))
                {
                    return new Error("hr.movement_comment_required", "Escribe la nota.");
                }

                break;
            default:
                return new Error("hr.movement_type_invalid", "Para bajas y reingresos usa sus acciones propias.");
        }

        var movement = EmployeeMovement.Create(db.CurrentTenantId, employeeId, command.Type, command.EffectiveOn, from, value, null, null, command.Comment, currentUser.UserId, clock.GetUtcNow());
        db.EmployeeMovements.Add(movement);
        await db.SaveChangesAsync(ct);
        return ToDto(movement);
    }

    public async Task<Result<MovementDto>> TerminateAsync(Guid employeeId, TerminateCommand command, CancellationToken ct)
    {
        if (!Enum.IsDefined(command.Reason))
        {
            return new Error("hr.termination_reason_invalid", "Elige la causa de la baja.");
        }

        // La baja la aplica el flujo de siempre (protege al último administrador, cierra accesos y sesiones).
        var terminated = await employeeAdmin.TerminateAsync(employeeId, command.Date, ct);
        if (terminated.IsFailure)
        {
            return terminated.Error!;
        }

        var now = clock.GetUtcNow();
        var movement = EmployeeMovement.Create(db.CurrentTenantId, employeeId, MovementType.Termination, command.Date, null, null, command.Reason, command.Rehireable, command.Comment, currentUser.UserId, now);
        db.EmployeeMovements.Add(movement);
        await AddTemplateAsync(employeeId, ChecklistKind.Offboarding, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(movement);
    }

    public async Task<Result<IReadOnlyList<ChecklistTaskDto>>> StartChecklistAsync(Guid employeeId, ChecklistKind kind, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId, ct))
        {
            return EmployeeNotFound;
        }

        await AddTemplateAsync(employeeId, kind, ct);
        await db.SaveChangesAsync(ct);
        IReadOnlyList<ChecklistTaskDto> list = await db.ChecklistTasks.AsNoTracking()
            .Where(t => t.EmployeeId == employeeId && t.Kind == kind)
            .OrderBy(t => t.Order)
            .Select(t => new ChecklistTaskDto(t.Id, t.Kind, t.Title, t.Order, t.DoneAtUtc != null, t.DoneAtUtc))
            .ToListAsync(ct);
        return Result<IReadOnlyList<ChecklistTaskDto>>.Success(list);
    }

    /// <summary>Crea las tareas de la plantilla solo si la persona aún no tiene esa lista (no duplica).</summary>
    private async Task AddTemplateAsync(Guid employeeId, ChecklistKind kind, CancellationToken ct)
    {
        if (await db.ChecklistTasks.AnyAsync(t => t.EmployeeId == employeeId && t.Kind == kind, ct))
        {
            return;
        }

        var template = kind == ChecklistKind.Onboarding ? ChecklistTask.OnboardingTemplate : ChecklistTask.OffboardingTemplate;
        for (var i = 0; i < template.Length; i++)
        {
            db.ChecklistTasks.Add(ChecklistTask.Create(db.CurrentTenantId, employeeId, kind, template[i], i + 1));
        }
    }

    public async Task<Result<ChecklistTaskDto>> AddChecklistTaskAsync(Guid employeeId, AddChecklistTaskCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.Title))
        {
            return new Error("hr.task_title_required", "Escribe la tarea.");
        }

        if (!await db.Employees.AnyAsync(e => e.Id == employeeId, ct))
        {
            return EmployeeNotFound;
        }

        var order = await db.ChecklistTasks.Where(t => t.EmployeeId == employeeId && t.Kind == command.Kind).MaxAsync(t => (int?)t.Order, ct) ?? 0;
        var task = ChecklistTask.Create(db.CurrentTenantId, employeeId, command.Kind, command.Title, order + 1);
        db.ChecklistTasks.Add(task);
        await db.SaveChangesAsync(ct);
        return new ChecklistTaskDto(task.Id, task.Kind, task.Title, task.Order, false, null);
    }

    public async Task<Result<ChecklistTaskDto>> SetTaskDoneAsync(Guid taskId, bool done, CancellationToken ct)
    {
        var task = await db.ChecklistTasks.FirstOrDefaultAsync(t => t.Id == taskId, ct);
        if (task is null)
        {
            return Error.NotFound("hr.task_not_found", "La tarea no existe.");
        }

        task.Mark(done, currentUser.UserId, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return new ChecklistTaskDto(task.Id, task.Kind, task.Title, task.Order, task.IsDone, task.DoneAtUtc);
    }

    public async Task<Result<TrainingDto>> AddTrainingAsync(Guid employeeId, AddTrainingCommand command, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId, ct))
        {
            return EmployeeNotFound;
        }

        var created = TrainingRecord.Create(db.CurrentTenantId, employeeId, command.Course, command.Provider, command.Area, command.Hours, command.CompletedOn, command.ExpiresOn, command.HasDc3, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return created.Error!;
        }

        db.TrainingRecords.Add(created.Value);
        await db.SaveChangesAsync(ct);
        return ToDto(created.Value, Today);
    }

    public async Task<Result> DeleteTrainingAsync(Guid trainingId, CancellationToken ct) =>
        await db.TrainingRecords.Where(t => t.Id == trainingId).ExecuteDeleteAsync(ct) == 0
            ? Error.NotFound("hr.training_not_found", "La capacitación no existe.")
            : Result.Success();

    public async Task<Result<IReadOnlyList<CommunicationDto>>> CommunicationsAsync(CancellationToken ct)
    {
        var isAdmin = currentUser.IsInRole(Roles.Admin);
        var query = db.HrCommunications.AsNoTracking();
        if (!isAdmin)
        {
            query = query.Where(c => c.ArchivedAtUtc == null);
        }

        var list = await query.OrderByDescending(c => c.PublishedAtUtc).Take(100).ToListAsync(ct);
        var ids = list.Select(c => c.Id).ToList();
        var reads = await db.CommunicationReads.AsNoTracking().Where(r => ids.Contains(r.CommunicationId)).Select(r => new { r.CommunicationId, r.EmployeeId }).ToListAsync(ct);
        var audience = await db.Employees.CountAsync(e => e.IsActive, ct);
        var me = currentUser.EmployeeId;

        IReadOnlyList<CommunicationDto> rows = list.Select(c => new CommunicationDto(
            c.Id,
            c.Title,
            c.Body,
            c.RequiresAcknowledgement,
            c.PublishedAtUtc,
            c.ArchivedAtUtc is not null,
            isAdmin ? reads.Count(r => r.CommunicationId == c.Id) : 0,
            isAdmin ? audience : 0,
            me is { } id && reads.Any(r => r.CommunicationId == c.Id && r.EmployeeId == id))).ToList();
        return Result<IReadOnlyList<CommunicationDto>>.Success(rows);
    }

    public async Task<Result<CommunicationDto>> CreateCommunicationAsync(CreateCommunicationCommand command, CancellationToken ct)
    {
        var created = HrCommunication.Create(db.CurrentTenantId, command.Title, command.Body, command.RequiresAcknowledgement, currentUser.UserId, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return created.Error!;
        }

        db.HrCommunications.Add(created.Value);
        await db.SaveChangesAsync(ct);

        if (push is not null)
        {
            var everyone = await db.Employees.Where(e => e.IsActive).Select(e => e.Id).ToListAsync(ct);
            await push.NotifyEmployeesAsync(everyone, new PushMessage(created.Value.Title, Preview(created.Value.Body), "communications"), ct);
        }

        var c = created.Value;
        return new CommunicationDto(c.Id, c.Title, c.Body, c.RequiresAcknowledgement, c.PublishedAtUtc, false, 0, await db.Employees.CountAsync(e => e.IsActive, ct), false);
    }

    public async Task<Result> ArchiveCommunicationAsync(Guid id, CancellationToken ct)
    {
        var communication = await db.HrCommunications.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (communication is null)
        {
            return Error.NotFound("hr.communication_not_found", "El comunicado no existe.");
        }

        communication.Archive(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> AcknowledgeAsync(Guid id, CancellationToken ct)
    {
        if (currentUser.EmployeeId is not { } employeeId)
        {
            return Error.Forbidden("hr.no_employee", "Solo los empleados confirman la lectura.");
        }

        if (!await db.HrCommunications.AnyAsync(c => c.Id == id && c.ArchivedAtUtc == null, ct))
        {
            return Error.NotFound("hr.communication_not_found", "El comunicado no existe.");
        }

        if (!await db.CommunicationReads.AnyAsync(r => r.CommunicationId == id && r.EmployeeId == employeeId, ct))
        {
            db.CommunicationReads.Add(CommunicationRead.Create(db.CurrentTenantId, id, employeeId, clock.GetUtcNow()));
            await db.SaveChangesAsync(ct);
        }

        return Result.Success();
    }

    /* ───────────── INE ───────────── */

    public async Task<Result<IneVerificationDto>> SubmitIneAsync(Guid? employeeId, SubmitIneCommand command, CancellationToken ct)
    {
        // Sin id: el propio empleado desde la app. Con id: un administrador de RH.
        var targetId = employeeId ?? currentUser.EmployeeId;
        if (targetId is not { } id)
        {
            return Error.Forbidden("hr.no_employee", "Tu cuenta no está ligada a un empleado.");
        }

        if (employeeId is not null && !currentUser.IsInRole(Roles.Admin))
        {
            return Error.Forbidden("hr.forbidden", "Solo RH puede capturar la INE de otra persona.");
        }

        if (!command.Consent)
        {
            return new Error("ine.consent_required", "Para guardar tu INE necesitamos tu consentimiento conforme al aviso de privacidad.");
        }

        var employee = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (employee is null)
        {
            return EmployeeNotFound;
        }

        byte[] front;
        byte[] back;
        try
        {
            front = Convert.FromBase64String(command.FrontBase64 ?? string.Empty);
            back = Convert.FromBase64String(command.BackBase64 ?? string.Empty);
        }
        catch (FormatException)
        {
            return new Error("ine.image_invalid", "Las fotos de la credencial no son válidas.");
        }

        if (front.Length == 0 || back.Length == 0)
        {
            return new Error("ine.images_required", "Toma la foto del frente y del reverso de la credencial.");
        }

        var data = new IneData(command.FullName, command.Curp, command.ElectorKey, command.Cic, command.CitizenId, command.ValidUntilYear, command.MrzLine1, command.MrzLine2, command.MrzLine3);
        var curp = command.Curp?.Trim().ToUpperInvariant();
        var key = command.ElectorKey?.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);
        var cic = command.Cic?.Trim();
        var duplicated = await db.IneVerifications.AnyAsync(
            v => v.EmployeeId != id && v.Status != IneStatus.Rejected
                && ((curp != null && v.Curp == curp) || (key != null && v.ElectorKey == key) || (cic != null && cic != "" && v.Cic == cic)),
            ct);

        var (status, checks) = IneValidator.Validate(data, employee.FullName, Today, duplicated);
        var now = clock.GetUtcNow();
        var expires = (command.ValidUntilYear ?? IneMrzParser.Parse(command.MrzLine1, command.MrzLine2, command.MrzLine3)?.ExpiryDate?.Year) is { } year
            ? new DateOnly(year, 12, 31)
            : (DateOnly?)null;

        var frontDoc = EmployeeDocument.Create(db.CurrentTenantId, id, DocumentType.Ine, "ine-frente.jpg", "image/jpeg", front, expires, "INE (frente)", currentUser.UserId, now);
        var backDoc = EmployeeDocument.Create(db.CurrentTenantId, id, DocumentType.Ine, "ine-reverso.jpg", "image/jpeg", back, expires, "INE (reverso)", currentUser.UserId, now);
        if (frontDoc.IsFailure || backDoc.IsFailure)
        {
            return (frontDoc.Error ?? backDoc.Error)!;
        }

        db.EmployeeDocuments.AddRange(frontDoc.Value, backDoc.Value);
        var verification = IneVerification.Create(
            db.CurrentTenantId, id, data, status,
            System.Text.Json.JsonSerializer.Serialize(checks),
            employeeId is null ? "App" : "Web",
            frontDoc.Value.Id, backDoc.Value.Id, now);
        db.IneVerifications.Add(verification);

        // La CURP validada completa el expediente si aún no la tenía.
        if (curp is not null && MexicanIds.IsCurp(curp))
        {
            var profile = await db.EmployeeProfiles.FirstOrDefaultAsync(p => p.EmployeeId == id, ct);
            if (profile is null)
            {
                profile = EmployeeProfile.Create(db.CurrentTenantId, id, now);
                db.EmployeeProfiles.Add(profile);
            }

            if (profile.Curp is null)
            {
                profile.Update(ToData(profile) with { Curp = curp }, now);
            }
        }

        await db.SaveChangesAsync(ct);
        return ToDto(verification);
    }

    public async Task<Result<IneVerificationDto?>> CurrentIneAsync(Guid? employeeId, CancellationToken ct)
    {
        var id = employeeId ?? currentUser.EmployeeId;
        if (id is null)
        {
            return Result<IneVerificationDto?>.Success(null);
        }

        var latest = await db.IneVerifications.AsNoTracking().Where(v => v.EmployeeId == id).OrderByDescending(v => v.CapturedAtUtc).FirstOrDefaultAsync(ct);
        return Result<IneVerificationDto?>.Success(latest is null ? null : ToDto(latest));
    }

    public async Task<Result<IneVerificationDto>> ReviewIneAsync(Guid verificationId, ReviewIneCommand command, CancellationToken ct)
    {
        var verification = await db.IneVerifications.FirstOrDefaultAsync(v => v.Id == verificationId, ct);
        if (verification is null)
        {
            return Error.NotFound("ine.not_found", "La validación no existe.");
        }

        var reviewed = verification.Review(command.Approve, command.Note, currentUser.UserId, clock.GetUtcNow());
        if (reviewed.IsFailure)
        {
            return reviewed.Error!;
        }

        await db.SaveChangesAsync(ct);
        return ToDto(verification);
    }

    private static ProfileData ToData(EmployeeProfile p) => new(
        p.Curp, p.Rfc, p.Nss, p.Gender, p.MaritalStatus, p.Phone, p.PersonalEmail, p.Address, p.BloodType,
        p.EmergencyName, p.EmergencyPhone, p.EmergencyRelation, p.Contract, p.ContractEndsOn, p.Notes);

    private static IneVerificationDto ToDto(IneVerification v) => new(
        v.Id, v.Status, v.FullName, v.Curp, v.ElectorKey, v.Cic, v.ValidUntilYear, v.MrzRead, v.Source,
        (System.Text.Json.JsonSerializer.Deserialize<List<IneCheck>>(v.ChecksJson) ?? []).Select(c => new IneCheckDto(c.Code, c.Label, c.Passed, c.Detail, c.Critical)).ToList(),
        v.FrontDocumentId, v.BackDocumentId, v.CapturedAtUtc, v.ReviewNote, v.ReviewedAtUtc);

    /* ───────────── NOM-035 ───────────── */

    public async Task<Result<IReadOnlyList<SurveyDto>>> SurveysAsync(CancellationToken ct)
    {
        var isAdmin = currentUser.IsInRole(Roles.Admin);
        var today = Today;
        var surveys = await db.Nom035Surveys.AsNoTracking().OrderByDescending(s => s.CreatedAtUtc).ToListAsync(ct);
        if (!isAdmin)
        {
            surveys = surveys.Where(s => s.AcceptsAnswersOn(today)).ToList();
        }

        var ids = surveys.Select(s => s.Id).ToList();
        var responses = await db.Nom035Responses.AsNoTracking().Where(r => ids.Contains(r.SurveyId)).Select(r => new { r.SurveyId, r.EmployeeId }).ToListAsync(ct);
        var audience = await db.Employees.CountAsync(e => e.IsActive, ct);
        var me = currentUser.EmployeeId;

        IReadOnlyList<SurveyDto> rows = surveys.Select(s => new SurveyDto(
            s.Id, s.Guide, s.Title, s.Status, s.StartsOn, s.EndsOn,
            isAdmin ? responses.Count(r => r.SurveyId == s.Id) : 0,
            isAdmin ? audience : 0,
            me is { } id && responses.Any(r => r.SurveyId == s.Id && r.EmployeeId == id))).ToList();
        return Result<IReadOnlyList<SurveyDto>>.Success(rows);
    }

    public async Task<Result<SurveyDto>> CreateSurveyAsync(CreateSurveyCommand command, CancellationToken ct)
    {
        var created = Nom035Survey.Create(db.CurrentTenantId, command.Guide, command.Title ?? string.Empty, command.StartsOn, command.EndsOn, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return created.Error!;
        }

        db.Nom035Surveys.Add(created.Value);
        await db.SaveChangesAsync(ct);

        if (push is not null)
        {
            var everyone = await db.Employees.Where(e => e.IsActive).Select(e => e.Id).ToListAsync(ct);
            await push.NotifyEmployeesAsync(everyone, new PushMessage("Cuestionario NOM-035", "Tienes un cuestionario confidencial por responder en Recursos Humanos.", "surveys"), ct);
        }

        var s = created.Value;
        return new SurveyDto(s.Id, s.Guide, s.Title, s.Status, s.StartsOn, s.EndsOn, 0, await db.Employees.CountAsync(e => e.IsActive, ct), false);
    }

    public async Task<Result> CloseSurveyAsync(Guid id, CancellationToken ct)
    {
        var survey = await db.Nom035Surveys.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (survey is null)
        {
            return Error.NotFound("nom035.not_found", "El cuestionario no existe.");
        }

        survey.Close();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<SurveyFormDto>> SurveyFormAsync(Guid id, CancellationToken ct)
    {
        var survey = await db.Nom035Surveys.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (survey is null)
        {
            return Error.NotFound("nom035.not_found", "El cuestionario no existe.");
        }

        return new SurveyFormDto(
            survey.Id,
            survey.Guide,
            survey.Title,
            survey.Guide == Nom035Guide.I ? ["Sí", "No"] : Nom035.Scale,
            Nom035.Items(survey.Guide).Select(i => new SurveyItemDto(i.Number, i.Text, i.Section, i.Condition)).ToList());
    }

    public async Task<Result> SubmitSurveyAsync(Guid id, SubmitSurveyCommand command, CancellationToken ct)
    {
        if (currentUser.EmployeeId is not { } employeeId)
        {
            return Error.Forbidden("hr.no_employee", "Solo los empleados responden el cuestionario.");
        }

        var survey = await db.Nom035Surveys.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (survey is null || !survey.AcceptsAnswersOn(Today))
        {
            return Error.Conflict("nom035.closed", "Este cuestionario ya no acepta respuestas.");
        }

        if (await db.Nom035Responses.AnyAsync(r => r.SurveyId == id && r.EmployeeId == employeeId, ct))
        {
            return Error.Conflict("nom035.already_answered", "Ya respondiste este cuestionario. Gracias.");
        }

        var now = clock.GetUtcNow();
        var response = survey.Guide == Nom035Guide.I
            ? Nom035Response.CreateGuideI(db.CurrentTenantId, survey, employeeId, command.YesNo ?? [], now)
            : Nom035Response.CreateScored(db.CurrentTenantId, survey, employeeId, command.Options ?? new Dictionary<int, int>(), command.ServesCustomers, command.IsSupervisor, now);
        if (response.IsFailure)
        {
            return response.Error!;
        }

        db.Nom035Responses.Add(response.Value);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<SurveyResultsDto>> SurveyResultsAsync(Guid id, CancellationToken ct)
    {
        var survey = await db.Nom035Surveys.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (survey is null)
        {
            return Error.NotFound("nom035.not_found", "El cuestionario no existe.");
        }

        var responses = await db.Nom035Responses.AsNoTracking().Where(r => r.SurveyId == id).ToListAsync(ct);
        var audience = await db.Employees.CountAsync(e => e.IsActive, ct);
        var dto = new SurveyDto(survey.Id, survey.Guide, survey.Title, survey.Status, survey.StartsOn, survey.EndsOn, responses.Count, audience, false);
        var participation = audience == 0 ? 0 : Math.Round(responses.Count * 100.0 / audience, 1);

        // Ecuación 1 de la Guía III: n = 0.9604·N / (0.0025·(N−1) + 0.9604).
        var sample = audience <= 0 ? 0 : (int)Math.Ceiling(0.9604 * audience / ((0.0025 * (audience - 1)) + 0.9604));

        if (survey.Guide == Nom035Guide.I)
        {
            var referred = responses.Where(r => r.RequiresClinical).Select(r => r.EmployeeId).ToHashSet();
            var people = await db.Employees.AsNoTracking().Where(e => referred.Contains(e.Id)).ToListAsync(ct);
            return new SurveyResultsDto(
                dto, participation, audience, 0, Nom035Level.Null, [], [], [],
                people.Select(e => Person(e, DateOnly.FromDateTime(responses.First(r => r.EmployeeId == e.Id).SubmittedAtUtc.UtcDateTime), 0)).ToList(),
                referred.Count == 0
                    ? "Nadie requiere valoración clínica por acontecimientos traumáticos severos."
                    : "Canaliza a estas personas para su atención con la institución de seguridad social o privada, o con el médico del centro de trabajo (numeral 5.5).");
        }

        var categories = survey.Guide == Nom035Guide.II ? Nom035.GuideIICategories : Nom035.GuideIIICategories;
        var domains = survey.Guide == Nom035Guide.II ? Nom035.GuideIIDomains : Nom035.GuideIIIDomains;
        var scored = responses
            .Select(r => Nom035.Score(survey.Guide, r.ParsedAnswers(survey.Guide), r.ServesCustomers, r.IsSupervisor))
            .Where(s => s.IsSuccess)
            .Select(s => s.Value)
            .ToList();

        var averageFinal = scored.Count == 0 ? 0 : Math.Round(scored.Average(s => s.FinalScore), 1);
        var finalLevel = scored.Count == 0 ? Nom035Level.Null : LevelOfAverage(survey.Guide, averageFinal);

        return new SurveyResultsDto(
            dto,
            participation,
            survey.Guide == Nom035Guide.III ? sample : audience,
            averageFinal,
            finalLevel,
            Enum.GetValues<Nom035Level>().Select(l => new LevelCountDto(l, scored.Count(s => s.FinalLevel == l))).ToList(),
            categories.Select(c => Group(c.Name, scored.Select(s => s.Categories.First(x => x.Name == c.Name).Score).ToList(), c)).ToList(),
            domains.Select(d => Group(d.Name, scored.Select(s => s.Domains.First(x => x.Name == d.Name).Score).ToList(), d)).ToList(),
            [],
            Action(finalLevel));

        static GroupResultDto Group(string name, List<int> scores, Nom035Group group)
        {
            var average = scores.Count == 0 ? 0 : Math.Round(scores.Average(), 1);
            return new GroupResultDto(name, average, group.LevelOf((int)Math.Round(average, MidpointRounding.AwayFromZero)));
        }
    }

    private static Nom035Level LevelOfAverage(Nom035Guide guide, double average) =>
        Nom035.Level((int)Math.Round(average, MidpointRounding.AwayFromZero), guide == Nom035Guide.II ? [20, 45, 70, 90] : [50, 75, 99, 140]);

    /// <summary>Tablas 4 y 7: criterios para la toma de acciones según el nivel de riesgo.</summary>
    private static string Action(Nom035Level level) => level switch
    {
        Nom035Level.VeryHigh => "Muy alto: analiza cada categoría y dominio y establece un Programa de intervención con evaluaciones específicas, campañas de sensibilización y revisión de la política de prevención de riesgos psicosociales.",
        Nom035Level.High => "Alto: analiza cada categoría y dominio y establece un Programa de intervención que incluya una campaña de sensibilización y la revisión de la política de prevención.",
        Nom035Level.Medium => "Medio: revisa la política de prevención de riesgos psicosociales y refuerza su aplicación y difusión mediante un Programa de intervención.",
        Nom035Level.Low => "Bajo: es necesaria una mayor difusión de la política de prevención de riesgos psicosociales y de los programas de prevención.",
        _ => "Nulo o despreciable: no se requieren medidas adicionales.",
    };

    /* ───────────── Apoyo ───────────── */

    private static string Preview(string text) => text.Length > 120 ? $"{text[..117]}…" : text;

    private static DateOnly NextAnniversary(DateOnly date, DateOnly today)
    {
        var day = Math.Min(date.Day, DateTime.DaysInMonth(today.Year, date.Month));
        var next = new DateOnly(today.Year, date.Month, day);
        if (next < today)
        {
            day = Math.Min(date.Day, DateTime.DaysInMonth(today.Year + 1, date.Month));
            next = new DateOnly(today.Year + 1, date.Month, day);
        }

        return next;
    }

    private static HrPersonDto Person(Employee e, DateOnly date, int years) =>
        new(e.Id, e.EmployeeNumber, e.FullName, e.Department, e.JobTitle, date, years);

    private static List<HrCountDto> SeniorityBuckets(List<Employee> active, DateOnly today)
    {
        var buckets = new[] { ("Menos de 1 año", 0, 1), ("1 a 3 años", 1, 3), ("3 a 5 años", 3, 5), ("5 a 10 años", 5, 10), ("Más de 10 años", 10, 999) };
        return buckets
            .Select(b => new HrCountDto(b.Item1, active.Count(e => VacationLaw.CompletedYears(e.HiredOn, today) is var y && y >= b.Item2 && y < b.Item3)))
            .ToList();
    }

    /// <summary>Porcentaje del expediente capturado: datos clave y contacto de emergencia.</summary>
    private static int Completeness(EmployeeProfile? p, Employee e)
    {
        var fields = new[] { p?.Curp, p?.Rfc, p?.Nss, p?.Phone, p?.Address, p?.EmergencyName, p?.EmergencyPhone, e.BirthDate is null ? null : "1", p?.Contract is null ? null : "1" };
        return (int)Math.Round(fields.Count(f => !string.IsNullOrWhiteSpace(f)) * 100.0 / fields.Length);
    }

    private static ProfileDto ToDto(EmployeeProfile? p, Employee e, bool includeInternal) => new(
        p?.Curp, p?.Rfc, p?.Nss, p?.Gender, p?.MaritalStatus, p?.Phone, p?.PersonalEmail, p?.Address, p?.BloodType,
        p?.EmergencyName, p?.EmergencyPhone, p?.EmergencyRelation, p?.Contract, p?.ContractEndsOn,
        includeInternal ? p?.Notes : null, e.BirthDate, Completeness(p, e));

    private static MovementDto ToDto(EmployeeMovement m) =>
        new(m.Id, m.Type, m.EffectiveOn, m.FromValue, m.ToValue, m.Reason, m.Rehireable, m.Comment, m.RecordedAtUtc);

    private static TrainingDto ToDto(TrainingRecord t, DateOnly today) => new(
        t.Id, t.Course, t.Provider, t.Area, t.Hours, t.CompletedOn, t.ExpiresOn, t.HasDc3,
        t.ExpiresOn is not { } end ? "NoExpiry" : end < today ? "Expired" : end <= today.AddDays(UpcomingDays) ? "ExpiringSoon" : "Valid");
}
