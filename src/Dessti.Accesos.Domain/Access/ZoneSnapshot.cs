using Dessti.Accesos.Domain.Employees;

namespace Dessti.Accesos.Domain.Access;

/// <summary>
/// Copia de la zona que aplicaba al empleado en el momento del registro o del intento (sede u hogar, centro y radio).
/// Se guarda junto al movimiento para que la evidencia no cambie si después se mueve la sede o el domicilio.
/// </summary>
public sealed record ZoneSnapshot(WorkZoneKind Kind, string Name, double Latitude, double Longitude, int RadiusMeters)
{
    public const int MaxNameLength = 150;

    public static ZoneSnapshot? From(WorkZone? zone)
    {
        if (zone is null)
        {
            return null;
        }

        // El nombre de la zona de casa está escrito para el empleado ("Tu domicilio"); la evidencia la leen otros.
        var name = zone.Kind == WorkZoneKind.Home ? "Domicilio del empleado (home office)" : zone.Name;
        return new ZoneSnapshot(zone.Kind, name.Length > MaxNameLength ? name[..MaxNameLength] : name, zone.Latitude, zone.Longitude, zone.RadiusMeters);
    }
}
