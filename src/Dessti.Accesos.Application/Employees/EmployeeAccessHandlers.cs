using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using FluentValidation;

namespace Dessti.Accesos.Application.Employees;

public sealed record SetEmployeeRoleCommand(string Role);

public sealed class SetEmployeeRoleValidator : AbstractValidator<SetEmployeeRoleCommand>
{
    public SetEmployeeRoleValidator() =>
        RuleFor(x => x.Role).Must(r => r is Roles.Employee or Roles.Supervisor or Roles.Admin)
            .WithMessage("El rol debe ser Employee, Supervisor o Admin.");
}

/// <summary>
/// Acceso de un empleado al sistema: dar cuenta, cambiar su rol y restablecer su contraseña.
/// Las contraseñas temporales se generan en el servidor y se entregan por correo; nunca se muestran.
/// </summary>
public sealed class EmployeeAccessHandlers(
    IEmployeeRepository employees,
    ITenantRepository tenants,
    IAuthService auth,
    ITemporaryPasswordGenerator passwords,
    IEmailSender emailSender,
    IEmailComposer composer,
    IAppUrlProvider urls,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    /// <summary>Crea la cuenta de un empleado que aún no tiene y le envía su contraseña temporal.</summary>
    public async Task<Result<EmployeeDto>> GrantAccessAsync(Guid employeeId, CancellationToken ct)
    {
        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (!employee.IsActive)
        {
            return Error.Conflict("employee.inactive", "El empleado está dado de baja.");
        }

        if ((await auth.GetEmployeeAccountsAsync([employeeId], ct)).ContainsKey(employeeId))
        {
            return Error.Conflict("auth.account_exists", "El empleado ya tiene cuenta de acceso.");
        }

        var password = passwords.Generate();
        var created = await auth.CreateUserAsync(
            new NewUser(currentUser.TenantId, employee.Email, password, Roles.Employee, employee.Id, MustChangePassword: true), ct);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        var sent = await emailSender.SendAsync(
            composer.Welcome(employee.Email, employee.FullName, tenant?.Name ?? "tu empresa", password, urls.LoginUrl(), tenant?.WelcomeEmailText), ct);
        return sent ? await DtoAsync(employee.Id, ct) : EmailNotSent("La cuenta se creó");
    }

    public async Task<Result<EmployeeDto>> SetRoleAsync(Guid employeeId, SetEmployeeRoleCommand command, CancellationToken ct)
    {
        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (!employee.IsActive)
        {
            return Error.Conflict("employee.inactive", "El empleado está dado de baja.");
        }

        if (employeeId == currentUser.EmployeeId)
        {
            return Error.Conflict("auth.own_role", "No puedes cambiar tu propio rol. Pídeselo a otro administrador.");
        }

        var changed = await auth.SetEmployeeRoleAsync(employeeId, command.Role, ct);
        return changed.IsFailure ? changed.Error! : await DtoAsync(employeeId, ct);
    }

    /// <summary>Levanta el bloqueo por intentos fallidos sin cambiar la contraseña del empleado.</summary>
    public async Task<Result<EmployeeDto>> UnlockAsync(Guid employeeId, CancellationToken ct)
    {
        var unlocked = await auth.UnlockEmployeeAsync(employeeId, ct);
        return unlocked.IsFailure ? unlocked.Error! : await DtoAsync(employeeId, ct);
    }

    /// <summary>Asigna una nueva contraseña temporal y se la envía al empleado; sus sesiones abiertas se cierran.</summary>
    public async Task<Result<EmployeeDto>> ResetPasswordAsync(Guid employeeId, CancellationToken ct)
    {
        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (!employee.IsActive)
        {
            return Error.Conflict("employee.inactive", "El empleado está dado de baja.");
        }

        var password = passwords.Generate();
        var reset = await auth.SetTemporaryPasswordAsync(employeeId, password, ct);
        if (reset.IsFailure)
        {
            return reset.Error!;
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        var sent = await emailSender.SendAsync(
            composer.TemporaryPasswordIssued(employee.Email, employee.FullName, tenant?.Name ?? "tu empresa", password, urls.LoginUrl(), tenant?.PasswordEmailText), ct);
        return sent ? await DtoAsync(employeeId, ct) : EmailNotSent("La contraseña temporal se generó");
    }

    /// <summary>
    /// La contraseña temporal solo se entrega por correo (nunca se muestra). Si el correo no salió, se avisa con claridad
    /// en lugar de decir que se envió: el administrador puede repetir la acción cuando el correo del sistema funcione.
    /// </summary>
    private static Error EmailNotSent(string whatHappened) =>
        Error.Unavailable("email.not_sent", $"{whatHappened}, pero no se pudo enviar el correo. Revisa la configuración de correo del sistema y vuelve a intentarlo.");

    /// <summary>
    /// Suspende el acceso al sistema sin dar de baja al empleado (sigue en la nómina y en los reportes).
    /// Cierra sus sesiones de inmediato.
    /// </summary>
    public async Task<Result<EmployeeDto>> SuspendAccessAsync(Guid employeeId, CancellationToken ct)
    {
        var account = (await auth.GetEmployeeAccountsAsync([employeeId], ct)).GetValueOrDefault(employeeId);
        if (account is null)
        {
            return Error.NotFound("auth.account_not_found", "El empleado no tiene cuenta de acceso.");
        }

        if (account.Role == Roles.Admin)
        {
            return Error.Conflict("auth.suspend_admin", "Para suspender a un administrador, primero cámbiale el rol.");
        }

        if (employeeId == currentUser.EmployeeId)
        {
            return Error.Conflict("auth.own_access", "No puedes suspender tu propio acceso.");
        }

        await auth.SetEmployeeAccessAsync(employeeId, active: false, ct);
        await unitOfWork.SaveChangesAsync(ct);

        // Aviso al empleado (como "Email-Cuerpo-Desactivado" del sistema anterior).
        if (await employees.GetAsync(employeeId, ct) is { } employee)
        {
            var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
            await emailSender.SendAsync(
                composer.AccessSuspended(employee.Email, employee.FullName, tenant?.Name ?? "tu empresa", tenant?.AccessSuspendedEmailText), ct);
        }

        return await DtoAsync(employeeId, ct);
    }

    /// <summary>Reactiva el acceso con una contraseña temporal nueva, que se envía por correo.</summary>
    public async Task<Result<EmployeeDto>> RestoreAccessAsync(Guid employeeId, CancellationToken ct)
    {
        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        if (!employee.IsActive)
        {
            return Error.Conflict("employee.inactive", "El empleado está dado de baja; reactívalo primero.");
        }

        if (!(await auth.GetEmployeeAccountsAsync([employeeId], ct)).ContainsKey(employeeId))
        {
            return Error.NotFound("auth.account_not_found", "El empleado no tiene cuenta de acceso.");
        }

        await auth.SetEmployeeAccessAsync(employeeId, active: true, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return await ResetPasswordAsync(employeeId, ct);
    }

    private async Task<Result<EmployeeDto>> DtoAsync(Guid employeeId, CancellationToken ct)
    {
        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        var account = (await auth.GetEmployeeAccountsAsync([employeeId], ct)).GetValueOrDefault(employeeId);
        return EmployeeDto.From(employee, account);
    }
}
