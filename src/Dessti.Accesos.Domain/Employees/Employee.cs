using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Employees;

public sealed class Employee : TenantEntity
{
    private Employee()
    {
        EmployeeNumber = string.Empty;
        FullName = string.Empty;
        Email = string.Empty;
    }

    public string EmployeeNumber { get; private set; }
    public string FullName { get; private set; }
    public string Email { get; private set; }
    public string? Department { get; private set; }
    public string? JobTitle { get; private set; }
    public Guid? ManagerId { get; private set; }
    public Guid? PolicyId { get; private set; }
    public Guid? WorkSiteId { get; private set; }
    public DateOnly HiredOn { get; private set; }
    public DateOnly? TerminatedOn { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    // Modalidad de trabajo persistida en columnas simples (ver WorkWeek y HomeLocation).
    public string WorkWeekCode { get; private set; } = WorkWeek.AllOffice.Code;
    public string? HomeAddress { get; private set; }
    public double? HomeLatitude { get; private set; }
    public double? HomeLongitude { get; private set; }
    public int? HomeRadiusMeters { get; private set; }

    /// <summary>Momento en que se subió la foto vigente; null si no tiene. Sirve de versión para la caché del navegador.</summary>
    public DateTimeOffset? PhotoUpdatedAtUtc { get; private set; }

    public void MarkPhotoUpdated(DateTimeOffset nowUtc) => PhotoUpdatedAtUtc = nowUtc;

    public void ClearPhoto() => PhotoUpdatedAtUtc = null;

    public WorkWeek WorkWeek => WorkWeek.FromCode(WorkWeekCode) is { IsSuccess: true } week ? week.Value : WorkWeek.AllOffice;

    public HomeLocation? Home =>
        HomeAddress is { } address && HomeLatitude is { } lat && HomeLongitude is { } lon && HomeRadiusMeters is { } radius
        && HomeLocation.Create(address, lat, lon, radius) is { IsSuccess: true } home
            ? home.Value
            : null;

    /// <summary>
    /// Configura dónde trabaja cada día. Los días en casa exigen domicilio configurado. El domicilio se conserva
    /// aunque deje de usarse, para no perderlo si vuelve a home office.
    /// </summary>
    public Result ConfigureWorkModality(WorkWeek week, HomeLocation? home)
    {
        if (week.UsesHome && home is null)
        {
            return new Error("employee.home_required", "Para asignar días en casa primero configura el domicilio del empleado.");
        }

        WorkWeekCode = week.Code;
        if (home is not null)
        {
            HomeAddress = home.Address;
            HomeLatitude = home.Latitude;
            HomeLongitude = home.Longitude;
            HomeRadiusMeters = home.RadiusMeters;
        }

        return Result.Success();
    }

    public static Result<Employee> Create(
        Guid tenantId,
        string employeeNumber,
        string fullName,
        string email,
        DateOnly hiredOn,
        DateTimeOffset nowUtc,
        string? department = null,
        string? jobTitle = null)
    {
        if (string.IsNullOrWhiteSpace(employeeNumber))
        {
            return new Error("employee.number_required", "El número de empleado es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return new Error("employee.name_required", "El nombre es obligatorio.");
        }

        if (!IsValidEmail(email))
        {
            return new Error("employee.email_invalid", "El correo no es válido.");
        }

        return new Employee
        {
            TenantId = tenantId,
            EmployeeNumber = employeeNumber.Trim(),
            FullName = fullName.Trim(),
            Email = email.Trim().ToLowerInvariant(),
            HiredOn = hiredOn,
            Department = department?.Trim(),
            JobTitle = jobTitle?.Trim(),
            CreatedAtUtc = nowUtc,
        };
    }

    public Result Update(string fullName, string? department, string? jobTitle)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return new Error("employee.name_required", "El nombre es obligatorio.");
        }

        FullName = fullName.Trim();
        Department = string.IsNullOrWhiteSpace(department) ? null : department.Trim();
        JobTitle = string.IsNullOrWhiteSpace(jobTitle) ? null : jobTitle.Trim();
        return Result.Success();
    }

    /// <summary>Opcional. Sirve para aplicar las reglas de menores de 18 años (sin tiempo extra).</summary>
    public DateOnly? BirthDate { get; private set; }

    /// <summary>La LFT prohíbe el trabajo de menores de 15 años; se valida contra la fecha de hoy.</summary>
    public Result SetBirthDate(DateOnly? birthDate, DateOnly today)
    {
        if (birthDate is { } date)
        {
            var age = Attendance.VacationLaw.CompletedYears(date, today);
            if (date > today || age < 15)
            {
                return new Error("employee.birth_date_invalid", "La fecha de nacimiento no es válida: la persona debe tener al menos 15 años.");
            }

            if (age > 100)
            {
                return new Error("employee.birth_date_invalid", "Revisa la fecha de nacimiento.");
            }
        }

        BirthDate = birthDate;
        return Result.Success();
    }

    public bool IsMinorOn(DateOnly date) =>
        BirthDate is { } birth && Attendance.VacationLaw.CompletedYears(birth, date) < 18;

    public void AssignPolicy(Guid? policyId) => PolicyId = policyId;

    public void AssignWorkSite(Guid? workSiteId) => WorkSiteId = workSiteId;

    public void AssignManager(Guid? managerId) => ManagerId = managerId;

    /// <summary>Valida la baja sin aplicarla, para revisar primero las demás reglas del caso de uso.</summary>
    public Result CanTerminate(DateOnly date) =>
        date < HiredOn
            ? new Error("employee.termination_before_hire", "La baja no puede ser anterior al alta.")
            : Result.Success();

    public Result Terminate(DateOnly date)
    {
        if (CanTerminate(date) is { IsFailure: true } invalid)
        {
            return invalid;
        }

        TerminatedOn = date;
        IsActive = false;
        return Result.Success();
    }

    public void Reactivate()
    {
        TerminatedOn = null;
        IsActive = true;
    }

    private static bool IsValidEmail(string email) =>
        System.Net.Mail.MailAddress.TryCreate(email, out var parsed)
        && string.Equals(parsed.Address, email.Trim(), StringComparison.OrdinalIgnoreCase);
}
