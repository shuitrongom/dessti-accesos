using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Domain.Tests;

public class DomainRulesTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null, AccessKind.CheckIn, true)]
    [InlineData(null, AccessKind.CheckOut, false)]
    [InlineData(AccessKind.CheckIn, AccessKind.MealStart, true)]
    [InlineData(AccessKind.CheckIn, AccessKind.CheckOut, true)]
    [InlineData(AccessKind.CheckIn, AccessKind.CheckIn, false)]
    [InlineData(AccessKind.MealStart, AccessKind.MealEnd, true)]
    [InlineData(AccessKind.MealStart, AccessKind.CheckOut, false)]
    [InlineData(AccessKind.MealEnd, AccessKind.CheckOut, true)]
    [InlineData(AccessKind.CheckOut, AccessKind.CheckIn, false)]
    public void Secuencia_de_accesos(AccessKind? last, AccessKind next, bool allowed) =>
        Assert.Equal(allowed, AccessSequence.Validate(last, next).IsSuccess);

    [Fact]
    public void Distancia_entre_puntos_cercanos_es_razonable()
    {
        // ~111 metros por cada 0.001 grados de latitud.
        var meters = GeoMath.DistanceMeters(19.4326, -99.1332, 19.4336, -99.1332);

        Assert.InRange(meters, 105, 117);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(5000, true)]
    [InlineData(5001, false)]
    public void Radio_de_sede_admite_desde_2_metros(int radius, bool valid) =>
        Assert.Equal(valid, WorkSite.Create(TenantId, "Oficina", 19.4326, -99.1332, radius).IsSuccess);

    [Fact]
    public void Politica_rechaza_comida_igual_o_mayor_que_la_jornada()
    {
        var bad = new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(10, 0), 5, 20, MealMinutes: 60);

        Assert.Equal("policy.invalid_meal", AttendancePolicy.Create(TenantId, "General", [bad]).Error!.Code);
    }

    [Fact]
    public void Sede_detecta_si_un_punto_esta_dentro_de_la_geocerca()
    {
        var site = WorkSite.Create(TenantId, "Oficina", 19.4326, -99.1332, 200).Value;

        Assert.True(site.Contains(19.4330, -99.1332));
        Assert.False(site.Contains(19.4500, -99.1332));
    }

    [Theory]
    [InlineData("", "Ana", "ana@empresa.com")]
    [InlineData("E1", "", "ana@empresa.com")]
    [InlineData("E1", "Ana", "no-es-correo")]
    public void Empleado_rechaza_datos_invalidos(string number, string name, string email)
    {
        var r = Employee.Create(TenantId, number, name, email, new DateOnly(2026, 1, 1), Now);

        Assert.True(r.IsFailure);
    }

    [Fact]
    public void Empleado_normaliza_correo_a_minusculas()
    {
        var e = Employee.Create(TenantId, "E1", "Ana", "Ana@Empresa.COM", new DateOnly(2026, 1, 1), Now).Value;

        Assert.Equal("ana@empresa.com", e.Email);
    }

    [Fact]
    public void Baja_no_puede_ser_anterior_al_alta()
    {
        var e = Employee.Create(TenantId, "E1", "Ana", "ana@empresa.com", new DateOnly(2026, 5, 1), Now).Value;

        Assert.True(e.Terminate(new DateOnly(2026, 4, 1)).IsFailure);
        Assert.True(e.Terminate(new DateOnly(2026, 6, 1)).IsSuccess);
        Assert.False(e.IsActive);
    }

    [Fact]
    public void Politica_acepta_turno_nocturno_y_rechaza_los_que_no_caben_en_el_dia_laboral()
    {
        var night = new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(18, 0), new TimeOnly(9, 0), 10, 30);
        var endsAfterNoon = new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(20, 0), new TimeOnly(13, 0), 10, 30);
        var zeroLength = new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(9, 0), 10, 30);
        var tuesdayMorning = new PolicyDay(DayOfWeek.Tuesday, true, new TimeOnly(8, 0), new TimeOnly(16, 0), 10, 30);

        var ok = AttendancePolicy.Create(TenantId, "Nocturno", [night]);
        Assert.True(ok.IsSuccess);
        Assert.True(night.IsOvernight);
        Assert.Equal(15 * 60, night.ShiftMinutes);

        Assert.Equal("policy.invalid_overnight", AttendancePolicy.Create(TenantId, "X", [endsAfterNoon]).Error!.Code);
        Assert.Equal("policy.invalid_hours", AttendancePolicy.Create(TenantId, "X", [zeroLength]).Error!.Code);
        // Después de un turno nocturno el siguiente día empieza a mediodía: un turno a las 08:00 no cabe.
        Assert.Equal("policy.invalid_after_overnight", AttendancePolicy.Create(TenantId, "X", [night, tuesdayMorning]).Error!.Code);
    }

    [Fact]
    public void Politica_rechaza_umbral_de_falta_menor_a_tolerancia()
    {
        var bad = new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(18, 0), 30, 10);

        Assert.True(AttendancePolicy.Create(TenantId, "General", [bad]).IsFailure);
    }

    [Fact]
    public void Politica_rechaza_dias_repetidos()
    {
        var d = new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 30);

        Assert.True(AttendancePolicy.Create(TenantId, "General", [d, d]).IsFailure);
    }

    [Fact]
    public void Resultado_fallido_no_expone_valor()
    {
        Result<int> r = new Error("x", "falla");

        Assert.Throws<InvalidOperationException>(() => r.Value);
    }
}
