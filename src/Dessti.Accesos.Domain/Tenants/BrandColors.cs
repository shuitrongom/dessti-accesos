using System.Globalization;

namespace Dessti.Accesos.Domain.Tenants;

/// <summary>
/// Reglas de color de la identidad de una empresa. El color principal se usa como fondo de botones y del
/// menú con texto blanco encima; el de acento resalta elementos sobre el principal. Se exige contraste
/// suficiente (WCAG 2.1) para que ninguna combinación deje la interfaz ilegible.
/// </summary>
public static class BrandColors
{
    /// <summary>Contraste mínimo de texto normal según WCAG AA.</summary>
    public const double MinTextContrast = 4.5;

    /// <summary>Contraste mínimo para elementos gráficos y texto grande según WCAG AA.</summary>
    public const double MinGraphicContrast = 3.0;

    public static bool IsHex(string? value) =>
        value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);

    /// <summary>Normaliza a mayúsculas (#RRGGBB) para guardar siempre el mismo formato.</summary>
    public static string Normalize(string value) => value.ToUpperInvariant();

    /// <summary>Luminancia relativa (0 negro, 1 blanco) según la fórmula de WCAG.</summary>
    public static double Luminance(string hex)
    {
        static double Channel(string hex, int start)
        {
            var c = int.Parse(hex.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(hex, 1)) + (0.7152 * Channel(hex, 3)) + (0.0722 * Channel(hex, 5));
    }

    public static double Contrast(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
