using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Branding;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Application.Reporting;
using Dessti.Accesos.Application.Sites;
using Dessti.Accesos.Domain.Access;
using FluentValidation;

namespace Dessti.Accesos.Api.Endpoints;

public sealed record RegisterAccessRequest(
    Guid? EmployeeId,
    AccessKind Kind,
    DateTimeOffset? OccurredAtUtc,
    double? Latitude,
    double? Longitude,
    AccessSource? Source,
    double? AccuracyMeters = null,
    string? KioskCode = null,
    bool? LocationMocked = null,
    Guid? SelfieId = null);

/// <summary>
/// Endpoints de cada empresa. Todos exigen un usuario que pertenezca a una empresa ("TenantUser");
/// el super administrador no tiene acceso a datos operativos de las empresas.
/// </summary>
internal static class BusinessEndpoints
{
    public static void MapBusiness(this IEndpointRouteBuilder app)
    {
        MapAccess(app);
        MapEmployees(app);
        MapEmployeePhotos(app);
        MapPushDevices(app);
        app.MapFace();
        MapAttendance(app);
        MapSites(app);
        app.MapCompliance();
    }

    private static void MapAccess(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/access").WithTags("Accesos").RequireAuthorization("TenantUser");

        group.MapGet("/today", async (Guid? employeeId, TodayAccessHandler handler, CancellationToken ct) =>
            (await handler.HandleAsync(employeeId, ct)).ToHttp());

        // Historial de accesos (bitácora): aceptados y rechazados, paginado. El alcance lo decide el caso de uso.
        group.MapGet("/history", async (
            Guid? employeeId,
            DateOnly from,
            DateOnly to,
            AccessKind? kind,
            MovementOutcome? outcome,
            int? page,
            int? pageSize,
            string? q,
            AccessHistoryHandler handler,
            CancellationToken ct) =>
            (await handler.HandleAsync(new AccessHistoryQuery(employeeId, from, to, kind, outcome, page ?? 1, pageSize ?? 50, q), ct)).ToHttp());

        // Hoja por persona y día (vista para equipos grandes): agrupada y paginada en la base.
        group.MapGet("/history/sheet", async (
            Guid? employeeId,
            DateOnly from,
            DateOnly to,
            int? page,
            int? pageSize,
            string? q,
            bool? onlyIssues,
            AccessHistoryHandler handler,
            CancellationToken ct) =>
            (await handler.SheetAsync(new AccessHistoryQuery(employeeId, from, to, null, null, page ?? 1, pageSize ?? 50, q, onlyIssues ?? false), ct)).ToHttp());

        group.MapGet("/history.xlsx", async (
            Guid? employeeId,
            DateOnly from,
            DateOnly to,
            AccessKind? kind,
            MovementOutcome? outcome,
            string? q,
            AccessHistoryHandler handler,
            IReportGenerator reports,
            CancellationToken ct) =>
        {
            var data = await handler.BuildExportAsync(new AccessHistoryQuery(employeeId, from, to, kind, outcome, Search: q), ct);
            if (data.IsFailure)
            {
                return data.Error!.ToProblem();
            }

            var file = reports.AccessHistoryExcel(data.Value);
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        group.MapPost("/", async (
            RegisterAccessRequest request,
            IValidator<RegisterAccessCommand> validator,
            RegisterAccessHandler handler,
            ICurrentUser user,
            CancellationToken ct) =>
        {
            var employeeId = request.EmployeeId ?? user.EmployeeId;
            if (employeeId is null)
            {
                return Results.Problem("Indica el empleado: tu usuario no está asociado a uno.", statusCode: StatusCodes.Status400BadRequest);
            }

            var command = new RegisterAccessCommand(
                employeeId.Value,
                request.Kind,
                request.OccurredAtUtc,
                request.Latitude,
                request.Longitude,
                request.Source ?? AccessSource.Web,
                request.AccuracyMeters,
                request.KioskCode,
                request.LocationMocked ?? false,
                request.SelfieId);

            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            var result = await handler.HandleAsync(command, ct);
            return result.ToHttp(dto => Results.Created($"/api/access/{dto.Id}", dto));
        });
    }

    private static void MapEmployees(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/employees").WithTags("Empleados").RequireAuthorization("TenantUser", "Manager");

        group.MapGet("/", async (
            string? q,
            bool? active,
            int? page,
            int? pageSize,
            ListEmployeesHandler handler,
            CancellationToken ct) =>
            Results.Ok(await handler.HandleAsync(q, active, page ?? 1, pageSize ?? 25, ct)));
        // El administrador y el supervisor consultan; solo el administrador crea, edita y da de baja.

        group.MapPost("/", async (
            CreateEmployeeCommand command,
            IValidator<CreateEmployeeCommand> validator,
            CreateEmployeeHandler handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            var result = await handler.HandleAsync(command, ct);
            return result.ToHttp(dto => Results.Created($"/api/employees/{dto.Id}", dto));
        }).RequireAuthorization("AdminOnly");

        group.MapPut("/{id:guid}", async (
            Guid id,
            UpdateEmployeeCommand command,
            IValidator<UpdateEmployeeCommand> validator,
            EmployeeAdminHandlers handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await handler.UpdateAsync(id, command, ct)).ToHttp();
        }).RequireAuthorization("AdminOnly");

        group.MapPost("/{id:guid}/terminate", async (Guid id, TerminateEmployeeRequest request, EmployeeAdminHandlers handler, CancellationToken ct) =>
            (await handler.TerminateAsync(id, request.Date, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        group.MapPost("/{id:guid}/reactivate", async (Guid id, EmployeeAdminHandlers handler, CancellationToken ct) =>
            (await handler.ReactivateAsync(id, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        // Acceso al sistema: dar cuenta, cambiar rol y restablecer contraseña (solo administrador).
        group.MapPost("/{id:guid}/access", async (Guid id, EmployeeAccessHandlers handler, CancellationToken ct) =>
            (await handler.GrantAccessAsync(id, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        group.MapPut("/{id:guid}/role", async (
            Guid id,
            SetEmployeeRoleCommand command,
            IValidator<SetEmployeeRoleCommand> validator,
            EmployeeAccessHandlers handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await handler.SetRoleAsync(id, command, ct)).ToHttp();
        }).RequireAuthorization("AdminOnly");

        group.MapPost("/{id:guid}/reset-password", async (Guid id, EmployeeAccessHandlers handler, CancellationToken ct) =>
            (await handler.ResetPasswordAsync(id, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        group.MapPost("/{id:guid}/unlock", async (Guid id, EmployeeAccessHandlers handler, CancellationToken ct) =>
            (await handler.UnlockAsync(id, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        // Suspender / reactivar el acceso sin dar de baja al empleado (pantalla de Dispositivos).
        group.MapPost("/{id:guid}/access/suspend", async (Guid id, EmployeeAccessHandlers handler, CancellationToken ct) =>
            (await handler.SuspendAccessAsync(id, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        group.MapPost("/{id:guid}/access/restore", async (Guid id, EmployeeAccessHandlers handler, CancellationToken ct) =>
            (await handler.RestoreAccessAsync(id, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        // Modalidad de trabajo: oficina / casa / libre por día y domicilio para home office.
        group.MapGet("/{id:guid}/work-modality", async (Guid id, WorkModalityHandlers handler, CancellationToken ct) =>
            (await handler.GetAsync(id, ct)).ToHttp());

        group.MapPut("/{id:guid}/work-modality", async (
            Guid id,
            UpdateWorkModalityCommand command,
            IValidator<UpdateWorkModalityCommand> validator,
            WorkModalityHandlers handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await handler.UpdateAsync(id, command, ct)).ToHttp();
        }).RequireAuthorization("AdminOnly");

        app.MapGroup("/api/devices").WithTags("Dispositivos").RequireAuthorization("TenantUser", "Manager")
            .MapGet("/", async (string? q, DeviceHandlers handler, CancellationToken ct) => Results.Ok(await handler.ListAsync(q, ct)));
    }

    private static void MapAttendance(IEndpointRouteBuilder app)
    {
        var attendance = app.MapGroup("/api/attendance").WithTags("Asistencia").RequireAuthorization("TenantUser");

        attendance.MapGet("/", async (
            Guid? employeeId,
            DateOnly from,
            DateOnly to,
            AttendanceReportHandler handler,
            CancellationToken ct) =>
            (await handler.HandleAsync(employeeId, from, to, ct)).ToHttp());

        // Resumen del equipo para el inicio del administrador y del supervisor (hoy, mes, tendencia y alertas).
        attendance.MapGet("/team-overview", async (TeamOverviewHandler handler, CancellationToken ct) =>
            (await handler.HandleAsync(ct)).ToHttp()).RequireAuthorization("Manager");

        var policies = app.MapGroup("/api/policies").WithTags("Políticas").RequireAuthorization("TenantUser", "Manager");

        policies.MapGet("/", async (PolicyHandlers handler, CancellationToken ct) => Results.Ok(await handler.ListAsync(ct)));

        policies.MapPost("/", async (
            CreatePolicyCommand command,
            IValidator<CreatePolicyCommand> validator,
            PolicyHandlers handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            var result = await handler.CreateAsync(command, ct);
            return result.ToHttp(dto => Results.Created($"/api/policies/{dto.Id}", dto));
        }).RequireAuthorization("AdminOnly");

        var holidays = app.MapGroup("/api/holidays").WithTags("Días festivos").RequireAuthorization("TenantUser", "Manager");

        holidays.MapGet("/", async (int? year, HolidayHandlers handler, TimeProvider clock, CancellationToken ct) =>
            Results.Ok(await handler.ListAsync(year ?? clock.GetUtcNow().Year, ct)));

        holidays.MapPost("/", async (
            CreateHolidayCommand command,
            IValidator<CreateHolidayCommand> validator,
            HolidayHandlers handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            var result = await handler.CreateAsync(command, ct);
            return result.ToHttp(dto => Results.Created($"/api/holidays/{dto.Id}", dto));
        }).RequireAuthorization("AdminOnly");

        holidays.MapPost("/{id:guid}/activate", async (Guid id, HolidayHandlers handler, CancellationToken ct) =>
            (await handler.SetActiveAsync(id, active: true, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        holidays.MapPost("/{id:guid}/deactivate", async (Guid id, HolidayHandlers handler, CancellationToken ct) =>
            (await handler.SetActiveAsync(id, active: false, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        policies.MapPut("/{id:guid}", async (
            Guid id,
            CreatePolicyCommand command,
            IValidator<CreatePolicyCommand> validator,
            PolicyHandlers handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await handler.UpdateAsync(id, command, ct)).ToHttp();
        }).RequireAuthorization("AdminOnly");

        // Indicadores por empleado, departamento o equipo (administrador: toda la empresa; supervisor: su equipo).
        attendance.MapGet("/analytics", async (
            DateOnly from,
            DateOnly to,
            AnalyticsGroupBy? groupBy,
            AttendanceAnalyticsHandler handler,
            CancellationToken ct) =>
            (await handler.HandleAsync(from, to, groupBy ?? AnalyticsGroupBy.Employee, ct)).ToHttp())
            .RequireAuthorization("Manager");

        // Reportes en PDF nativo y Excel, con el mismo filtro que la consulta.
        attendance.MapGet("/report.pdf", async (Guid? employeeId, DateOnly from, DateOnly to, AttendanceReportHandler handler, IReportGenerator reports, CancellationToken ct) =>
        {
            var data = await handler.BuildExportAsync(employeeId, from, to, ct);
            if (data.IsFailure)
            {
                return data.Error!.ToProblem();
            }

            var file = reports.AttendancePdf(data.Value);
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        attendance.MapGet("/report.xlsx", async (Guid? employeeId, DateOnly from, DateOnly to, AttendanceReportHandler handler, IReportGenerator reports, CancellationToken ct) =>
        {
            var data = await handler.BuildExportAsync(employeeId, from, to, ct);
            if (data.IsFailure)
            {
                return data.Error!.ToProblem();
            }

            var file = reports.AttendanceExcel(data.Value);
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        MapImport(app);
        MapBranding(app);
    }

    private static void MapBranding(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/branding").WithTags("Identidad visual").RequireAuthorization("TenantUser");

        group.MapGet("/", async (BrandingHandlers handler, CancellationToken ct) => (await handler.GetAsync(ct)).ToHttp());

        group.MapPut("/", async (
            UpdateBrandingCommand command,
            IValidator<UpdateBrandingCommand> validator,
            BrandingHandlers handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await handler.UpdateColorsAsync(command, ct)).ToHttp();
        }).RequireAuthorization("AdminOnly");

        // El logo se sirve con ETag: el navegador lo reutiliza hasta que cambia.
        group.MapGet("/logo", async (HttpContext http, BrandingHandlers handler, CancellationToken ct) =>
        {
            var logo = await handler.GetLogoAsync(ct);
            if (logo is null)
            {
                return Results.NotFound();
            }

            var etag = new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{logo.ETag}\"");
            http.Response.Headers.CacheControl = "private, max-age=86400";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(logo.Content, logo.ContentType, entityTag: etag);
        });

        group.MapPut("/logo", async (IFormFile file, BrandingHandlers handler, CancellationToken ct) =>
        {
            if (file.Length > Dessti.Accesos.Domain.Tenants.TenantLogo.MaxBytes)
            {
                return Results.Problem(title: "El logo debe pesar como máximo 512 KB.", statusCode: StatusCodes.Status400BadRequest);
            }

            await using var stream = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            return (await handler.UploadLogoAsync(buffer.ToArray(), ct)).ToHttp();
        }).RequireAuthorization("AdminOnly").DisableAntiforgery();

        group.MapDelete("/logo", async (BrandingHandlers handler, CancellationToken ct) =>
            (await handler.RemoveLogoAsync(ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        // Textos propios de la empresa en los correos (bienvenida, contraseña temporal, baja de acceso).
        group.MapGet("/emails", async (BrandingHandlers handler, CancellationToken ct) => (await handler.GetEmailTextsAsync(ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        group.MapPut("/emails", async (EmailTextsDto command, IValidator<EmailTextsDto> validator, BrandingHandlers handler, CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await handler.UpdateEmailTextsAsync(command, ct)).ToHttp();
        }).RequireAuthorization("AdminOnly");
    }

    /// <summary>Foto de perfil: la ve quien tiene el empleado en su alcance; la cambia el administrador o el propio empleado.</summary>
    private static void MapEmployeePhotos(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/employees/{id:guid}/photo").WithTags("Empleados").RequireAuthorization("TenantUser");

        // Se sirve con ETag y caché privada: el navegador la reutiliza hasta que la versión (en la URL) cambia.
        group.MapGet("/", async (Guid id, HttpContext http, EmployeePhotoHandlers handler, CancellationToken ct) =>
        {
            var photo = await handler.GetAsync(id, ct);
            if (photo is null)
            {
                return Results.NotFound();
            }

            var etag = new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{photo.ETag}\"");
            http.Response.Headers.CacheControl = "private, max-age=86400";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(photo.Content, photo.ContentType, entityTag: etag);
        });

        group.MapPut("/", async (Guid id, IFormFile file, EmployeePhotoHandlers handler, CancellationToken ct) =>
        {
            if (file.Length > EmployeePhotoHandlers.MaxUploadBytes)
            {
                return Results.Problem(title: "La foto debe pesar como máximo 5 MB.", statusCode: StatusCodes.Status400BadRequest);
            }

            await using var stream = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            return (await handler.UploadAsync(id, buffer.ToArray(), ct)).ToHttp();
        }).DisableAntiforgery();

        group.MapDelete("/", async (Guid id, EmployeePhotoHandlers handler, CancellationToken ct) =>
            (await handler.RemoveAsync(id, ct)).ToHttp());
    }

    /// <summary>Teléfonos que reciben notificaciones push: cada usuario registra y da de baja los suyos.</summary>
    private static void MapPushDevices(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/push-devices").WithTags("Notificaciones").RequireAuthorization("TenantUser");

        group.MapPost("/", async (Dessti.Accesos.Application.Notifications.RegisterPushDeviceCommand command, Dessti.Accesos.Application.Notifications.PushDeviceHandlers handler, CancellationToken ct) =>
            (await handler.RegisterAsync(command, ct)).ToHttp());

        group.MapPost("/unregister", async (Dessti.Accesos.Application.Notifications.UnregisterPushDeviceCommand command, Dessti.Accesos.Application.Notifications.PushDeviceHandlers handler, CancellationToken ct) =>
            (await handler.UnregisterAsync(command, ct)).ToHttp());
    }

    private static void MapImport(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/employees/import").WithTags("Empleados").RequireAuthorization("AdminOnly");

        group.MapGet("/template", (ImportEmployeesHandler handler) =>
        {
            var file = handler.Template();
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        group.MapPost("/", async (IFormFile file, ImportEmployeesHandler handler, CancellationToken ct) =>
        {
            if (file.Length == 0)
            {
                return Results.Problem(title: "El archivo está vacío.", statusCode: StatusCodes.Status400BadRequest);
            }

            if (file.Length > 5 * 1024 * 1024)
            {
                return Results.Problem(title: "El archivo supera el tamaño máximo de 5 MB.", statusCode: StatusCodes.Status400BadRequest);
            }

            await using var stream = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            buffer.Position = 0;

            return (await handler.HandleAsync(buffer, ct)).ToHttp();
        }).DisableAntiforgery();

        // Carga masiva de entradas y salidas del personal.
        var accesses = app.MapGroup("/api/attendance/import").WithTags("Asistencia").RequireAuthorization("AdminOnly");

        accesses.MapGet("/template", (ImportAccessesHandler handler) =>
        {
            var file = handler.Template();
            return Results.File(file.Content, file.ContentType, file.FileName);
        });

        accesses.MapPost("/", async (IFormFile file, ImportAccessesHandler handler, CancellationToken ct) =>
        {
            if (file.Length == 0)
            {
                return Results.Problem(title: "El archivo está vacío.", statusCode: StatusCodes.Status400BadRequest);
            }

            if (file.Length > 5 * 1024 * 1024)
            {
                return Results.Problem(title: "El archivo supera el tamaño máximo de 5 MB.", statusCode: StatusCodes.Status400BadRequest);
            }

            await using var stream = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            buffer.Position = 0;
            return (await handler.HandleAsync(buffer, ct)).ToHttp();
        }).DisableAntiforgery();
    }

    private static void MapSites(IEndpointRouteBuilder app)
    {
        var sites = app.MapGroup("/api/sites").WithTags("Sedes").RequireAuthorization("TenantUser", "Manager");

        sites.MapGet("/", async (WorkSiteHandlers handler, CancellationToken ct) => Results.Ok(await handler.ListAsync(ct)));

        sites.MapPost("/", async (
            CreateWorkSiteCommand command,
            IValidator<CreateWorkSiteCommand> validator,
            WorkSiteHandlers handler,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            var result = await handler.CreateAsync(command, ct);
            return result.ToHttp(dto => Results.Created($"/api/sites/{dto.Id}", dto));
        }).RequireAuthorization("AdminOnly");

        sites.MapPost("/{id:guid}/activate", async (Guid id, WorkSiteHandlers handler, CancellationToken ct) =>
            (await handler.SetActiveAsync(id, active: true, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");

        sites.MapPost("/{id:guid}/deactivate", async (Guid id, WorkSiteHandlers handler, CancellationToken ct) =>
            (await handler.SetActiveAsync(id, active: false, ct)).ToHttp())
            .RequireAuthorization("AdminOnly");
    }
}
