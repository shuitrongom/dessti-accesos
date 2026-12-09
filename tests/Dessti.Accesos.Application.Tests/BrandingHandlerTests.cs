using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Branding;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

public class BrandingHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeStore _store = new();
    private readonly BrandingHandlers _handler;

    public BrandingHandlerTests()
    {
        var tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddMonths(-1)).Value;
        _store.Tenant = tenant;
        _handler = new BrandingHandlers(_store, new FakeUser { TenantId = tenant.Id, Roles = [Roles.Admin] }, _store, new FakeClock(Now));
    }

    private static byte[] Png(int size)
    {
        var data = new byte[size];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(data, 0);
        return data;
    }

    [Fact]
    public async Task Subir_logo_valido_lo_guarda_y_versiona()
    {
        var result = await _handler.UploadLogoAsync(Png(2048), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value.LogoVersion);
        Assert.Equal("image/png", _store.Logo!.ContentType);
    }

    [Fact]
    public async Task Logo_que_no_es_imagen_se_rechaza_aunque_diga_ser_png()
    {
        var html = "<html><script>alert(1)</script></html>"u8.ToArray();

        var result = await _handler.UploadLogoAsync(html, CancellationToken.None);

        Assert.Equal("logo.invalid_format", result.Error!.Code);
        Assert.Null(_store.Logo);
    }

    [Fact]
    public async Task Logo_demasiado_pesado_se_rechaza()
    {
        var result = await _handler.UploadLogoAsync(Png(TenantLogo.MaxBytes + 1), CancellationToken.None);

        Assert.Equal("logo.too_large", result.Error!.Code);
    }

    [Fact]
    public async Task Quitar_logo_borra_imagen_y_version()
    {
        await _handler.UploadLogoAsync(Png(1024), CancellationToken.None);

        var result = await _handler.RemoveLogoAsync(CancellationToken.None);

        Assert.Null(result.Value.LogoVersion);
        Assert.Null(_store.Logo);
    }

    [Fact]
    public async Task Colores_con_poco_contraste_no_se_guardan()
    {
        var result = await _handler.UpdateColorsAsync(new UpdateBrandingCommand("#F5F5F5", "#00C896"), CancellationToken.None);

        Assert.Equal("tenant.primary_low_contrast", result.Error!.Code);
        Assert.Equal("#1E3A8A", _store.Tenant!.PrimaryColor);
    }
}
