namespace Dessti.Accesos.Domain.Employees;

public enum WorkZoneKind
{
    Office,
    Home,
}

/// <summary>Geocerca que aplica a un empleado un día concreto.</summary>
/// <param name="Strict">Si es verdadero, fuera del radio no se permite registrar.</param>
public sealed record WorkZone(WorkZoneKind Kind, string Name, string? Address, double Latitude, double Longitude, int RadiusMeters, bool Strict)
{
    public double DistanceTo(double latitude, double longitude) =>
        Services.GeoMath.DistanceMeters(Latitude, Longitude, latitude, longitude);

    public bool Contains(double latitude, double longitude) => DistanceTo(latitude, longitude) <= RadiusMeters;

    /// <summary>
    /// Resuelve la zona del día según la modalidad semanal:
    ///   Oficina → la sede asignada (estricta si la sede lo exige).
    ///   Casa    → el domicilio, siempre estricto: el home office solo cuenta desde casa.
    ///   Libre   → sin geocerca (null).
    /// Sin sede o sin domicilio configurado no hay zona y el registro no se restringe por ubicación.
    /// </summary>
    public static WorkZone? Resolve(Employee employee, WorkSite? site, DayOfWeek day) => employee.WorkWeek.For(day) switch
    {
        WorkMode.Home when employee.Home is { } home =>
            new WorkZone(WorkZoneKind.Home, "Tu domicilio (home office)", home.Address, home.Latitude, home.Longitude, home.RadiusMeters, Strict: true),
        WorkMode.Office when site is { IsActive: true } =>
            new WorkZone(WorkZoneKind.Office, site.Name, site.Address, site.Latitude, site.Longitude, site.RadiusMeters, site.RequireInside),
        _ => null,
    };
}
