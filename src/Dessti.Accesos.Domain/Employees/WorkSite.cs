using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Domain.Employees;

/// <summary>Sede de trabajo con geocerca circular.</summary>
public sealed class WorkSite : TenantEntity
{
    public const int MinRadiusMeters = 2;
    public const int MaxRadiusMeters = 5000;
    public const int MaxAddressLength = 300;

    private WorkSite() => Name = string.Empty;

    public string Name { get; private set; }

    /// <summary>Dirección legible, obtenida al ubicar la sede en el mapa.</summary>
    public string? Address { get; private set; }

    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public int RadiusMeters { get; private set; }

    /// <summary>
    /// Modo estricto: si es verdadero, el empleado no puede registrar fuera del radio.
    /// Si es falso, el registro se guarda y se marca como fuera de sede.
    /// </summary>
    public bool RequireInside { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Result<WorkSite> Create(
        Guid tenantId,
        string name,
        double latitude,
        double longitude,
        int radiusMeters,
        string? address = null,
        bool requireInside = false)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new Error("worksite.name_required", "El nombre de la sede es obligatorio.");
        }

        if (latitude is < -90 or > 90 || longitude is < -180 or > 180 || double.IsNaN(latitude) || double.IsNaN(longitude))
        {
            return new Error("worksite.coordinates_invalid", "Las coordenadas no son válidas.");
        }

        if (radiusMeters is < MinRadiusMeters or > MaxRadiusMeters)
        {
            return new Error("worksite.radius_invalid", $"El radio debe estar entre {MinRadiusMeters} y {MaxRadiusMeters} metros.");
        }

        if (address is { Length: > MaxAddressLength })
        {
            return new Error("worksite.address_too_long", $"La dirección admite como máximo {MaxAddressLength} caracteres.");
        }

        return new WorkSite
        {
            TenantId = tenantId,
            Name = name.Trim(),
            Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim(),
            Latitude = latitude,
            Longitude = longitude,
            RadiusMeters = radiusMeters,
            RequireInside = requireInside,
        };
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    public double DistanceTo(double latitude, double longitude) =>
        GeoMath.DistanceMeters(Latitude, Longitude, latitude, longitude);

    public bool Contains(double latitude, double longitude) => DistanceTo(latitude, longitude) <= RadiusMeters;
}
