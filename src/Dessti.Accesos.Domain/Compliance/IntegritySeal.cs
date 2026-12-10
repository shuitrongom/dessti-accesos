using System.Security.Cryptography;
using System.Text;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Compliance;

/// <summary>
/// Sello diario de integridad. Resume todos los registros de un día en una huella SHA-256 encadenada con la del
/// día anterior: si alguien borra, altera o agrega un registro con fecha pasada directamente en la base, la
/// verificación lo detecta. Las correcciones legítimas (incidencias aprobadas después del sello) se reportan aparte.
/// </summary>
public sealed class IntegritySeal : TenantEntity
{
    /// <summary>Huella inicial de la cadena de cada empresa.</summary>
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";

    private IntegritySeal()
    {
        Digest = string.Empty;
        PreviousDigest = string.Empty;
    }

    public DateOnly Date { get; private set; }
    public int EventCount { get; private set; }
    public string Digest { get; private set; }
    public string PreviousDigest { get; private set; }
    public DateTimeOffset SealedAtUtc { get; private set; }

    public static IntegritySeal Create(Guid tenantId, DateOnly date, IReadOnlyList<string> eventFingerprints, string previousDigest, DateTimeOffset nowUtc) => new()
    {
        TenantId = tenantId,
        Date = date,
        EventCount = eventFingerprints.Count,
        PreviousDigest = previousDigest,
        Digest = Compute(tenantId, date, eventFingerprints, previousDigest),
        SealedAtUtc = nowUtc,
    };

    /// <summary>
    /// SHA-256 de: empresa, fecha, huella anterior y la huella de cada registro (ordenadas por id para que el
    /// resultado no dependa del orden de lectura).
    /// </summary>
    public static string Compute(Guid tenantId, DateOnly date, IReadOnlyList<string> eventFingerprints, string previousDigest)
    {
        var builder = new StringBuilder()
            .Append("seal-v1|").Append(tenantId.ToString("N")).Append('|')
            .Append(date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
            .Append(previousDigest);
        foreach (var fingerprint in eventFingerprints.Order(StringComparer.Ordinal))
        {
            builder.Append('|').Append(fingerprint);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    public bool Matches(IReadOnlyList<string> eventFingerprints) =>
        string.Equals(Compute(TenantId, Date, eventFingerprints, PreviousDigest), Digest, StringComparison.Ordinal);
}

public enum ReminderKind
{
    /// <summary>"No has registrado tu entrada".</summary>
    MissingCheckIn = 1,

    /// <summary>Resumen semanal para administradores y supervisores.</summary>
    WeeklySummary = 2,

    /// <summary>Aviso a los administradores de que la suscripción de la empresa vence o venció.</summary>
    SubscriptionExpiry = 3,
}

/// <summary>Constancia de que un recordatorio ya se envió (evita duplicados aunque el proceso se reinicie).</summary>
public sealed class ReminderLog : TenantEntity
{
    private ReminderLog()
    {
    }

    /// <summary>Destinatario: el empleado (o el administrador / supervisor en el resumen semanal).</summary>
    public Guid EmployeeId { get; private set; }

    public DateOnly Date { get; private set; }
    public ReminderKind Kind { get; private set; }
    public DateTimeOffset SentAtUtc { get; private set; }

    public static ReminderLog Create(Guid tenantId, Guid employeeId, DateOnly date, ReminderKind kind, DateTimeOffset nowUtc) => new()
    {
        TenantId = tenantId,
        EmployeeId = employeeId,
        Date = date,
        Kind = kind,
        SentAtUtc = nowUtc,
    };
}
