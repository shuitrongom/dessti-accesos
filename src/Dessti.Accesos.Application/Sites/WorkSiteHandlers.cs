using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using FluentValidation;

namespace Dessti.Accesos.Application.Sites;

public sealed record WorkSiteDto(
    Guid Id,
    string Name,
    string? Address,
    double Latitude,
    double Longitude,
    int RadiusMeters,
    bool RequireInside,
    bool IsActive)
{
    public static WorkSiteDto From(WorkSite s) =>
        new(s.Id, s.Name, s.Address, s.Latitude, s.Longitude, s.RadiusMeters, s.RequireInside, s.IsActive);
}

public sealed record CreateWorkSiteCommand(
    string Name,
    string? Address,
    double Latitude,
    double Longitude,
    int RadiusMeters,
    bool RequireInside);

public sealed class CreateWorkSiteValidator : AbstractValidator<CreateWorkSiteCommand>
{
    public CreateWorkSiteValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Address).MaximumLength(WorkSite.MaxAddressLength);
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180);
        RuleFor(x => x.RadiusMeters).InclusiveBetween(WorkSite.MinRadiusMeters, WorkSite.MaxRadiusMeters);
    }
}

public sealed class WorkSiteHandlers(IWorkSiteRepository sites, ICurrentUser currentUser, IUnitOfWork unitOfWork)
{
    public async Task<IReadOnlyList<WorkSiteDto>> ListAsync(CancellationToken ct) =>
        (await sites.ListAsync(ct)).Select(WorkSiteDto.From).ToList();

    public async Task<Result<WorkSiteDto>> CreateAsync(CreateWorkSiteCommand command, CancellationToken ct)
    {
        var existing = await sites.ListAsync(ct);
        if (existing.Any(s => string.Equals(s.Name, command.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict("worksite.name_duplicate", "Ya existe una sede con ese nombre.");
        }

        var created = WorkSite.Create(
            currentUser.TenantId,
            command.Name,
            command.Latitude,
            command.Longitude,
            command.RadiusMeters,
            command.Address,
            command.RequireInside);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        sites.Add(created.Value);
        await unitOfWork.SaveChangesAsync(ct);
        return WorkSiteDto.From(created.Value);
    }

    public async Task<Result<WorkSiteDto>> SetActiveAsync(Guid id, bool active, CancellationToken ct)
    {
        var site = await sites.GetAsync(id, ct);
        if (site is null)
        {
            return Error.NotFound("worksite.not_found", "La sede no existe.");
        }

        if (active)
        {
            site.Activate();
        }
        else
        {
            site.Deactivate();
        }

        await unitOfWork.SaveChangesAsync(ct);
        return WorkSiteDto.From(site);
    }
}
