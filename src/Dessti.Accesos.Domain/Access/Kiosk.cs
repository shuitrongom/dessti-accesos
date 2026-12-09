using System.Security.Cryptography;
using System.Text;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Access;

/// <summary>
/// Kiosco de registro: una tableta en recepción muestra un código QR que cambia cada pocos segundos.
/// El empleado lo escanea con su celular; el código prueba que estaba físicamente frente al kiosco
/// sin depender del GPS. El secreto del código nunca sale del servidor.
/// </summary>
public sealed class Kiosk : TenantEntity
{
    /// <summary>Cada código vale una ventana de este tamaño.</summary>
    public const int SlotSeconds = 20;

    /// <summary>Ventanas anteriores que se aceptan (el empleado tarda unos segundos en abrir el enlace).</summary>
    public const int GraceSlots = 2;

    public const int MaxNameLength = 100;

    private Kiosk()
    {
        Name = string.Empty;
        CodeSecret = string.Empty;
        DeviceTokenHash = string.Empty;
    }

    public string Name { get; private set; }

    /// <summary>Sede donde está el kiosco (los registros cuentan como dentro de su zona).</summary>
    public Guid? WorkSiteId { get; private set; }

    /// <summary>Llave HMAC de los códigos rotativos (32 bytes aleatorios, Base64). Solo la usa el servidor.</summary>
    public string CodeSecret { get; private set; }

    /// <summary>SHA-256 del token con el que la tableta pide sus códigos; el token en claro se muestra una sola vez.</summary>
    public string DeviceTokenHash { get; private set; }

    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? LastSeenUtc { get; private set; }

    /// <summary>Crea el kiosco y devuelve el token de vinculación de la tableta (en claro, una sola vez).</summary>
    public static Result<(Kiosk Kiosk, string DeviceToken)> Create(Guid tenantId, string name, Guid? workSiteId, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
        {
            return new Error("kiosk.name_invalid", $"El nombre del kiosco es obligatorio (hasta {MaxNameLength} caracteres).");
        }

        var kiosk = new Kiosk
        {
            TenantId = tenantId,
            Name = name.Trim(),
            WorkSiteId = workSiteId,
            CodeSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            CreatedAtUtc = nowUtc,
        };
        var token = kiosk.RotateDeviceToken();
        return (kiosk, token);
    }

    /// <summary>Genera un token nuevo para vincular (o volver a vincular) la tableta; el anterior deja de servir.</summary>
    public string RotateDeviceToken()
    {
        var secret = Base64Url(RandomNumberGenerator.GetBytes(32));
        var token = $"{TenantId:N}.{Id:N}.{secret}";
        DeviceTokenHash = Hash(token);
        return token;
    }

    public bool MatchesDeviceToken(string token) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(token)), Encoding.ASCII.GetBytes(DeviceTokenHash));

    public void Touch(DateTimeOffset nowUtc) => LastSeenUtc = nowUtc;

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    public static long SlotOf(DateTimeOffset utc) => utc.ToUnixTimeSeconds() / SlotSeconds;

    /// <summary>Código vigente: "{kiosco}.{ventana}.{firma}". La firma es HMAC-SHA256 truncado a 128 bits.</summary>
    public string CodeFor(long slot) => $"{Id:N}.{slot}.{Signature(slot)}";

    /// <summary>Valida un código escaneado: firma correcta y ventana vigente (o hasta dos anteriores).</summary>
    public bool Accepts(string code, DateTimeOffset nowUtc)
    {
        var parts = code.Split('.');
        if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "N", out var id) || id != Id || !long.TryParse(parts[1], out var slot))
        {
            return false;
        }

        var current = SlotOf(nowUtc);
        if (slot > current || slot < current - GraceSlots)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Signature(slot)), Encoding.ASCII.GetBytes(parts[2]));
    }

    /// <summary>Extrae el id del kiosco de un código sin validarlo (para encontrarlo en la base).</summary>
    public static Guid? KioskIdOf(string? code) =>
        code?.Split('.') is [var id, _, _] && Guid.TryParseExact(id, "N", out var parsed) ? parsed : null;

    private string Signature(long slot)
    {
        var mac = HMACSHA256.HashData(Convert.FromBase64String(CodeSecret), Encoding.UTF8.GetBytes($"{Id:N}|{slot}"));
        return Base64Url(mac.AsSpan(0, 16).ToArray());
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
