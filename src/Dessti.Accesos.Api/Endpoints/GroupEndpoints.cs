using Dessti.Accesos.Application.Groups;
using FluentValidation;

namespace Dessti.Accesos.Api.Endpoints;

/// <summary>Panel del administrador de un grupo de empresas.</summary>
internal static class GroupEndpoints
{
    public static void MapGroups(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/group").WithTags("Grupo de empresas").RequireAuthorization("GroupAdmin");

        group.MapGet("/overview", async (IGroupService groups, CancellationToken ct) => (await groups.OverviewAsync(ct)).ToHttp());

        group.MapPost("/companies", async (CreateCompanyCommand command, IValidator<CreateCompanyCommand> validator, IGroupService groups, CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await groups.CreateCompanyAsync(command, ct)).ToHttp());

        group.MapPut("/companies/{id:guid}", async (Guid id, UpdateCompanyCommand command, IValidator<UpdateCompanyCommand> validator, IGroupService groups, CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await groups.UpdateCompanyAsync(id, command, ct)).ToHttp());

        group.MapPost("/companies/{id:guid}/suspend", async (Guid id, IGroupService groups, CancellationToken ct) =>
            (await groups.SetCompanyActiveAsync(id, active: false, ct)).ToHttp());

        group.MapPost("/companies/{id:guid}/activate", async (Guid id, IGroupService groups, CancellationToken ct) =>
            (await groups.SetCompanyActiveAsync(id, active: true, ct)).ToHttp());
    }
}
