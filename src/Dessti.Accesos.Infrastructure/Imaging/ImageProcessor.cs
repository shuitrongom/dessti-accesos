using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;
using SkiaSharp;

namespace Dessti.Accesos.Infrastructure.Imaging;

/// <summary>
/// Normaliza fotos de perfil con SkiaSharp (MIT): valida el formato por su firma binaria, lo decodifica de verdad,
/// respeta la orientación EXIF, recorta un cuadrado centrado, lo reduce a 512 px y lo guarda como JPEG.
/// Al re-codificar se pierden los metadatos (ubicación GPS, cámara, fecha) y cualquier contenido añadido al archivo.
/// </summary>
internal sealed class ImageProcessor : IImageProcessor
{
    public const int AvatarSize = 512;

    /// <summary>Protección contra "bombas de descompresión": imágenes pequeñas en bytes pero enormes al abrirse.</summary>
    private const int MaxSourceSide = 12_000;
    private const long MaxSourcePixels = 60_000_000;

    private static readonly Error Invalid = new("photo.invalid", "No se pudo leer la imagen. Usa una foto en formato JPG, PNG o WebP.");

    public Result<ProcessedImage> NormalizeAvatar(byte[] original)
    {
        // Solo PNG, JPEG y WebP (SVG y otros quedan fuera: pueden contener scripts).
        if (TenantLogo.DetectImageType(original) is null)
        {
            return new Error("photo.invalid_format", "La foto debe ser una imagen JPG, PNG o WebP.");
        }

        try
        {
            using var data = SKData.CreateCopy(original);
            using var codec = SKCodec.Create(data);
            if (codec is null)
            {
                return Invalid;
            }

            var info = codec.Info;
            if (info.Width <= 0 || info.Height <= 0 || info.Width > MaxSourceSide || info.Height > MaxSourceSide
                || (long)info.Width * info.Height > MaxSourcePixels)
            {
                return new Error("photo.dimensions", "La imagen es demasiado grande. Usa una foto de hasta 12,000 px por lado.");
            }

            using var source = SKBitmap.Decode(codec);
            if (source is null)
            {
                return Invalid;
            }

            var (matrix, width, height) = Orientation(codec.EncodedOrigin, source.Width, source.Height);
            var side = Math.Min(width, height);
            var scale = AvatarSize / (float)side;

            using var surface = SKSurface.Create(new SKImageInfo(AvatarSize, AvatarSize, SKColorType.Rgba8888, SKAlphaType.Premul));
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.White); // JPEG no tiene transparencia: los PNG con fondo transparente quedan sobre blanco.
            canvas.Scale(scale);
            canvas.Translate(-((width - side) / 2f), -((height - side) / 2f));
            canvas.Concat(in matrix);

            using var image = SKImage.FromBitmap(source);
            using var paint = new SKPaint { IsAntialias = true };
            canvas.DrawImage(image, 0f, 0f, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);

            using var result = surface.Snapshot();
            foreach (var quality in new[] { 86, 72, 58 })
            {
                using var encoded = result.Encode(SKEncodedImageFormat.Jpeg, quality);
                if (encoded is not null && encoded.Size <= EmployeePhoto.MaxBytes)
                {
                    return new ProcessedImage(encoded.ToArray(), "image/jpeg");
                }
            }

            return new Error("photo.too_large", "No se pudo reducir la foto lo suficiente. Prueba con otra imagen.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Invalid;
        }
    }

    /// <summary>Transformación que deja la imagen derecha según su orientación EXIF y las dimensiones resultantes.</summary>
    private static (SKMatrix Matrix, int Width, int Height) Orientation(SKEncodedOrigin origin, int w, int h) => origin switch
    {
        SKEncodedOrigin.TopRight => (new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1), w, h),
        SKEncodedOrigin.BottomRight => (new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1), w, h),
        SKEncodedOrigin.BottomLeft => (new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1), w, h),
        SKEncodedOrigin.LeftTop => (new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1), h, w),
        SKEncodedOrigin.RightTop => (new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1), h, w),
        SKEncodedOrigin.RightBottom => (new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1), h, w),
        SKEncodedOrigin.LeftBottom => (new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1), h, w),
        _ => (SKMatrix.Identity, w, h),
    };
}
