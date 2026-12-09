using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using FluentValidation;

namespace Dessti.Accesos.Application.Employees;

/// <summary>Cuenta de acceso del empleado. Null en <see cref="EmployeeDto.Account"/> si aún no tiene.</summary>
public sealed record EmployeeAccountDto(string Role, bool IsActive, bool PendingPasswordChange, bool IsLockedOut = false);

public sealed record EmployeeDto(
    Guid Id,
    string EmployeeNumber,
    string FullName,
    string Email,
    string? Department,
    string? JobTitle,
    Guid? PolicyId,
    Guid? WorkSiteId,
    DateOnly HiredOn,
    DateOnly? TerminatedOn,
    bool IsActive,
    Guid? ManagerId = null,
    EmployeeAccountDto? Account = null,
    DateOnly? BirthDate = null,
    string? ManagerName = null,
    string? PhotoVersion = null)
{
    public static EmployeeDto From(Employee e, EmployeeAccount? account = null) => new(
        e.Id, e.EmployeeNumber, e.FullName, e.Email, e.Department, e.JobTitle,
        e.PolicyId, e.WorkSiteId, e.HiredOn, e.TerminatedOn, e.IsActive, e.ManagerId,
        account is null ? null : new EmployeeAccountDto(account.Role, account.IsActive, account.MustChangePassword, account.IsLockedOut),
        e.BirthDate,
        PhotoVersion: EmployeePhoto.VersionOf(e.PhotoUpdatedAtUtc));
}

public sealed record CreateEmployeeCommand(
    string EmployeeNumber,
    string FullName,
    string Email,
    DateOnly HiredOn,
    string? Department,
    string? JobTitle,
    Guid? PolicyId,
    Guid? WorkSiteId,
    string? InitialPassword);

/// <summary>El correo y el número de empleado no se editan: identifican al empleado y a su cuenta de acceso.</summary>
/// <param name="ManagerId">Supervisor directo del empleado (debe tener rol Supervisor o Administrador).</param>
/// <param name="BirthDate">Opcional; se usa para las reglas de menores de edad (sin tiempo extra).</param>
public sealed record UpdateEmployeeCommand(
    string FullName,
    string? Department,
    string? JobTitle,
    Guid? PolicyId,
    Guid? WorkSiteId,
    Guid? ManagerId = null,
    DateOnly? BirthDate = null);

public sealed record TerminateEmployeeRequest(DateOnly? Date);

public sealed class CreateEmployeeValidator : AbstractValidator<CreateEmployeeCommand>
{
    public CreateEmployeeValidator()
    {
        RuleFor(x => x.EmployeeNumber).NotEmpty().MaximumLength(30);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(x => x.Department).MaximumLength(100);
        RuleFor(x => x.JobTitle).MaximumLength(100);
        RuleFor(x => x.InitialPassword).MinimumLength(12).MaximumLength(200).When(x => x.InitialPassword is not null);
    }
}

public sealed class UpdateEmployeeValidator : AbstractValidator<UpdateEmployeeCommand>
{
    public UpdateEmployeeValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Department).MaximumLength(100);
        RuleFor(x => x.JobTitle).MaximumLength(100);
    }
}

internal static class EmployeeReferences
{
    /// <summary>
    /// Verifica que la política y la sede existan en la empresa actual. Los repositorios ya filtran por empresa,
    /// así que un identificador de otra empresa se trata como inexistente.
    /// </summary>
    public static async Task<Error?> CheckAsync(
        Guid? policyId,
        Guid? workSiteId,
        IAttendanceRepository attendance,
        IWorkSiteRepository workSites,
        CancellationToken ct)
    {
        if (policyId is { } p && await attendance.GetPolicyAsync(p, ct) is null)
        {
            return Error.NotFound("policy.not_found", "La política de asistencia no existe.");
        }

        if (workSiteId is { } w && await workSites.GetAsync(w, ct) is null)
        {
            return Error.NotFound("worksite.not_found", "La sede no existe.");
        }

        return null;
    }
}

public sealed class CreateEmployeeHandler(
    IEmployeeRepository employees,
    IAttendanceRepository attendance,
    IWorkSiteRepository workSites,
    ITenantRepository tenants,
    IAuthService auth,
    IEmailSender emailSender,
    IEmailComposer composer,
    IAppUrlProvider urls,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<Result<EmployeeDto>> HandleAsync(CreateEmployeeCommand command, CancellationToken ct)
    {
        var email = command.Email.Trim().ToLowerInvariant();

        if (await employees.NumberExistsAsync(command.EmployeeNumber.Trim(), ct))
        {
            return Error.Conflict("employee.number_duplicate", "Ya existe un empleado con ese número.");
        }

        if (await employees.EmailExistsAsync(email, ct))
        {
            return Error.Conflict("employee.email_duplicate", "Ya existe un empleado con ese correo.");
        }

        if (await EmployeeReferences.CheckAsync(command.PolicyId, command.WorkSiteId, attendance, workSites, ct) is { } referenceError)
        {
            return referenceError;
        }

        if (await PlanLimit.CheckAsync(tenants, employees, currentUser.TenantId, 1, ct) is { } limitError)
        {
            return limitError;
        }

        // Se valida la cuenta antes de guardar al empleado para no dejar empleados creados a medias.
        if (command.InitialPassword is not null)
        {
            var canCreate = await auth.CanCreateUserAsync(email, command.InitialPassword, ct);
            if (canCreate.IsFailure)
            {
                return canCreate.Error!;
            }
        }

        var created = Employee.Create(
            currentUser.TenantId,
            command.EmployeeNumber,
            command.FullName,
            email,
            command.HiredOn,
            clock.GetUtcNow(),
            command.Department,
            command.JobTitle);

        if (created.IsFailure)
        {
            return created.Error!;
        }

        var employee = created.Value;
        employee.AssignPolicy(command.PolicyId);
        employee.AssignWorkSite(command.WorkSiteId);
        employees.Add(employee);
        await unitOfWork.SaveChangesAsync(ct);

        if (command.InitialPassword is not null)
        {
            var user = await auth.CreateUserAsync(
                new NewUser(currentUser.TenantId, employee.Email, command.InitialPassword, Roles.Employee, employee.Id, MustChangePassword: true), ct);
            if (user.IsFailure)
            {
                return user.Error!;
            }

            // Correo de bienvenida con la contraseña temporal y el mensaje propio de la empresa. Si falla, el empleado ya quedó creado.
            var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
            await emailSender.SendAsync(
                composer.Welcome(employee.Email, employee.FullName, tenant?.Name ?? "tu empresa", command.InitialPassword, urls.LoginUrl(), tenant?.WelcomeEmailText),
                ct);
        }

        return EmployeeDto.From(employee);
    }
}

public sealed class EmployeeAdminHandlers(
    IEmployeeRepository employees,
    IAttendanceRepository attendance,
    IWorkSiteRepository workSites,
    ITenantRepository tenants,
    IAuthService auth,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<Result<EmployeeDto>> UpdateAsync(Guid id, UpdateEmployeeCommand command, CancellationToken ct)
    {
        var employee = await employees.GetAsync(id, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (await EmployeeReferences.CheckAsync(command.PolicyId, command.WorkSiteId, attendance, workSites, ct) is { } referenceError)
        {
            return referenceError;
        }

        if (command.ManagerId != employee.ManagerId && await CheckManagerAsync(employee, command.ManagerId, ct) is { } managerError)
        {
            return managerError;
        }

        var updated = employee.Update(command.FullName, command.Department, command.JobTitle);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        var birth = employee.SetBirthDate(command.BirthDate, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        if (birth.IsFailure)
        {
            return birth.Error!;
        }

        employee.AssignPolicy(command.PolicyId);
        employee.AssignWorkSite(command.WorkSiteId);
        employee.AssignManager(command.ManagerId);
        await unitOfWork.SaveChangesAsync(ct);
        return EmployeeDto.From(employee, (await auth.GetEmployeeAccountsAsync([employee.Id], ct)).GetValueOrDefault(employee.Id));
    }

    /// <summary>
    /// El supervisor debe existir en la empresa, estar activo, tener rol de Supervisor o Administrador
    /// y no crear un ciclo (que el empleado termine supervisando a su propio supervisor).
    /// </summary>
    private async Task<Error?> CheckManagerAsync(Employee employee, Guid? managerId, CancellationToken ct)
    {
        if (managerId is not { } id)
        {
            return null;
        }

        if (id == employee.Id)
        {
            return new Error("employee.manager_self", "Un empleado no puede ser su propio supervisor.");
        }

        var manager = await employees.GetAsync(id, ct);
        if (manager is null)
        {
            return Error.NotFound("employee.manager_not_found", "El supervisor no existe.");
        }

        if (!manager.IsActive)
        {
            return Error.Conflict("employee.manager_inactive", "El supervisor está dado de baja.");
        }

        var account = (await auth.GetEmployeeAccountsAsync([id], ct)).GetValueOrDefault(id);
        if (account is null || account.Role == Roles.Employee)
        {
            return new Error("employee.manager_not_supervisor", $"{manager.FullName} no tiene rol de supervisor. Asígnale el rol primero.");
        }

        // Se recorre la cadena hacia arriba para impedir ciclos (con tope por seguridad).
        var cursor = manager;
        for (var depth = 0; cursor?.ManagerId is { } next && depth < 50; depth++)
        {
            if (next == employee.Id)
            {
                return Error.Conflict("employee.manager_cycle", $"{manager.FullName} ya depende de {employee.FullName}: se formaría un ciclo.");
            }

            cursor = await employees.GetAsync(next, ct);
        }

        return null;
    }

    /// <summary>Da de baja al empleado y desactiva su cuenta en la misma operación.</summary>
    public async Task<Result<EmployeeDto>> TerminateAsync(Guid id, DateOnly? date, CancellationToken ct)
    {
        var employee = await employees.GetAsync(id, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (!employee.IsActive)
        {
            return Error.Conflict("employee.already_terminated", "El empleado ya está dado de baja.");
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var terminationDate = date ?? today;
        if (terminationDate > today.AddDays(1))
        {
            return new Error("employee.termination_in_future", "La fecha de baja no puede ser futura.");
        }

        // Orden seguro: validar la baja sin aplicarla, luego quitar el rol (puede rechazarse si es el último
        // administrador) y solo entonces aplicar la baja. Si algo falla, el empleado queda intacto.
        if (employee.CanTerminate(terminationDate) is { IsFailure: true } invalid)
        {
            return invalid.Error!;
        }

        // Un administrador dado de baja pierde el rol, salvo que sea el último (la empresa no puede quedar sin administrador).
        var account = (await auth.GetEmployeeAccountsAsync([id], ct)).GetValueOrDefault(id);
        if (account?.Role == Roles.Admin)
        {
            var demoted = await auth.SetEmployeeRoleAsync(id, Roles.Employee, ct);
            if (demoted.IsFailure)
            {
                return demoted.Error!;
            }
        }

        _ = employee.Terminate(terminationDate); // Ya validada arriba.

        // Su equipo queda sin supervisor en lugar de depender de alguien inactivo.
        foreach (var memberId in await employees.ListTeamIdsAsync(id, ct))
        {
            (await employees.GetAsync(memberId, ct))?.AssignManager(null);
        }

        await auth.SetEmployeeAccessAsync(id, active: false, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return EmployeeDto.From(employee);
    }

    public async Task<Result<EmployeeDto>> ReactivateAsync(Guid id, CancellationToken ct)
    {
        var employee = await employees.GetAsync(id, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (employee.IsActive)
        {
            return Error.Conflict("employee.already_active", "El empleado ya está activo.");
        }

        if (await PlanLimit.CheckAsync(tenants, employees, employee.TenantId, 1, ct) is { } limitError)
        {
            return limitError;
        }

        employee.Reactivate();
        await auth.SetEmployeeAccessAsync(id, active: true, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return EmployeeDto.From(employee);
    }
}

/// <summary>Lista del personal según el alcance: el supervisor solo ve a su equipo y a sí mismo.</summary>
public sealed class ListEmployeesHandler(IEmployeeRepository employees, IAuthService auth, TeamScope scope)
{
    public async Task<PagedResult<EmployeeDto>> HandleAsync(string? search, bool? active, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        var result = await employees.ListAsync(search, active, page, pageSize, ct, visible);
        var accounts = await auth.GetEmployeeAccountsAsync(result.Items.Select(e => e.Id).ToList(), ct);

        // Nombre del supervisor de cada uno (una consulta por página, no por empleado).
        var managerIds = result.Items.Where(e => e.ManagerId is not null).Select(e => e.ManagerId!.Value).ToHashSet();
        var managers = managerIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await employees.GetManyAsync(managerIds, ct)).ToDictionary(m => m.Id, m => m.FullName);

        return new PagedResult<EmployeeDto>(
            result.Items
                .Select(e => EmployeeDto.From(e, accounts.GetValueOrDefault(e.Id)) with
                {
                    ManagerName = e.ManagerId is { } id ? managers.GetValueOrDefault(id) : null,
                })
                .ToList(),
            result.Total,
            result.Page,
            result.PageSize);
    }
}
