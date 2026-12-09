using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Application.Abstractions;

/// <summary>Imagen ya normalizada, lista para guardarse.</summary>
public sealed record ProcessedImage(byte[] Content, string ContentType);

/// <summary>
/// Normaliza las fotos que suben los usuarios. Decodifica de verdad el archivo (no confía en la extensión ni en el tipo
/// declarado), lo recorta a un cuadrado centrado, lo reduce y lo vuelve a codificar: así se descartan metadatos (como
/// la ubicación EXIF), contenido incrustado y archivos que solo parecen imágenes.
/// </summary>
public interface IImageProcessor
{
    Result<ProcessedImage> NormalizeAvatar(byte[] original);
}
