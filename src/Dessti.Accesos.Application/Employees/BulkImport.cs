using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;

namespace Dessti.Accesos.Application.Employees;

/// <summary>Una fila del archivo de carga masiva, ya leída por la capa de infraestructura.</summary>
public sealed record EmployeeImportRow(int RowNumber, string EmployeeNumber, string FullName, string Email, string? Department, string? JobTitle, DateOnly? HiredOn);

public interface IEmployeeImportReader
{
    /// <summary>Lee las filas del archivo Excel. Error si el archivo no es válido o no tiene las columnas esperadas.</summary>
    Result<IReadOnlyList<EmployeeImportRow>> Read(Stream file);
}

public sealed record ImportRowError(int RowNumber, string Message);

public sealed record ImportResultDto(int Created, int Skipped, IReadOnlyList<ImportRowError> Errors);

/// <summary>
/// Carga masiva de empleados desde Excel. Cada empleado válido queda creado con cuenta de acceso y una
/// contraseña temporal que recibe por correo y deberá cambiar en su primer ingreso, igual que el alta individual.
/// Validación fail-closed: si alguna fila tiene error, no se guarda ninguna; se informan todas juntas por fila.
/// </summary>
public sealed class ImportEmployeesHandler(
    IEmployeeImportReader reader,
    IEmployeeRepository employees,
    ITenantRepository tenants,
    IAuthService auth,
    IEmailSender emailSender,
    IEmailComposer composer,
    IAppUrlProvider urls,
    ITemporaryPasswordGenerator passwords,
    IReportGenerator reports,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private const int MaxRows = 2000;

    public ReportFile Template() => reports.EmployeeImportTemplate();

    public async Task<Result<ImportResultDto>> HandleAsync(Stream file, CancellationToken ct)
    {
        var parsed = reader.Read(file);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var rows = parsed.Value;
        if (rows.Count == 0)
        {
            return new Error("import.empty", "El archivo no tiene filas para importar.");
        }

        if (rows.Count > MaxRows)
        {
            return new Error("import.too_many", $"El archivo tiene {rows.Count} filas; el máximo por carga es {MaxRows}.");
        }

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var errors = new List<ImportRowError>();
        var prepared = new List<(Employee Employee, string Password)>();

        // Duplicados dentro del mismo archivo (además de los que ya existen en la base).
        var numbersInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var emailsInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var email = row.Email.Trim().ToLowerInvariant();
            var number = row.EmployeeNumber.Trim();

            if (!numbersInFile.Add(number))
            {
                errors.Add(new ImportRowError(row.RowNumber, $"El número '{number}' está repetido en el archivo."));
                continue;
            }

            if (!emailsInFile.Add(email))
            {
                errors.Add(new ImportRowError(row.RowNumber, $"El correo '{email}' está repetido en el archivo."));
                continue;
            }

            if (await employees.NumberExistsAsync(number, ct))
            {
                errors.Add(new ImportRowError(row.RowNumber, $"Ya existe un empleado con el número '{number}'."));
                continue;
            }

            if (await employees.EmailExistsAsync(email, ct))
            {
                errors.Add(new ImportRowError(row.RowNumber, $"Ya existe un empleado con el correo '{email}'."));
                continue;
            }

            var created = Employee.Create(
                currentUser.TenantId,
                number,
                row.FullName,
                email,
                row.HiredOn ?? today,
                now,
                row.Department,
                row.JobTitle);

            if (created.IsFailure)
            {
                errors.Add(new ImportRowError(row.RowNumber, created.Error!.Message));
                continue;
            }

            prepared.Add((created.Value, passwords.Generate()));
        }

        // Fail-closed: cualquier error cancela toda la carga para no dejar una importación a medias.
        if (errors.Count > 0)
        {
            return new ImportResultDto(0, rows.Count, errors);
        }

        // El plan se revisa con el total de la carga: o caben todos o no se crea ninguno.
        if (await PlanLimit.CheckAsync(tenants, employees, currentUser.TenantId, prepared.Count, ct) is { } limitError)
        {
            return limitError;
        }

        foreach (var (employee, _) in prepared)
        {
            employees.Add(employee);
        }

        await unitOfWork.SaveChangesAsync(ct);

        // Las cuentas se crean después de guardar los empleados, para ligarlas a un Id ya persistido.
        foreach (var (employee, password) in prepared)
        {
            var user = await auth.CreateUserAsync(
                new NewUser(currentUser.TenantId, employee.Email, password, Roles.Employee, employee.Id, MustChangePassword: true), ct);
            if (user.IsFailure)
            {
                errors.Add(new ImportRowError(0, $"No se pudo crear la cuenta de '{employee.Email}': {user.Error!.Message}"));
            }
        }

        var tenant = await tenants.GetAsync(currentUser.TenantId, ct);
        foreach (var (employee, password) in prepared)
        {
            await emailSender.SendAsync(
                composer.Welcome(employee.Email, employee.FullName, tenant?.Name ?? "tu empresa", password, urls.LoginUrl(), tenant?.WelcomeEmailText), ct);
        }

        return new ImportResultDto(prepared.Count, 0, errors);
    }
}
