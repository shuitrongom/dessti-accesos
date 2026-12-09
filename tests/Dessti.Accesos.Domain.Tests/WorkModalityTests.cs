using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Employees;

namespace Dessti.Accesos.Domain.Tests;

public class WorkModalityTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    private static Employee NewEmployee() =>
        Employee.Create(Guid.CreateVersion7(), "E1", "Ana", "ana@demo.com", new DateOnly(2026, 1, 1), Now).Value;

    private static WorkWeek OfficeMondayToWednesdayHomeThuFri() => WorkWeek.From(new Dictionary<DayOfWeek, WorkMode>
    {
        [DayOfWeek.Monday] = WorkMode.Office,
        [DayOfWeek.Tuesday] = WorkMode.Office,
        [DayOfWeek.Wednesday] = WorkMode.Office,
        [DayOfWeek.Thursday] = WorkMode.Home,
        [DayOfWeek.Friday] = WorkMode.Home,
        [DayOfWeek.Saturday] = WorkMode.Anywhere,
        [DayOfWeek.Sunday] = WorkMode.Anywhere,
    });

    [Fact]
    public void Semana_se_guarda_en_siete_letras_de_domingo_a_sabado()
    {
        var week = OfficeMondayToWednesdayHomeThuFri();

        Assert.Equal("AOOOHHA", week.Code);
        Assert.Equal(WorkMode.Home, week.For(DayOfWeek.Thursday));
        Assert.True(WorkWeek.FromCode("AOOOHHA").IsSuccess);
        Assert.True(WorkWeek.FromCode("XOOOOOO").IsFailure);
        Assert.True(WorkWeek.FromCode("OOO").IsFailure);
    }

    [Fact]
    public void Dias_en_casa_exigen_domicilio()
    {
        var employee = NewEmployee();

        var result = employee.ConfigureWorkModality(OfficeMondayToWednesdayHomeThuFri(), null);

        Assert.Equal("employee.home_required", result.Error!.Code);
        Assert.Equal(WorkWeek.AllOffice.Code, employee.WorkWeekCode);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1001)]
    public void Radio_del_domicilio_tiene_limites(int radius)
    {
        Assert.Equal("home.radius_invalid", HomeLocation.Create("Calle 1", 19.4, -99.1, radius).Error!.Code);
    }

    [Fact]
    public void Zona_del_dia_sigue_la_modalidad()
    {
        var employee = NewEmployee();
        var site = WorkSite.Create(employee.TenantId, "Oficina Centro", 19.43, -99.13, 150, requireInside: false).Value;
        var home = HomeLocation.Create("Av. Siempre Viva 742", 19.35, -99.20, 50).Value;
        employee.ConfigureWorkModality(OfficeMondayToWednesdayHomeThuFri(), home);

        var monday = WorkZone.Resolve(employee, site, DayOfWeek.Monday)!;
        var thursday = WorkZone.Resolve(employee, site, DayOfWeek.Thursday)!;
        var saturday = WorkZone.Resolve(employee, site, DayOfWeek.Saturday);

        Assert.Equal(WorkZoneKind.Office, monday.Kind);
        Assert.False(monday.Strict);
        Assert.Equal(WorkZoneKind.Home, thursday.Kind);
        Assert.True(thursday.Strict); // El home office solo cuenta desde casa.
        Assert.Equal(50, thursday.RadiusMeters);
        Assert.Null(saturday); // Libre: sin geocerca.
    }

    [Theory]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1", DeviceKind.WebMobile, "iOS", "Safari", "iPhone")]
    [InlineData("Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Mobile Safari/537.36", DeviceKind.WebMobile, "Android", "Chrome", "SM-S918B")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Safari/537.36 Edg/140.0", DeviceKind.WebDesktop, "Windows", "Edge", null)]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 14_5) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15", DeviceKind.WebDesktop, "macOS", "Safari", null)]
    public void Identifica_el_equipo_por_el_navegador(string ua, DeviceKind kind, string platform, string browser, string? model)
    {
        var info = DeviceInfo.Parse(ua);

        Assert.Equal(kind, info.Kind);
        Assert.Equal(platform, info.Platform);
        Assert.Equal(browser, info.Browser);
        Assert.Equal(model, info.Model);
        Assert.Equal(64, info.Fingerprint.Length);
    }

    [Fact]
    public void Mismo_navegador_misma_huella()
    {
        const string ua = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Firefox/140.0";

        Assert.Equal(DeviceInfo.Parse(ua).Fingerprint, DeviceInfo.Parse(ua).Fingerprint);
        Assert.NotEqual(DeviceInfo.Parse(ua).Fingerprint, DeviceInfo.Parse(ua + " X").Fingerprint);
    }
}
