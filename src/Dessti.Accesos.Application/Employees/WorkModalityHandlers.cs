using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using FluentValidation;

namespace Dessti.Accesos.Application.Employees;

public sealed record HomeLocationDto(string Address, double Latitude, double Longitude, int RadiusMeters);

/// <param name="Days">Modalidad por día (Sunday…Saturday). Los días que falten se consideran oficina.</param>
public sealed record WorkModalityDto(
    Guid EmployeeId,
    IReadOnlyDictionary<DayOfWeek, WorkMode> Days,
    HomeLocationDto? Home,
    string? SiteName,
    bool SiteRequiresInside);

public sealed record UpdateWorkModalityCommand(IReadOnlyDictionary<DayOfWeek, WorkMode> Days, HomeLocationDto? Home);

public sealed class UpdateWorkModalityValidator : AbstractValidator<UpdateWorkModalityCommand>
{
    public UpdateWorkModalityValidator()
    {
        RuleFor(x => x.Days).NotNull();
        RuleForEach(x => x.Days).Must(kv => Enum.IsDefined(kv.Key) && Enum.IsDefined(kv.Value)).WithMessage("Día o modalidad no válidos.");
        When(x => x.Home is not null, () =>
        {
            RuleFor(x => x.Home!.Address).NotEmpty().MaximumLength(HomeLocation.MaxAddressLength);
            RuleFor(x => x.Home!.Latitude).InclusiveBetween(-90, 90);
            RuleFor(x => x.Home!.Longitude).InclusiveBetween(-180, 180);
            RuleFor(x => x.Home!.RadiusMeters).InclusiveBetween(HomeLocation.MinRadiusMeters, HomeLocation.MaxRadiusMeters);
        });
    }
}

/// <summary>Modalidad de trabajo del empleado: en qué días trabaja en oficina, en casa o en campo, y su domicilio.</summary>
public sealed class WorkModalityHandlers(IEmployeeRepository employees, IWorkSiteRepository workSites, TeamScope scope, IUnitOfWork unitOfWork)
{
    public async Task<Result<WorkModalityDto>> GetAsync(Guid employeeId, CancellationToken ct)
    {
        if (!await scope.CanSeeAsync(employeeId, ct))
        {
            return Error.Forbidden("employee.not_allowed", "No tienes acceso a ese empleado.");
        }

        var employee = await employees.GetAsync(employeeId, ct);
        return employee is null ? Error.NotFound("employee.not_found", "El empleado no existe.") : await ToDtoAsync(employee, ct);
    }

    public async Task<Result<WorkModalityDto>> UpdateAsync(Guid employeeId, UpdateWorkModalityCommand command, CancellationToken ct)
    {
        var employee = await employees.GetAsync(employeeId, ct);
        if (employee is null)
        {
            return Error.NotFound("employee.not_found", "El empleado no existe.");
        }

        HomeLocation? home = null;
        if (command.Home is { } h)
        {
            var created = HomeLocation.Create(h.Address, h.Latitude, h.Longitude, h.RadiusMeters);
            if (created.IsFailure)
            {
                return created.Error!;
            }

            home = created.Value;
        }

        var week = WorkWeek.From(command.Days);

        // Días en oficina sin sede asignada no tendrían geocerca: se avisa para que el administrador decida.
        if (Enum.GetValues<DayOfWeek>().Any(d => week.For(d) == WorkMode.Office) && employee.WorkSiteId is null)
        {
            return new Error(
                "employee.site_required",
                "Hay días en oficina pero el empleado no tiene sede asignada. Asígnale una sede o marca esos días como libres.");
        }

        var configured = employee.ConfigureWorkModality(week, home ?? employee.Home);
        if (configured.IsFailure)
        {
            return configured.Error!;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return await ToDtoAsync(employee, ct);
    }

    private async Task<WorkModalityDto> ToDtoAsync(Employee employee, CancellationToken ct)
    {
        var site = employee.WorkSiteId is { } siteId ? await workSites.GetAsync(siteId, ct) : null;
        var week = employee.WorkWeek;
        var home = employee.Home;
        return new WorkModalityDto(
            employee.Id,
            Enum.GetValues<DayOfWeek>().ToDictionary(d => d, week.For),
            home is null ? null : new HomeLocationDto(home.Address, home.Latitude, home.Longitude, home.RadiusMeters),
            site?.Name,
            site?.RequireInside ?? false);
    }
}
