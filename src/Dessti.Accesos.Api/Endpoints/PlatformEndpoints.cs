using Dessti.Accesos.Application.Branding;
using Dessti.Accesos.Application.Platform;
using FluentValidation;

namespace Dessti.Accesos.Api.Endpoints;

internal static class PlatformEndpoints
{
    public static void MapPlatform(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/platform").WithTags("Plataforma").RequireAuthorization("SuperAdmin");

        group.MapGet("/overview", async (IPlatformService platform, CancellationToken ct) =>
            (await platform.OverviewAsync(ct)).ToHttp());

        group.MapGet("/tenants", async (IPlatformService platform, CancellationToken ct) =>
            (await platform.ListTenantsAsync(ct)).ToHttp());

        group.MapPost("/tenants", async (
            CreateTenantCommand command,
            IValidator<CreateTenantCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            var result = await platform.CreateTenantAsync(command, ct);
            return result.ToHttp(row => Results.Created($"/api/platform/tenants/{row.Id}", row));
        });

        group.MapPut("/tenants/{id:guid}", async (
            Guid id,
            UpdateTenantCommand command,
            IValidator<UpdateTenantCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await platform.UpdateTenantAsync(id, command, ct)).ToHttp();
        });

        group.MapPost("/tenants/{id:guid}/billing", async (
            Guid id,
            ChangeBillingCommand command,
            IValidator<ChangeBillingCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await platform.ChangeBillingAsync(id, command, ct)).ToHttp();
        });

        group.MapGet("/tenants/{id:guid}/billing", async (Guid id, IPlatformService platform, CancellationToken ct) =>
            (await platform.BillingHistoryAsync(id, ct)).ToHttp());

        group.MapPost("/tenants/{id:guid}/suspend", async (Guid id, IPlatformService platform, CancellationToken ct) =>
            (await platform.SetActiveAsync(id, active: false, ct)).ToHttp());

        group.MapPost("/tenants/{id:guid}/activate", async (Guid id, IPlatformService platform, CancellationToken ct) =>
            (await platform.SetActiveAsync(id, active: true, ct)).ToHttp());

        group.MapGet("/tenants/{id:guid}/payments", async (Guid id, IPlatformService platform, CancellationToken ct) =>
            (await platform.StatementAsync(id, ct)).ToHttp());

        group.MapPost("/tenants/{id:guid}/payments", async (
            Guid id,
            RecordPaymentCommand command,
            IValidator<RecordPaymentCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await platform.RecordPaymentAsync(id, command, ct)).ToHttp());

        group.MapPost("/payments/{id:guid}/void", async (
            Guid id,
            VoidPaymentCommand command,
            IValidator<VoidPaymentCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await platform.VoidPaymentAsync(id, command, ct)).ToHttp());

        group.MapPost("/tenants/{id:guid}/charges", async (
            Guid id,
            RecordChargeCommand command,
            IValidator<RecordChargeCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await platform.RecordChargeAsync(id, command, ct)).ToHttp());

        group.MapPost("/charges/{id:guid}/void", async (
            Guid id,
            VoidPaymentCommand command,
            IValidator<VoidPaymentCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await platform.VoidChargeAsync(id, command, ct)).ToHttp());

        // Soporte: administradores de la empresa (o del grupo y sus empresas), desbloqueo y contraseña temporal.
        group.MapGet("/tenants/{id:guid}/admins", async (Guid id, IPlatformService platform, CancellationToken ct) =>
            (await platform.ListAdminsAsync(id, ct)).ToHttp());

        group.MapPost("/tenants/{id:guid}/admins/{userId:guid}/unlock", async (Guid id, Guid userId, IPlatformService platform, CancellationToken ct) =>
            (await platform.UnlockAdminAsync(id, userId, ct)).ToHttp());

        group.MapPost("/tenants/{id:guid}/admins/{userId:guid}/reset-password", async (Guid id, Guid userId, IPlatformService platform, CancellationToken ct) =>
            (await platform.ResetAdminPasswordAsync(id, userId, ct)).ToHttp());

        group.MapPut("/tenants/{id:guid}/plan", async (
            Guid id,
            SetPlanCommand command,
            IValidator<SetPlanCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await platform.SetPlanAsync(id, command, ct)).ToHttp());

        group.MapPut("/tenants/{id:guid}/subscription", async (
            Guid id,
            SetSubscriptionCommand command,
            IValidator<SetSubscriptionCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await platform.SetSubscriptionAsync(id, command, ct)).ToHttp());

        group.MapPut("/tenants/{id:guid}/company-limit", async (
            Guid id,
            SetCompanyLimitCommand command,
            IValidator<SetCompanyLimitCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await platform.SetCompanyLimitAsync(id, command, ct)).ToHttp());

        group.MapGet("/announcements", async (IPlatformService platform, CancellationToken ct) =>
            (await platform.ListAnnouncementsAsync(ct)).ToHttp());

        group.MapPost("/announcements", async (
            CreateAnnouncementCommand command,
            IValidator<CreateAnnouncementCommand> validator,
            IPlatformService platform,
            CancellationToken ct) =>
            await validator.CheckAsync(command, ct) ?? (await platform.CreateAnnouncementAsync(command, ct)).ToHttp());

        group.MapPost("/announcements/{id:guid}/archive", async (Guid id, IPlatformService platform, CancellationToken ct) =>
            (await platform.ArchiveAnnouncementAsync(id, ct)).ToHttp());

        group.MapGet("/alerts", async (IPlatformService platform, CancellationToken ct) =>
            (await platform.AlertsAsync(ct)).ToHttp());

        // Anuncios vigentes para cualquier usuario de empresa (no requiere ser super administrador).
        app.MapGet("/api/announcements", async (IAnnouncementFeed feed, CancellationToken ct) => Results.Ok(await feed.ListActiveAsync(ct)))
            .WithTags("Plataforma")
            .RequireAuthorization();

        // Vigencia de la suscripción de la empresa del usuario (el super administrador no tiene empresa).
        app.MapGet("/api/subscription", async (BrandingHandlers handler, CancellationToken ct) => (await handler.GetSubscriptionAsync(ct)).ToHttp())
            .WithTags("Plataforma")
            .RequireAuthorization();

        group.MapGet("/activity", async (IPlatformService platform, CancellationToken ct) =>
            (await platform.ActivityAsync(ct)).ToHttp());

        group.MapGet("/audit", async (int? take, IPlatformService platform, CancellationToken ct) =>
            (await platform.AuditAsync(take ?? 100, ct)).ToHttp());

        group.MapGet("/health", async (IPlatformService platform, CancellationToken ct) =>
            (await platform.HealthAsync(ct)).ToHttp());
    }
}
