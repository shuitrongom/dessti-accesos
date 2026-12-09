using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Employees;

/// <summary>
/// Foto del empleado. Se guarda en la base (no en disco) para que viaje en los respaldos y funcione igual con uno o
/// varios servidores. Siempre es una imagen ya normalizada por el servidor (cuadrada y sin metadatos), no el archivo original.
/// Una fila por empleado.
/// </summary>
public sealed class EmployeePhoto : TenantEntity
{
    /// <summary>Tope de la imagen ya normalizada (una foto de 512 px en JPEG pesa ~40-90 KB).</summary>
    public const int MaxBytes = 256 * 1024;

    private EmployeePhoto()
    {
        ContentType = string.Empty;
        Content = [];
    }

    public Guid EmployeeId { get; private set; }
    public string ContentType { get; private set; }
    public byte[] Content { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static EmployeePhoto Create(Guid tenantId, Guid employeeId, string contentType, byte[] content, DateTimeOffset nowUtc) => new()
    {
        TenantId = tenantId,
        EmployeeId = employeeId,
        ContentType = contentType,
        Content = content,
        UpdatedAtUtc = nowUtc,
    };

    public void Replace(string contentType, byte[] content, DateTimeOffset nowUtc)
    {
        ContentType = contentType;
        Content = content;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Marca de versión que viaja en la URL para que el navegador solo descargue la foto cuando cambia.</summary>
    public static string? VersionOf(DateTimeOffset? updatedAtUtc) =>
        updatedAtUtc is { } value ? value.UtcTicks.ToString("x", System.Globalization.CultureInfo.InvariantCulture) : null;
}
