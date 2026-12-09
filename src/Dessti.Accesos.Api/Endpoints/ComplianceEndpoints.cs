using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Audit;
using Dessti.Accesos.Application.Branding;
using Dessti.Accesos.Application.Compliance;
using Dessti.Accesos.Application.Incidences;
using Dessti.Accesos.Domain.Attendance;

namespace Dessti.Accesos.Api.Endpoints;

public sealed record ReviewIncidenceRequest(string? Comment);

/// <summary>Incidencias, cumplimiento LFT, integridad, expediente, prenómina, rol de turnos, kioscos, equipos y auditoría.</summary>
internal static class ComplianceEndpoints
{
    public static void MapCompliance(this IEndpointRouteBuilder app)
    {
        MapIncidences(app);
        MapComplianceReports(app);
        MapShifts(app);
        MapKiosks(app);

        app.MapPost("/api/devices/{id:guid}/approve", async (Guid id, DeviceHandlers handler, CancellationToken ct) =>
                (await handler.SetApprovalAsync(id, true, ct)).ToHttp())
            .WithTags("Dispositivos").RequireAuthorization("TenantUser", "Manager");
        app.MapPost("/api/devices/{id:guid}/block", async (Guid id, DeviceHandlers handler, CancellationToken ct) =>
                (await handler.SetApprovalAsync(id, false, ct)).ToHttp())
            .WithTags("Dispositivos").RequireAuthorization("TenantUser", "Manager");

        var security = app.MapGroup("/api/branding/security").WithTags("Parámetros").RequireAuthorization("TenantUser", "AdminOnly");
        security.MapGet("/", async (BrandingHandlers handler, CancellationToken ct) => (await handler.GetSecurityAsync(ct)).ToHttp());
        security.MapPut("/", async (SecuritySettingsDto request, BrandingHandlers handler, CancellationToken ct) =>
            (await handler.UpdateSecurityAsync(request, ct)).ToHttp());

        app.MapGet("/api/audit", async (
                string? entity,
                DateTimeOffset? from,
                DateTimeOffset? to,
                int? page,
                int? pageSize,
                AuditHandlers handler,
                CancellationToken ct) =>
                (await handler.ListAsync(entity, from, to, page ?? 1, pageSize ?? 50, ct)).ToHttp())
            .WithTags("Auditoría").RequireAuthorization("TenantUser", "AdminOnly");
    }

    private static void MapIncidences(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/incidences").WithTags("Incidencias").RequireAuthorization("TenantUser");

        group.MapGet("/", async (
            Guid? employeeId,
            IncidenceStatus? status,
            IncidenceType? type,
            DateOnly? from,
            DateOnly? to,
            bool? toReview,
            int? page,
            int? pageSize,
            IncidenceHandlers handler,
            CancellationToken ct) =>
            (await handler.ListAsync(new IncidenceQuery(employeeId, status, type, from, to, toReview ?? false, page ?? 1, pageSize ?? 50), ct)).ToHttp());

        group.MapPost("/", async (CreateIncidenceCommand command, IncidenceHandlers handler, CancellationToken ct) =>
            (await handler.CreateAsync(command, ct)).ToHttp(dto => Results.Created($"/api/incidences/{dto.Id}", dto)));

        group.MapPost("/{id:guid}/approve", async (Guid id, ReviewIncidenceRequest? request, IncidenceHandlers handler, CancellationToken ct) =>
            (await handler.ApproveAsync(id, request?.Comment, ct)).ToHttp()).RequireAuthorization("Manager");

        group.MapPost("/{id:guid}/reject", async (Guid id, ReviewIncidenceRequest? request, IncidenceHandlers handler, CancellationToken ct) =>
            (await handler.RejectAsync(id, request?.Comment, ct)).ToHttp()).RequireAuthorization("Manager");

        group.MapPost("/{id:guid}/cancel", async (Guid id, IncidenceHandlers handler, CancellationToken ct) =>
            (await handler.CancelAsync(id, ct)).ToHttp());

        group.MapGet("/pending-count", async (IncidenceHandlers handler, CancellationToken ct) =>
            Results.Ok(new { count = await handler.PendingToReviewAsync(ct) }));

        group.MapGet("/vacation-balance", async (Guid? employeeId, IncidenceHandlers handler, CancellationToken ct) =>
            (await handler.VacationBalanceAsync(employeeId, ct)).ToHttp());
    }

    private static void MapComplianceReports(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/compliance").WithTags("Cumplimiento").RequireAuthorization("TenantUser");

        // Jornada semanal LFT. El alcance lo decide el caso de uso: el empleado solo se ve a sí mismo.
        group.MapGet("/weekly", async (DateOnly? date, Guid? employeeId, ComplianceHandler handler, TimeProvider clock, CancellationToken ct) =>
            (await handler.WeekAsync(date ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), employeeId, ct)).ToHttp());

        group.MapGet("/integrity", async (DateOnly from, DateOnly to, IntegrityService handler, CancellationToken ct) =>
            (await handler.VerifyAsync(from, to, ct)).ToHttp()).RequireAuthorization("AdminOnly");

        group.MapGet("/dossier.zip", async (Guid employeeId, DateOnly from, DateOnly to, ComplianceExports exports, CancellationToken ct) =>
        {
            var file = await exports.DossierAsync(employeeId, from, to, ct);
            return file.IsSuccess
                ? Results.File(file.Value.Content, file.Value.ContentType, file.Value.FileName)
                : file.Error!.ToProblem();
        });

        group.MapGet("/payroll.xlsx", async (DateOnly from, DateOnly to, ComplianceExports exports, CancellationToken ct) =>
        {
            var file = await exports.PayrollAsync(from, to, ct);
            return file.IsSuccess
                ? Results.File(file.Value.Content, file.Value.ContentType, file.Value.FileName)
                : file.Error!.ToProblem();
        }).RequireAuthorization("Manager");
    }

    private static void MapShifts(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/shifts").WithTags("Rol de turnos").RequireAuthorization("TenantUser", "Manager");

        group.MapGet("/", async (DateOnly from, DateOnly to, ShiftHandlers handler, CancellationToken ct) =>
            (await handler.ListAsync(from, to, ct)).ToHttp());

        group.MapPost("/", async (SetShiftsCommand command, ShiftHandlers handler, CancellationToken ct) =>
            (await handler.SetAsync(command, ct)).ToHttp());
    }

    private static void MapKiosks(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/kiosks").WithTags("Kioscos").RequireAuthorization("TenantUser", "AdminOnly");

        admin.MapGet("/", async (KioskHandlers handler, CancellationToken ct) => Results.Ok(await handler.ListAsync(ct)));
        admin.MapPost("/", async (CreateKioskCommand command, KioskHandlers handler, CancellationToken ct) =>
            (await handler.CreateAsync(command, ct)).ToHttp());
        admin.MapPost("/{id:guid}/pair", async (Guid id, KioskHandlers handler, CancellationToken ct) =>
            (await handler.RepairAsync(id, ct)).ToHttp());
        admin.MapPost("/{id:guid}/activate", async (Guid id, KioskHandlers handler, CancellationToken ct) =>
            (await handler.SetActiveAsync(id, true, ct)).ToHttp());
        admin.MapPost("/{id:guid}/deactivate", async (Guid id, KioskHandlers handler, CancellationToken ct) =>
            (await handler.SetActiveAsync(id, false, ct)).ToHttp());

        // El empleado abrió el enlace del QR: se valida para mostrarle en qué kiosco va a registrar.
        app.MapGet("/api/kiosks/check", async (string? code, KioskHandlers handler, CancellationToken ct) =>
                Results.Ok(await handler.CheckAsync(code, ct)))
            .WithTags("Kioscos").RequireAuthorization("TenantUser");

        // Pantalla de la tableta: sin usuario, autenticada con su token en un encabezado (nunca en la URL).
        app.MapGet("/api/kiosk/display", async (HttpRequest request, IKioskDisplayService display, CancellationToken ct) =>
            {
                var token = request.Headers["X-Kiosk-Token"].ToString();
                if (token.Length is 0 or > 200)
                {
                    return Results.Problem("Falta el token del kiosco.", statusCode: StatusCodes.Status401Unauthorized);
                }

                var result = await display.DisplayAsync(token, ct);
                return result.ToHttp(dto =>
                {
                    request.HttpContext.Response.Headers.CacheControl = "no-store";
                    return Results.Ok(dto);
                });
            })
            .WithTags("Kioscos")
            .AllowAnonymous()
            .RequireRateLimiting("kiosk");
    }
}
