using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Domain.Access;
using Microsoft.AspNetCore.Mvc;

namespace Dessti.Accesos.Api.Endpoints;

public sealed record ReviewSelfieRequest(FaceReview Review);

/// <summary>Imagen en base64 dentro de un JSON: lo usa la app móvil (más fiable que multipart desde el teléfono).</summary>
public sealed record Base64ImageRequest(string? ImageBase64, bool? Consent, bool? Liveness);

/// <summary>Selfie de verificación de la app: enrolamiento (cada 90 días), selfie por movimiento y revisión por el responsable.</summary>
internal static class FaceEndpoints
{
    public static void MapFace(this IEndpointRouteBuilder app)
    {
        var face = app.MapGroup("/api/face").WithTags("Verificación facial").RequireAuthorization("TenantUser");

        face.MapGet("/status", async (FaceHandlers handler, CancellationToken ct) =>
            (await handler.StatusAsync(ct)).ToHttp());

        // El consentimiento viaja en la consulta (?consent=true) junto con el archivo.
        face.MapPost("/enroll", async (IFormFile file, [FromQuery] bool consent, FaceHandlers handler, CancellationToken ct) =>
        {
            if (file.Length > FaceHandlers.MaxUploadBytes)
            {
                return Results.Problem(title: "La imagen debe pesar como máximo 5 MB.", statusCode: StatusCodes.Status400BadRequest);
            }

            return (await handler.EnrollAsync(await ReadAsync(file, ct), consent, ct)).ToHttp();
        }).DisableAntiforgery();

        face.MapPost("/enroll/base64", async (Base64ImageRequest request, FaceHandlers handler, CancellationToken ct) =>
            TryDecode(request.ImageBase64, out var bytes)
                ? (await handler.EnrollAsync(bytes, request.Consent == true, ct)).ToHttp()
                : Results.Problem(title: "La imagen no es válida.", statusCode: StatusCodes.Status400BadRequest));

        // Selfie de referencia de un empleado: la ve quien lo tiene en su alcance.
        face.MapGet("/enrollments/{employeeId:guid}/image", async (Guid employeeId, FaceHandlers handler, CancellationToken ct) =>
            Image(await handler.GetEnrollmentImageAsync(employeeId, ct)));

        var selfies = app.MapGroup("/api/selfies").WithTags("Verificación facial").RequireAuthorization("TenantUser");

        selfies.MapPost("/", async (IFormFile file, [FromQuery] bool? liveness, FaceHandlers handler, CancellationToken ct) =>
        {
            if (file.Length > FaceHandlers.MaxUploadBytes)
            {
                return Results.Problem(title: "La imagen debe pesar como máximo 5 MB.", statusCode: StatusCodes.Status400BadRequest);
            }

            return (await handler.UploadSelfieAsync(await ReadAsync(file, ct), liveness, ct)).ToHttp();
        }).DisableAntiforgery();

        selfies.MapPost("/base64", async (Base64ImageRequest request, FaceHandlers handler, CancellationToken ct) =>
            TryDecode(request.ImageBase64, out var bytes)
                ? (await handler.UploadSelfieAsync(bytes, request.Liveness, ct)).ToHttp()
                : Results.Problem(title: "La imagen no es válida.", statusCode: StatusCodes.Status400BadRequest));

        selfies.MapGet("/{id:guid}/image", async (Guid id, FaceHandlers handler, CancellationToken ct) =>
            Image(await handler.GetSelfieImageAsync(id, ct)));

        selfies.MapGet("/movement/{movementId:guid}", async (Guid movementId, FaceHandlers handler, CancellationToken ct) =>
            await handler.GetMovementSelfieInfoAsync(movementId, ct) is { } info ? Results.Ok(info) : Results.NotFound());

        // El identificador es el del movimiento tal como lo ve el historial (registro o intento rechazado).
        selfies.MapGet("/movement/{movementId:guid}/image", async (Guid movementId, FaceHandlers handler, CancellationToken ct) =>
            Image(await handler.GetMovementSelfieAsync(movementId, ct)));

        selfies.MapPut("/{id:guid}/review", async (Guid id, ReviewSelfieRequest request, FaceHandlers handler, CancellationToken ct) =>
            (await handler.ReviewAsync(id, request.Review, ct)).ToHttp()).RequireAuthorization("Manager");
    }

    private static bool TryDecode(string? text, out byte[] bytes)
    {
        bytes = [];
        // 8 millones de caracteres en base64 son ~6 MB: el mismo tope que el archivo.
        if (string.IsNullOrWhiteSpace(text) || text.Length > 8_000_000)
        {
            return false;
        }

        var comma = text.IndexOf(',');
        var data = text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0 ? text[(comma + 1)..] : text;
        try
        {
            bytes = Convert.FromBase64String(data);
            return bytes.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static async Task<byte[]> ReadAsync(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    /// <summary>Imágenes con datos personales: nunca se guardan en caché compartida ni en el navegador.</summary>
    private static IResult Image(FaceImage? image) =>
        image is null ? Results.NotFound() : new NoStoreFileResult(image.Content, image.ContentType);

    private sealed class NoStoreFileResult(byte[] content, string contentType) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.CacheControl = "private, no-store";
            httpContext.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(content, contentType).ExecuteAsync(httpContext);
        }
    }
}
