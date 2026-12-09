namespace Dessti.Accesos.Domain.Tenants;

/// <summary>
/// Logo de la empresa. Se guarda en la base (no en disco) para que viaje en los respaldos y funcione igual
/// con uno o varios servidores. Una fila por empresa.
/// </summary>
public sealed class TenantLogo
{
    public const int MaxBytes = 512 * 1024;

    private TenantLogo()
    {
        ContentType = string.Empty;
        Content = [];
    }

    public Guid TenantId { get; private set; }
    public string ContentType { get; private set; }
    public byte[] Content { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static TenantLogo Create(Guid tenantId, string contentType, byte[] content, DateTimeOffset nowUtc) => new()
    {
        TenantId = tenantId,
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

    /// <summary>
    /// Reconoce el formato por su firma binaria, no por la extensión ni por el tipo que declara el navegador.
    /// Solo PNG, JPEG y WebP: SVG queda fuera porque puede contener scripts.
    /// </summary>
    public static string? DetectImageType(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "image/png";
        }

        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (data.Length >= 12
            && data[..4].SequenceEqual("RIFF"u8)
            && data.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }
}
