using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Domain.Tests;

public class BrandingTests
{
    private static Tenant NewTenant() => Tenant.Create("Demo", "America/Mexico_City", DateTimeOffset.UtcNow).Value;

    [Fact]
    public void Contraste_de_blanco_y_negro_es_21()
    {
        Assert.Equal(21, BrandColors.Contrast("#000000", "#FFFFFF"), precision: 2);
    }

    [Fact]
    public void Colores_por_defecto_cumplen_las_reglas()
    {
        var tenant = NewTenant();

        var result = tenant.UpdateBranding(tenant.PrimaryColor, tenant.AccentColor);

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("#FFE500", "#0A2540", "tenant.primary_low_contrast")]
    [InlineData("#0A2540", "#0B2B4A", "tenant.accent_low_contrast")]
    [InlineData("0A2540", "#00C896", "tenant.color_invalid")]
    [InlineData("#0A2540", "#GGGGGG", "tenant.color_invalid")]
    public void Combinaciones_ilegibles_se_rechazan(string primary, string accent, string code)
    {
        var tenant = NewTenant();

        var result = tenant.UpdateBranding(primary, accent);

        Assert.Equal(code, result.Error!.Code);
        // Conserva los colores con los que arrancó (los de Dess-Ti).
        Assert.Equal("#1E3A8A", tenant.PrimaryColor);
    }

    [Fact]
    public void Colores_validos_se_guardan_normalizados()
    {
        var tenant = NewTenant();

        var result = tenant.UpdateBranding("#5b21b6", "#facc15");

        Assert.True(result.IsSuccess);
        Assert.Equal("#5B21B6", tenant.PrimaryColor);
        Assert.Equal("#FACC15", tenant.AccentColor);
    }

    [Fact]
    public void Detecta_formatos_por_firma_y_rechaza_svg()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0];
        byte[] webp = [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8];
        byte[] svg = [.. "<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>"u8];

        Assert.Equal("image/png", TenantLogo.DetectImageType(png));
        Assert.Equal("image/jpeg", TenantLogo.DetectImageType(jpeg));
        Assert.Equal("image/webp", TenantLogo.DetectImageType(webp));
        Assert.Null(TenantLogo.DetectImageType(svg));
        Assert.Null(TenantLogo.DetectImageType([]));
    }

    [Fact]
    public void Logo_lleva_version_y_se_puede_quitar()
    {
        var tenant = NewTenant();
        var now = DateTimeOffset.UtcNow;

        tenant.MarkLogoUpdated(now);
        Assert.True(tenant.HasLogo);

        tenant.ClearLogo();
        Assert.False(tenant.HasLogo);
    }
}
