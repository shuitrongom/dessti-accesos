using Dessti.Accesos.Application.Hr;
using Dessti.Accesos.Domain.Hr;

namespace Dessti.Accesos.Api.Endpoints;

/// <summary>Recursos Humanos: expediente, documentos, movimientos, listas de ingreso/salida, capacitación y comunicados.</summary>
internal static class HrEndpoints
{
    public static void MapHr(this IEndpointRouteBuilder app)
    {
        // Administración de RH: solo administradores de la empresa.
        var hr = app.MapGroup("/api/hr").WithTags("Recursos Humanos").RequireAuthorization("TenantUser", "AdminOnly");

        hr.MapGet("/dashboard", async (IHrService service, CancellationToken ct) => (await service.DashboardAsync(ct)).ToHttp());
        hr.MapGet("/employees/{id:guid}", async (Guid id, IHrService service, CancellationToken ct) => (await service.FileAsync(id, ct)).ToHttp());
        hr.MapPut("/employees/{id:guid}/profile", async (Guid id, SaveProfileCommand command, IHrService service, CancellationToken ct) =>
            (await service.SaveProfileAsync(id, command, ct)).ToHttp());

        hr.MapPost("/employees/{id:guid}/documents", async (
            Guid id,
            IFormFile file,
            [Microsoft.AspNetCore.Mvc.FromForm] DocumentType type,
            [Microsoft.AspNetCore.Mvc.FromForm] DateOnly? expiresOn,
            [Microsoft.AspNetCore.Mvc.FromForm] string? notes,
            IHrService service,
            CancellationToken ct) =>
        {
            if (file.Length > EmployeeDocument.MaxBytes)
            {
                return new Dessti.Accesos.Domain.Common.Error("hr.document_too_large", "El archivo pesa más de 5 MB.").ToProblem();
            }

            using var memory = new MemoryStream();
            await file.CopyToAsync(memory, ct);
            return (await service.UploadDocumentAsync(id, type, file.FileName, file.ContentType, memory.ToArray(), expiresOn, notes, ct)).ToHttp();
        }).DisableAntiforgery();

        hr.MapDelete("/documents/{id:guid}", async (Guid id, IHrService service, CancellationToken ct) => (await service.DeleteDocumentAsync(id, ct)).ToHttp());
        hr.MapPost("/employees/{id:guid}/movements", async (Guid id, AddMovementCommand command, IHrService service, CancellationToken ct) =>
            (await service.AddMovementAsync(id, command, ct)).ToHttp());
        hr.MapPost("/employees/{id:guid}/terminate", async (Guid id, TerminateCommand command, IHrService service, CancellationToken ct) =>
            (await service.TerminateAsync(id, command, ct)).ToHttp());
        hr.MapPost("/employees/{id:guid}/checklist/{kind}", async (Guid id, ChecklistKind kind, IHrService service, CancellationToken ct) =>
            (await service.StartChecklistAsync(id, kind, ct)).ToHttp());
        hr.MapPost("/employees/{id:guid}/checklist", async (Guid id, AddChecklistTaskCommand command, IHrService service, CancellationToken ct) =>
            (await service.AddChecklistTaskAsync(id, command, ct)).ToHttp());
        hr.MapPut("/checklist/{id:guid}", async (Guid id, TaskDoneRequest request, IHrService service, CancellationToken ct) =>
            (await service.SetTaskDoneAsync(id, request.Done, ct)).ToHttp());
        hr.MapPost("/employees/{id:guid}/trainings", async (Guid id, AddTrainingCommand command, IHrService service, CancellationToken ct) =>
            (await service.AddTrainingAsync(id, command, ct)).ToHttp());
        hr.MapDelete("/trainings/{id:guid}", async (Guid id, IHrService service, CancellationToken ct) => (await service.DeleteTrainingAsync(id, ct)).ToHttp());
        hr.MapPost("/communications", async (CreateCommunicationCommand command, IHrService service, CancellationToken ct) =>
            (await service.CreateCommunicationAsync(command, ct)).ToHttp());
        hr.MapPost("/communications/{id:guid}/archive", async (Guid id, IHrService service, CancellationToken ct) =>
            (await service.ArchiveCommunicationAsync(id, ct)).ToHttp());

        hr.MapPost("/employees/{id:guid}/ine", async (Guid id, SubmitIneCommand command, IHrService service, CancellationToken ct) =>
            (await service.SubmitIneAsync(id, command, ct)).ToHttp());
        hr.MapGet("/employees/{id:guid}/ine", async (Guid id, IHrService service, CancellationToken ct) => (await service.CurrentIneAsync(id, ct)).ToHttp());
        hr.MapPost("/ine/{id:guid}/review", async (Guid id, ReviewIneCommand command, IHrService service, CancellationToken ct) =>
            (await service.ReviewIneAsync(id, command, ct)).ToHttp());

        hr.MapPost("/surveys", async (CreateSurveyCommand command, IHrService service, CancellationToken ct) => (await service.CreateSurveyAsync(command, ct)).ToHttp());
        hr.MapPost("/surveys/{id:guid}/close", async (Guid id, IHrService service, CancellationToken ct) => (await service.CloseSurveyAsync(id, ct)).ToHttp());
        hr.MapGet("/surveys/{id:guid}/results", async (Guid id, IHrService service, CancellationToken ct) => (await service.SurveyResultsAsync(id, ct)).ToHttp());

        // Portal del empleado y lectura de comunicados: cualquier usuario de la empresa.
        var me = app.MapGroup("/api/hr").WithTags("Recursos Humanos").RequireAuthorization("TenantUser");
        me.MapGet("/me", async (IHrService service, CancellationToken ct) => (await service.MyFileAsync(ct)).ToHttp());
        me.MapGet("/communications", async (IHrService service, CancellationToken ct) => (await service.CommunicationsAsync(ct)).ToHttp());
        me.MapPost("/communications/{id:guid}/ack", async (Guid id, IHrService service, CancellationToken ct) => (await service.AcknowledgeAsync(id, ct)).ToHttp());
        me.MapPost("/me/ine", async (SubmitIneCommand command, IHrService service, CancellationToken ct) => (await service.SubmitIneAsync(null, command, ct)).ToHttp());
        me.MapGet("/me/ine", async (IHrService service, CancellationToken ct) => (await service.CurrentIneAsync(null, ct)).ToHttp());
        me.MapGet("/surveys", async (IHrService service, CancellationToken ct) => (await service.SurveysAsync(ct)).ToHttp());
        me.MapGet("/surveys/{id:guid}", async (Guid id, IHrService service, CancellationToken ct) => (await service.SurveyFormAsync(id, ct)).ToHttp());
        me.MapPost("/surveys/{id:guid}/answers", async (Guid id, SubmitSurveyCommand command, IHrService service, CancellationToken ct) =>
            (await service.SubmitSurveyAsync(id, command, ct)).ToHttp());
        me.MapGet("/documents/{id:guid}", async (Guid id, IHrService service, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.DownloadDocumentAsync(id, ct);
            if (result.IsFailure)
            {
                return result.Error!.ToProblem();
            }

            http.Response.Headers.CacheControl = "private, no-store";
            return Results.File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
        });
    }
}

public sealed record TaskDoneRequest(bool Done);
