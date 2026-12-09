using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;

namespace Dessti.Accesos.Domain.Access;

public enum AccessKind
{
    CheckIn = 1,
    MealStart = 2,
    MealEnd = 3,
    CheckOut = 4,
}

public enum AccessSource
{
    Mobile = 1,
    Web = 2,
    Import = 3,

    /// <summary>Agregado al aprobar una incidencia de olvido de checada.</summary>
    Correction = 4,

    /// <summary>Registrado escaneando el código QR rotativo de un kiosco.</summary>
    Kiosk = 5,
}

/// <summary>Registro de acceso. Es inmutable: una vez creado no se modifica ni se elimina (trazabilidad).</summary>
public sealed class AccessEvent : TenantEntity
{
    private AccessEvent()
    {
    }

    public Guid EmployeeId { get; private set; }
    public AccessKind Kind { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }

    /// <summary>Null cuando no hay coordenadas o el empleado no tiene sede asignada.</summary>
    public bool? WithinGeofence { get; private set; }

    public Guid? DeviceId { get; private set; }
    public AccessSource Source { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }

    /// <summary>IP desde la que se hizo el registro (null en cargas masivas y registros anteriores a este dato).</summary>
    public string? IpAddress { get; private set; }

    /// <summary>
    /// True si lo registró el propio empleado; false si lo capturó un administrador o supervisor por él (o una carga masiva).
    /// Null en registros anteriores a este dato.
    /// </summary>
    public bool? SelfService { get; private set; }

    public const int MaxIpLength = 64;

    /// <summary>Precisión reportada por el GPS del equipo, en metros.</summary>
    public double? AccuracyMeters { get; private set; }

    /// <summary>Incidencia aprobada que originó este registro (olvido de checada).</summary>
    public Guid? IncidenceId { get; private set; }

    /// <summary>Kiosco cuyo código QR se escaneó para registrar.</summary>
    public Guid? KioskId { get; private set; }

    /// <summary>
    /// HMAC-SHA256 del contenido del registro con una llave que no vive en la base. Si alguien altera la fila
    /// directamente en la base, la firma deja de coincidir.
    /// </summary>
    public string? Signature { get; private set; }

    public void Sign(string signature) => Signature ??= signature;

    /// <summary>
    /// Zona que aplicaba al registrar (descriptiva, para mostrar el contexto en el mapa). No forma parte del
    /// contenido firmado: así los registros anteriores a este dato siguen verificándose igual.
    /// </summary>
    public WorkZoneKind? ZoneKind { get; private set; }
    public string? ZoneName { get; private set; }
    public double? ZoneLatitude { get; private set; }
    public double? ZoneLongitude { get; private set; }
    public int? ZoneRadiusMeters { get; private set; }

    /// <summary>Se fija una sola vez, antes de guardar (la base impide modificar registros guardados).</summary>
    public void RecordZone(ZoneSnapshot? zone)
    {
        if (zone is null || ZoneKind is not null)
        {
            return;
        }

        (ZoneKind, ZoneName, ZoneLatitude, ZoneLongitude, ZoneRadiusMeters) = (zone.Kind, zone.Name, zone.Latitude, zone.Longitude, zone.RadiusMeters);
    }

    /// <summary>PostgreSQL guarda microsegundos: se recorta igual al crear para que la firma se pueda verificar después.</summary>
    private static DateTimeOffset ToMicroseconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.UtcTicks - (utc.UtcTicks % 10), TimeSpan.Zero);
    }

    /// <summary>Contenido canónico que se firma: todos los datos que dan valor probatorio al registro.</summary>
    public string CanonicalContent() => string.Join(
        '|',
        "v1",
        Id.ToString("N"),
        TenantId.ToString("N"),
        EmployeeId.ToString("N"),
        Kind.ToString(),
        OccurredAtUtc.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture),
        RecordedAtUtc.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Source.ToString(),
        Latitude?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "-",
        Longitude?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "-",
        WithinGeofence?.ToString() ?? "-",
        DeviceId?.ToString("N") ?? "-",
        IpAddress ?? "-",
        SelfService?.ToString() ?? "-",
        IncidenceId?.ToString("N") ?? "-",
        KioskId?.ToString("N") ?? "-");

    public static AccessEvent Create(
        Guid tenantId,
        Guid employeeId,
        AccessKind kind,
        DateTimeOffset occurredAtUtc,
        DateTimeOffset recordedAtUtc,
        AccessSource source,
        double? latitude = null,
        double? longitude = null,
        bool? withinGeofence = null,
        Guid? deviceId = null,
        string? ipAddress = null,
        bool? selfService = null,
        double? accuracyMeters = null,
        Guid? incidenceId = null,
        Guid? kioskId = null) => new()
        {
            AccuracyMeters = accuracyMeters is { } accuracy && double.IsFinite(accuracy) && accuracy >= 0 ? Math.Round(accuracy, 1) : null,
            IncidenceId = incidenceId,
            KioskId = kioskId,
            IpAddress = ipAddress is { Length: > MaxIpLength } ip ? ip[..MaxIpLength] : ipAddress,
            SelfService = selfService,
            TenantId = tenantId,
            EmployeeId = employeeId,
            Kind = kind,
            OccurredAtUtc = ToMicroseconds(occurredAtUtc),
            RecordedAtUtc = ToMicroseconds(recordedAtUtc),
            Source = source,
            Latitude = latitude,
            Longitude = longitude,
            WithinGeofence = withinGeofence,
            DeviceId = deviceId,
        };
}
