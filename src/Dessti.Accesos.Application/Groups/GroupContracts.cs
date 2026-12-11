using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Tenants;
using FluentValidation;

namespace Dessti.Accesos.Application.Groups;

/// <summary>Indicadores de una empresa del grupo. Solo conteos: el detalle se ve entrando a la empresa.</summary>
public sealed record GroupCompanyDto(
    Guid Id,
    string Name,
    string? LegalName,
    string? Rfc,
    string TimeZoneId,
    bool IsActive,
    string PrimaryColor,
    string AccentColor,
    bool HasLogo,
    int ActiveEmployees,
    int Sites,
    int OnTimeToday,
    int LateToday,
    int AbsentToday,
    int PendingToday,
    int Events7Days,
    int PendingIncidences,
    DateTimeOffset? LastEventUtc,
    DateTimeOffset CreatedAtUtc)
{
    /// <summary>Solo al crear la empresa con administrador: su contraseña temporal, para entregarla si el correo no llega. Se muestra una vez.</summary>
    public string? TemporaryPassword { get; init; }

    /// <summary>Correo del administrador creado junto con la empresa.</summary>
    public string? AdminEmail { get; init; }
}

/// <summary>Resumen consolidado del grupo.</summary>
public sealed record GroupOverviewDto(
    Guid GroupId,
    string GroupName,
    int Companies,
    int ActiveCompanies,
    int ActiveEmployees,
    int OnTimeToday,
    int LateToday,
    int AbsentToday,
    int Events7Days,
    int PendingIncidences,
    DateOnly? SubscriptionEndsOn,
    SubscriptionState SubscriptionState,
    int? SubscriptionDaysLeft,
    IReadOnlyList<GroupCompanyDto> CompanyList,
    int? MaxCompanies = null);

/// <param name="AdminEmail">Opcional: administrador propio de la empresa; recibe una contraseña temporal por correo.</param>
public sealed record CreateCompanyCommand(string Name, string TimeZoneId, string? LegalName, string? Rfc, string? AdminEmail);

public sealed record UpdateCompanyCommand(string Name, string? LegalName, string? Rfc);

public sealed class CreateCompanyValidator : AbstractValidator<CreateCompanyCommand>
{
    public CreateCompanyValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.TimeZoneId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.LegalName).MaximumLength(Tenant.MaxLegalNameLength);
        RuleFor(x => x.Rfc).MaximumLength(13);
        RuleFor(x => x.AdminEmail).EmailAddress().MaximumLength(200).When(x => !string.IsNullOrWhiteSpace(x.AdminEmail));
    }
}

public sealed class UpdateCompanyValidator : AbstractValidator<UpdateCompanyCommand>
{
    public UpdateCompanyValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.LegalName).MaximumLength(Tenant.MaxLegalNameLength);
        RuleFor(x => x.Rfc).MaximumLength(13);
    }
}

/// <summary>
/// Operaciones del administrador de un grupo de empresas. Cada empresa sigue aislada (sus empleados, sedes y datos
/// no se mezclan); el grupo solo crea empresas, las suspende y ve indicadores consolidados.
/// </summary>
public interface IGroupService
{
    Task<Result<GroupOverviewDto>> OverviewAsync(CancellationToken ct);
    Task<Result<GroupCompanyDto>> CreateCompanyAsync(CreateCompanyCommand command, CancellationToken ct);
    Task<Result<GroupCompanyDto>> UpdateCompanyAsync(Guid companyId, UpdateCompanyCommand command, CancellationToken ct);
    Task<Result<GroupCompanyDto>> SetCompanyActiveAsync(Guid companyId, bool active, CancellationToken ct);
}
