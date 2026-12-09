using Dessti.Accesos.Application.Abstractions;

namespace Dessti.Accesos.Api.Endpoints;

internal static class GeoEndpoints
{
    public static void MapGeo(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/geo")
            .WithTags("Mapas")
            .RequireAuthorization("TenantUser", "AdminOnly")
            .RequireRateLimiting("geo");

        group.MapGet("/search", async (string q, IGeocodingService geocoding, CancellationToken ct) =>
            (await geocoding.SearchAsync(q, ct)).ToHttp());

        group.MapGet("/reverse", async (double lat, double lon, IGeocodingService geocoding, CancellationToken ct) =>
        {
            var result = await geocoding.ReverseAsync(lat, lon, ct);
            return result.ToHttp(place => place is null ? Results.NoContent() : Results.Ok(place));
        });
    }
}
