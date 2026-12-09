using System.Security.Cryptography;
using System.Text;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;

namespace Dessti.Accesos.Domain.Access;

public enum DeviceKind
{
    /// <summary>Navegador de computadora.</summary>
    WebDesktop = 1,

    /// <summary>Navegador de celular o tableta.</summary>
    WebMobile = 2,

    /// <summary>App nativa (APK/IPA, fase 2).</summary>
    MobileApp = 3,
}

/// <summary>
/// Equipo desde el que un empleado registra su asistencia. Se identifica por la huella de su navegador
/// (agente de usuario); guarda la última IP y cuándo se usó. Sirve para auditar desde dónde se checa.
/// </summary>
public sealed class EmployeeDevice : TenantEntity
{
    public const int MaxUserAgentLength = 512;

    private EmployeeDevice()
    {
        Fingerprint = string.Empty;
        Platform = string.Empty;
        Browser = string.Empty;
        UserAgent = string.Empty;
    }

    public Guid EmployeeId { get; private set; }

    /// <summary>SHA-256 del agente de usuario normalizado: identifica el equipo sin guardar datos sensibles extra.</summary>
    public string Fingerprint { get; private set; }

    public DeviceKind Kind { get; private set; }
    public string Platform { get; private set; }
    public string Browser { get; private set; }
    public string? Model { get; private set; }
    public string UserAgent { get; private set; }
    public string? LastIpAddress { get; private set; }
    public DateTimeOffset FirstSeenUtc { get; private set; }
    public DateTimeOffset LastSeenUtc { get; private set; }
    public int UseCount { get; private set; }

    /// <summary>Autorización del equipo. Solo importa si la empresa exige equipos autorizados.</summary>
    public DeviceApproval Approval { get; private set; } = DeviceApproval.Approved;

    public DateTimeOffset? ApprovalChangedAtUtc { get; private set; }

    public bool IsApproved => Approval == DeviceApproval.Approved;

    public void MarkPending() => Approval = DeviceApproval.Pending;

    public void Approve(DateTimeOffset nowUtc)
    {
        Approval = DeviceApproval.Approved;
        ApprovalChangedAtUtc = nowUtc;
    }

    public void Block(DateTimeOffset nowUtc)
    {
        Approval = DeviceApproval.Blocked;
        ApprovalChangedAtUtc = nowUtc;
    }

    public static EmployeeDevice Register(Guid tenantId, Guid employeeId, DeviceInfo info, string? ipAddress, DateTimeOffset nowUtc) => new()
    {
        TenantId = tenantId,
        EmployeeId = employeeId,
        Fingerprint = info.Fingerprint,
        Kind = info.Kind,
        Platform = info.Platform,
        Browser = info.Browser,
        Model = info.Model,
        UserAgent = info.UserAgent,
        LastIpAddress = ipAddress,
        FirstSeenUtc = nowUtc,
        LastSeenUtc = nowUtc,
        UseCount = 1,
    };

    public void Touch(string? ipAddress, DateTimeOffset nowUtc)
    {
        LastIpAddress = ipAddress;
        LastSeenUtc = nowUtc;
        UseCount++;
    }
}

public enum DeviceApproval
{
    Approved = 0,
    Pending = 1,
    Blocked = 2,
}

/// <summary>Datos del equipo deducidos del agente de usuario del navegador.</summary>
public sealed record DeviceInfo(string Fingerprint, DeviceKind Kind, string Platform, string Browser, string? Model, string UserAgent)
{
    /// <summary>
    /// Interpreta el agente de usuario. Es orientativo (el navegador puede declarar lo que quiera), pero suficiente
    /// para que el administrador vea "Chrome en Windows" o "Safari en iPhone".
    /// </summary>
    public static DeviceInfo Parse(string? userAgent)
    {
        var ua = (userAgent ?? string.Empty).Trim();
        if (ua.Length > EmployeeDevice.MaxUserAgentLength)
        {
            ua = ua[..EmployeeDevice.MaxUserAgentLength];
        }

        if (ua.StartsWith(AppUserAgentPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ParseApp(ua);
        }

        string platform;
        string? model = null;
        var mobile = false;

        if (Has(ua, "iPhone"))
        {
            platform = "iOS";
            model = "iPhone";
            mobile = true;
        }
        else if (Has(ua, "iPad"))
        {
            platform = "iPadOS";
            model = "iPad";
            mobile = true;
        }
        else if (Has(ua, "Android"))
        {
            platform = "Android";
            model = AndroidModel(ua);
            mobile = true;
        }
        else if (Has(ua, "Windows"))
        {
            platform = "Windows";
        }
        else if (Has(ua, "Mac OS X") || Has(ua, "Macintosh"))
        {
            platform = "macOS";
        }
        else if (Has(ua, "Linux"))
        {
            platform = "Linux";
        }
        else
        {
            platform = "Desconocido";
        }

        // El orden importa: Edge y Samsung también dicen "Chrome"; Chrome también dice "Safari".
        var browser =
            Has(ua, "Edg/") || Has(ua, "EdgA/") || Has(ua, "EdgiOS/") ? "Edge"
            : Has(ua, "SamsungBrowser/") ? "Samsung Internet"
            : Has(ua, "OPR/") ? "Opera"
            : Has(ua, "Firefox/") || Has(ua, "FxiOS/") ? "Firefox"
            : Has(ua, "CriOS/") || Has(ua, "Chrome/") ? "Chrome"
            : Has(ua, "Safari/") ? "Safari"
            : "Navegador";

        var kind = mobile || Has(ua, "Mobile") ? DeviceKind.WebMobile : DeviceKind.WebDesktop;
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ua.ToUpperInvariant())));
        return new DeviceInfo(fingerprint, kind, platform, browser, model, ua);
    }

    /// <summary>Prefijo que usa la app nativa en su agente de usuario.</summary>
    public const string AppUserAgentPrefix = "DesstiAccesosApp/";

    /// <summary>Versión de la app indicada en su agente de usuario ("DesstiAccesosApp/1.1.0 (...)").</summary>
    public static bool TryGetAppVersion(string? userAgent, out Version version)
    {
        version = new Version(0, 0);
        var ua = (userAgent ?? string.Empty).Trim();
        if (!ua.StartsWith(AppUserAgentPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = ua[AppUserAgentPrefix.Length..];
        var end = rest.IndexOf(' ');
        return Version.TryParse(end < 0 ? rest : rest[..end], out version!);
    }

    /// <summary>
    /// App nativa: "DesstiAccesosApp/1.0.0 (iOS 18.2; iPhone 15 Pro; id=3f9c...)". El identificador de instalación
    /// hace que el equipo sea el mismo aunque la app se actualice (el agente de usuario cambia con la versión).
    /// </summary>
    private static DeviceInfo ParseApp(string ua)
    {
        var open = ua.IndexOf('(');
        var close = open < 0 ? -1 : ua.IndexOf(')', open);
        var parts = open >= 0 && close > open
            ? ua[(open + 1)..close].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : [];

        var versionEnd = ua.IndexOf(' ');
        var version = (versionEnd < 0 ? ua[AppUserAgentPrefix.Length..] : ua[AppUserAgentPrefix.Length..versionEnd]).Trim();
        var platform = parts.Length > 0 ? parts[0] : "Desconocido";
        var model = parts.Length > 1 ? parts[1] : null;
        var installation = parts.FirstOrDefault(p => p.StartsWith("id=", StringComparison.OrdinalIgnoreCase));
        var key = installation is { Length: > 3 } ? "APP|" + installation.ToUpperInvariant() : "APP|" + ua.ToUpperInvariant();
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return new DeviceInfo(fingerprint, DeviceKind.MobileApp, platform, $"App Dess-TI {version}".Trim(), model, ua);
    }

    private static bool Has(string ua, string token) => ua.Contains(token, StringComparison.OrdinalIgnoreCase);

    /// <summary>"Linux; Android 14; SM-S918B Build/..." → "SM-S918B".</summary>
    private static string? AndroidModel(string ua)
    {
        var start = ua.IndexOf("Android", StringComparison.OrdinalIgnoreCase);
        var close = start < 0 ? -1 : ua.IndexOf(')', start);
        if (close < 0)
        {
            return null;
        }

        var parts = ua[start..close].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        var candidate = parts[^1];
        var build = candidate.IndexOf(" Build", StringComparison.OrdinalIgnoreCase);
        candidate = (build > 0 ? candidate[..build] : candidate).Trim();

        // Android reciente oculta el modelo y envía "K": no aporta información.
        return candidate.Length is 0 or 1 || candidate.StartsWith("Android", StringComparison.OrdinalIgnoreCase) ? null : candidate;
    }
}

/// <summary>Motivo por el que se rechazó un intento de registro.</summary>
public enum AccessRejection
{
    OutsideGeofence = 1,
    LocationRequired = 2,
    InvalidSequence = 3,

    /// <summary>El GPS reportó una precisión peor que la permitida para la zona.</summary>
    LowAccuracy = 4,

    /// <summary>La empresa exige equipos autorizados y este aún no lo está.</summary>
    UnapprovedDevice = 5,

    /// <summary>Código QR de kiosco vencido, alterado o de otra sede.</summary>
    InvalidKioskCode = 6,

    /// <summary>El sistema operativo del teléfono avisó que la ubicación es simulada (GPS falso).</summary>
    MockedLocation = 7,

    /// <summary>La app no envió una selfie vigente (o la de referencia venció) para registrar el movimiento.</summary>
    SelfieRequired = 8,
}

/// <summary>Intento de registro rechazado (fuera de geocerca, sin ubicación, secuencia inválida). Base de los "intentos" del reporte.</summary>
public sealed class AccessAttempt : TenantEntity
{
    private AccessAttempt()
    {
    }

    public Guid EmployeeId { get; private set; }
    public AccessKind Kind { get; private set; }
    public AccessRejection Reason { get; private set; }
    public DateTimeOffset AttemptedAtUtc { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public int? DistanceMeters { get; private set; }
    public string? IpAddress { get; private set; }
    public double? AccuracyMeters { get; private set; }

    public void SetAccuracy(double? accuracyMeters) =>
        AccuracyMeters = accuracyMeters is { } a && double.IsFinite(a) && a >= 0 ? Math.Round(a, 1) : null;

    /// <summary>Equipo desde el que se intentó (null si se rechazó antes de identificarlo).</summary>
    public Guid? DeviceId { get; private set; }

    /// <summary>Zona que le aplicaba al intentar: permite ver en el mapa desde dónde quiso registrar y qué tan lejos estaba.</summary>
    public WorkZoneKind? ZoneKind { get; private set; }
    public string? ZoneName { get; private set; }
    public double? ZoneLatitude { get; private set; }
    public double? ZoneLongitude { get; private set; }
    public int? ZoneRadiusMeters { get; private set; }

    public void RecordContext(Guid? deviceId, ZoneSnapshot? zone)
    {
        DeviceId ??= deviceId;
        if (zone is not null && ZoneKind is null)
        {
            (ZoneKind, ZoneName, ZoneLatitude, ZoneLongitude, ZoneRadiusMeters) = (zone.Kind, zone.Name, zone.Latitude, zone.Longitude, zone.RadiusMeters);
        }
    }

    public static AccessAttempt Create(
        Guid tenantId,
        Guid employeeId,
        AccessKind kind,
        AccessRejection reason,
        DateTimeOffset attemptedAtUtc,
        double? latitude,
        double? longitude,
        int? distanceMeters,
        string? ipAddress) => new()
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            Kind = kind,
            Reason = reason,
            AttemptedAtUtc = attemptedAtUtc,
            Latitude = latitude,
            Longitude = longitude,
            DistanceMeters = distanceMeters,
            IpAddress = ipAddress,
        };
}
