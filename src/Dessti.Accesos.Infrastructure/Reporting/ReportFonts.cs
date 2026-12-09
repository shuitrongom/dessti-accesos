using System.Reflection;
using SkiaSharp;

namespace Dessti.Accesos.Infrastructure.Reporting;

/// <summary>
/// Tipografía Inter incrustada en el ensamblado. Se carga una sola vez por proceso y se comparte entre reportes:
/// así el documento se ve idéntico en cualquier servidor, tenga o no fuentes instaladas.
/// </summary>
internal static class ReportFonts
{
    private static readonly Lazy<SKTypeface> RegularFace = new(() => Load("Inter-Regular.ttf"));
    private static readonly Lazy<SKTypeface> MediumFace = new(() => Load("Inter-Medium.ttf"));
    private static readonly Lazy<SKTypeface> SemiBoldFace = new(() => Load("Inter-SemiBold.ttf"));
    private static readonly Lazy<SKTypeface> BoldFace = new(() => Load("Inter-Bold.ttf"));

    public static SKTypeface Regular => RegularFace.Value;
    public static SKTypeface Medium => MediumFace.Value;
    public static SKTypeface SemiBold => SemiBoldFace.Value;
    public static SKTypeface Bold => BoldFace.Value;

    private static SKTypeface Load(string fileName)
    {
        var name = $"Dessti.Fonts.{fileName}";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"No se encontró la fuente incrustada '{name}'.");

        // Se copia a memoria nativa: la tipografía conserva su propia referencia a los datos.
        using var data = SKData.Create(stream);
        return SKTypeface.FromData(data)
            ?? throw new InvalidOperationException($"La fuente incrustada '{name}' no es válida.");
    }
}
