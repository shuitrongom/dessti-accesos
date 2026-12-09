using Dessti.Accesos.Infrastructure.Imaging;
using SkiaSharp;

namespace Dessti.Accesos.Infrastructure.Tests;

public class ImageProcessorTests
{
    private static byte[] Png(int width, int height, SKColor left, SKColor right)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        using var leftPaint = new SKPaint { Color = left };
        using var rightPaint = new SKPaint { Color = right };
        canvas.DrawRect(0, 0, width / 2f, height, leftPaint);
        canvas.DrawRect(width / 2f, 0, width / 2f, height, rightPaint);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public void Recorta_a_cuadrado_centrado_de_512_y_entrega_jpeg()
    {
        // Imagen panorámica 1200x400: roja a la izquierda y azul a la derecha. El recorte central toma 400x400 de en medio.
        var result = new ImageProcessor().NormalizeAvatar(Png(1200, 400, SKColors.Red, SKColors.Blue));

        Assert.True(result.IsSuccess);
        Assert.Equal("image/jpeg", result.Value.ContentType);
        Assert.True(result.Value.Content.Length is > 0 and < 256 * 1024);

        using var decoded = SKBitmap.Decode(result.Value.Content);
        Assert.Equal((512, 512), (decoded.Width, decoded.Height));

        // Mitad izquierda del cuadrado rojiza y mitad derecha azulada (el corte de colores quedó al centro).
        var left = decoded.GetPixel(60, 256);
        var right = decoded.GetPixel(450, 256);
        Assert.True(left.Red > 180 && left.Blue < 90, $"izquierda debía ser roja: {left}");
        Assert.True(right.Blue > 180 && right.Red < 90, $"derecha debía ser azul: {right}");
    }

    [Fact]
    public void Rechaza_archivos_que_no_son_imagen_aunque_lo_parezcan()
    {
        var processor = new ImageProcessor();

        Assert.True(processor.NormalizeAvatar("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>"u8.ToArray()).IsFailure);
        Assert.True(processor.NormalizeAvatar("MZ ejecutable"u8.ToArray()).IsFailure);
        Assert.True(processor.NormalizeAvatar([]).IsFailure);

        // Firma de PNG válida pero contenido corrupto: no pasa la decodificación real.
        var corrupt = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8 };
        Assert.True(processor.NormalizeAvatar(corrupt).IsFailure);
    }

    [Fact]
    public void Rechaza_imagenes_con_dimensiones_enormes()
    {
        // PNG que declara 20,000 x 20,000 px (cabecera IHDR); no se intenta decodificar.
        using var small = new MemoryStream(Png(8, 8, SKColors.Black, SKColors.White));
        var bytes = small.ToArray();
        // IHDR: ancho en bytes 16-19 y alto en 20-23 (big-endian).
        bytes[16] = 0; bytes[17] = 0; bytes[18] = 0x4E; bytes[19] = 0x20;
        bytes[20] = 0; bytes[21] = 0; bytes[22] = 0x4E; bytes[23] = 0x20;

        var result = new ImageProcessor().NormalizeAvatar(bytes);

        Assert.True(result.IsFailure);
    }
}
