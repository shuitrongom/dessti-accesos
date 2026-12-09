using System.Security.Cryptography;
using System.Text;
using Dessti.Accesos.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Dessti.Accesos.Infrastructure.Security;

public sealed class IntegrityOptions
{
    public const string SectionName = "Integrity";

    /// <summary>
    /// Llave HMAC en Base64 (32 bytes o más). Va en secretos o variables de entorno, nunca en la base ni en el repositorio.
    /// Si se pierde, los registros firmados con ella ya no se podrán verificar: respáldala junto con la base.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Solo en desarrollo: si no hay llave, se deriva de la de los tokens para que el entorno local funcione.</summary>
    public string? DevelopmentFallbackSecret { get; set; }

    internal byte[] ResolveKey()
    {
        if (!string.IsNullOrWhiteSpace(Key))
        {
            var bytes = Convert.FromBase64String(Key);
            return bytes.Length >= 32 ? bytes : throw new InvalidOperationException("Integrity:Key debe tener al menos 32 bytes (Base64).");
        }

        if (DevelopmentFallbackSecret is { Length: >= 32 } fallback)
        {
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(fallback), 32, info: Encoding.UTF8.GetBytes("dessti-integrity-dev-v1"));
        }

        throw new InvalidOperationException("Falta Integrity:Key (32 bytes en Base64). Genera una y guárdala en los secretos del servidor.");
    }
}

/// <summary>HMAC-SHA256 en hexadecimal. La comparación es de tiempo constante.</summary>
internal sealed class IntegritySigner(IOptions<IntegrityOptions> options) : IIntegritySigner
{
    private readonly byte[] _key = options.Value.ResolveKey();

    public string Sign(string canonicalContent) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(canonicalContent)));

    public bool Verify(string canonicalContent, string signature) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(canonicalContent)), Encoding.ASCII.GetBytes(signature));
}
