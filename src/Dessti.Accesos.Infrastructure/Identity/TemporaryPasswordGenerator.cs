using System.Security.Cryptography;
using Dessti.Accesos.Application.Abstractions;

namespace Dessti.Accesos.Infrastructure.Identity;

/// <summary>
/// Genera contraseñas temporales con un generador criptográfico. Cumplen la política de Identity
/// (12+ caracteres, mayúscula, minúscula, dígito y símbolo) y evitan caracteres ambiguos (0/O, 1/l/I)
/// para que se puedan teclear sin error desde el correo.
/// </summary>
internal sealed class TemporaryPasswordGenerator : ITemporaryPasswordGenerator
{
    private const int Length = 14;
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!#$%&*+-=?@";
    private const string All = Upper + Lower + Digits + Symbols;

    public string Generate()
    {
        Span<char> chars = stackalloc char[Length];
        chars[0] = Pick(Upper);
        chars[1] = Pick(Lower);
        chars[2] = Pick(Digits);
        chars[3] = Pick(Symbols);
        for (var i = 4; i < Length; i++)
        {
            chars[i] = Pick(All);
        }

        // Mezcla Fisher-Yates para que las posiciones obligatorias no sean predecibles.
        for (var i = Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }

    private static char Pick(string alphabet) => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
}
