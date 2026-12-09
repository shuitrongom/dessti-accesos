using System.Globalization;
using System.Text.Json;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Dessti.Accesos.Infrastructure.Geocoding;

public sealed class GeocodingOptions
{
    public const string SectionName = "Geocoding";

    /// <summary>Servicio compatible con la API de Photon (OpenStreetMap). Puede apuntar a una instancia propia.</summary>
    public string BaseUrl { get; set; } = "https://photon.komoot.io/";

    public int MaxResults { get; set; } = 6;
}

/// <summary>
/// Búsqueda de direcciones con Photon (datos de OpenStreetMap). Gratuito, sin llave, con uso razonable.
/// Las respuestas se guardan en memoria unos minutos para no repetir consultas idénticas.
/// </summary>
internal sealed class PhotonGeocodingService(
    HttpClient http,
    IMemoryCache cache,
    Microsoft.Extensions.Options.IOptions<GeocodingOptions> options,
    ILogger<PhotonGeocodingService> logger) : IGeocodingService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(15);

    private static readonly Error Unavailable = Error.Unavailable(
        "geo.unavailable",
        "No se pudo consultar el servicio de direcciones. Puedes ubicar la sede moviendo el mapa.");

    public async Task<Result<IReadOnlyList<PlaceDto>>> SearchAsync(string query, CancellationToken ct)
    {
        var normalized = query.Trim();
        if (normalized.Length is < 3 or > 120)
        {
            return new Error("geo.query_invalid", "Escribe entre 3 y 120 caracteres para buscar.");
        }

        var key = "geo:s:" + normalized.ToLowerInvariant();
        if (cache.TryGetValue(key, out IReadOnlyList<PlaceDto>? cached) && cached is not null)
        {
            return Result<IReadOnlyList<PlaceDto>>.Success(cached);
        }

        var url = $"api/?q={Uri.EscapeDataString(normalized)}&limit={options.Value.MaxResults}";
        var places = await FetchAsync(url, ct);
        if (places is null)
        {
            return Unavailable;
        }

        cache.Set(key, places, CacheTtl);
        return Result<IReadOnlyList<PlaceDto>>.Success(places);
    }

    public async Task<Result<PlaceDto?>> ReverseAsync(double latitude, double longitude, CancellationToken ct)
    {
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180 || double.IsNaN(latitude) || double.IsNaN(longitude))
        {
            return new Error("geo.coordinates_invalid", "Las coordenadas no son válidas.");
        }

        // Se redondea a ~1 m para aprovechar la caché cuando el pin se mueve muy poco.
        var lat = Math.Round(latitude, 5);
        var lon = Math.Round(longitude, 5);
        var key = FormattableString.Invariant($"geo:r:{lat}:{lon}");
        if (cache.TryGetValue(key, out PlaceDto? cached))
        {
            return Result<PlaceDto?>.Success(cached);
        }

        var url = FormattableString.Invariant($"reverse?lon={lon}&lat={lat}&limit=1");
        var places = await FetchAsync(url, ct);
        if (places is null)
        {
            return Unavailable;
        }

        var place = places.Count > 0 ? places[0] : null;
        cache.Set(key, place, CacheTtl);
        return Result<PlaceDto?>.Success(place);
    }

    private async Task<List<PlaceDto>?> FetchAsync(string relativeUrl, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(relativeUrl, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("El servicio de direcciones respondió {Status}.", (int)response.StatusCode);
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return Parse(document.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "No se pudo consultar el servicio de direcciones.");
            return null;
        }
    }

    private static List<PlaceDto> Parse(JsonElement root)
    {
        var places = new List<PlaceDto>();
        if (!root.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
        {
            return places;
        }

        foreach (var feature in features.EnumerateArray())
        {
            if (!feature.TryGetProperty("geometry", out var geometry)
                || !geometry.TryGetProperty("coordinates", out var coordinates)
                || coordinates.ValueKind != JsonValueKind.Array
                || coordinates.GetArrayLength() < 2)
            {
                continue;
            }

            var lon = coordinates[0].GetDouble();
            var lat = coordinates[1].GetDouble();
            var properties = feature.TryGetProperty("properties", out var p) ? p : default;
            var label = BuildLabel(properties);
            if (label.Length > 0)
            {
                places.Add(new PlaceDto(label, lat, lon));
            }
        }

        return places;
    }

    private static string BuildLabel(JsonElement properties)
    {
        if (properties.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        string? Text(string name) =>
            properties.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
                ? value.GetString()!.Trim()
                : null;

        var street = Text("street");
        var number = Text("housenumber");
        var streetLine = street is null ? null : number is null ? street : string.Create(CultureInfo.InvariantCulture, $"{street} {number}");

        var parts = new[] { Text("name"), streetLine, Text("district"), Text("city") ?? Text("county"), Text("state"), Text("country") }
            .Where(part => part is not null)
            .Select(part => part!)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        return string.Join(", ", parts);
    }
}
