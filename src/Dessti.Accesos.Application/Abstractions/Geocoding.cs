using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Application.Abstractions;

/// <summary>Lugar encontrado al buscar una dirección o al ubicar un punto en el mapa.</summary>
public sealed record PlaceDto(string Label, double Latitude, double Longitude);

/// <summary>
/// Búsqueda de direcciones. Se atiende desde el servidor para poder cambiar de proveedor sin tocar la interfaz,
/// limitar el uso y no exponer claves si en el futuro se usa un servicio de pago.
/// </summary>
public interface IGeocodingService
{
    Task<Result<IReadOnlyList<PlaceDto>>> SearchAsync(string query, CancellationToken ct);

    Task<Result<PlaceDto?>> ReverseAsync(double latitude, double longitude, CancellationToken ct);
}
