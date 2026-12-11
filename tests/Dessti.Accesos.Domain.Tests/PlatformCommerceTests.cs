using Dessti.Accesos.Domain.Platform;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Domain.Tests;

public class PlatformCommerceTests
{
    private static readonly DateTimeOffset Created = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static Tenant NewTenant(BillingCycle cycle = BillingCycle.Monthly, decimal amount = 1000) =>
        Tenant.Create("Norte", "America/Mexico_City", Created, cycle, amount, new DateOnly(2026, 1, 1)).Value;

    [Fact]
    public void Estado_de_cuenta_respeta_cada_cambio_de_esquema()
    {
        var tenant = NewTenant();
        var initial = tenant.RecordInitialBilling(null, Created);
        var change = tenant.ChangeBilling(BillingCycle.Quarterly, 2400, new DateOnly(2026, 4, 1), "Plan trimestral", null, Created).Value;

        var charges = BillingLedger.ExpectedCharges([initial, change], tenant, new DateOnly(2026, 7, 15));

        // Ene, feb y mar a 1 000 (mensual); abr y jul a 2 400 (trimestral).
        Assert.Equal(
            [new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1), new DateOnly(2026, 7, 1)],
            charges.Select(c => c.Date));
        Assert.Equal(7800, charges.Sum(c => c.Amount));
    }

    [Fact]
    public void Saldo_descuenta_pagos_vigentes_y_no_los_anulados()
    {
        var tenant = NewTenant();
        var history = new[] { tenant.RecordInitialBilling(null, Created) };
        var now = new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero);
        var paid = TenantPayment.Create(tenant.Id, 2000, new DateOnly(2026, 2, 5), PaymentMethod.Transfer, "SPEI 123", null, null, now).Value;
        var voided = TenantPayment.Create(tenant.Id, 1000, new DateOnly(2026, 3, 1), PaymentMethod.Cash, null, null, null, now).Value;
        Assert.True(voided.Void("Capturado dos veces", null, now).IsSuccess);

        var statement = BillingLedger.Statement(history, [paid, voided], tenant, new DateOnly(2026, 3, 10));

        Assert.Equal((3000m, 2000m, 1000m), (statement.Expected, statement.Paid, statement.Balance));
        Assert.True(voided.Void("otra vez", null, now).IsFailure);
    }

    [Fact]
    public void Cargos_adicionales_suman_desde_su_fecha_y_los_anulados_no()
    {
        // Venta del sistema en 10 000 y suscripción mensual de 1 000 (ene, feb, mar al 10 de marzo).
        var tenant = NewTenant();
        var history = new[] { tenant.RecordInitialBilling(null, Created) };
        var now = new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero);
        var sale = TenantCharge.Create(tenant.Id, "Venta del sistema", 10_000, new DateOnly(2026, 1, 1), null, now).Value;
        var future = TenantCharge.Create(tenant.Id, "Capacitación", 3_000, new DateOnly(2026, 4, 1), null, now).Value;
        var voided = TenantCharge.Create(tenant.Id, "Duplicado", 500, new DateOnly(2026, 2, 1), null, now).Value;
        Assert.True(voided.Void("Capturado dos veces", null, now).IsSuccess);
        var paid = TenantPayment.Create(tenant.Id, 12_000, new DateOnly(2026, 2, 5), PaymentMethod.Transfer, null, "Venta + enero", null, now).Value;

        var statement = BillingLedger.Statement(history, [paid], tenant, new DateOnly(2026, 3, 10), null, [sale, future, voided]);

        Assert.Equal((13_000m, 12_000m, 1_000m), (statement.Expected, statement.Paid, statement.Balance));
    }

    [Theory]
    [InlineData("", 100)]
    [InlineData("Venta", 0)]
    [InlineData("Venta", 10.555)]
    public void Cargo_exige_concepto_y_monto_valido(string concept, double amount)
    {
        var tenant = NewTenant();
        Assert.True(TenantCharge.Create(tenant.Id, concept, (decimal)amount, new DateOnly(2026, 1, 1), null, Created).IsFailure);
    }

    [Fact]
    public void Sin_historial_usa_el_esquema_vigente_y_el_pago_unico_cuenta_una_vez()
    {
        var tenant = NewTenant(BillingCycle.Lifetime, 50_000);

        var charges = BillingLedger.ExpectedCharges([], tenant, new DateOnly(2027, 6, 1));

        Assert.Equal(new ExpectedCharge(new DateOnly(2026, 1, 1), 50_000, BillingCycle.Lifetime, 1, 50_000), Assert.Single(charges));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10.555)]
    public void Pago_rechaza_montos_invalidos(double amount)
    {
        var result = TenantPayment.Create(Guid.NewGuid(), (decimal)amount, new DateOnly(2026, 1, 1), PaymentMethod.Card, null, null, null, Created);
        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Pago_rechaza_fechas_futuras()
    {
        var result = TenantPayment.Create(Guid.NewGuid(), 10, new DateOnly(2026, 2, 1), PaymentMethod.Card, null, null, null, Created);
        Assert.Equal("payment.date_invalid", result.Error!.Code);
    }

    [Fact]
    public void Limite_de_empleados_impide_sumar_de_mas_sin_dar_de_baja_a_nadie()
    {
        var tenant = NewTenant();
        Assert.True(tenant.CanAddEmployees(500, 10).IsSuccess);

        Assert.True(tenant.SetEmployeeLimit(20).IsSuccess);
        Assert.True(tenant.CanAddEmployees(18, 2).IsSuccess);
        var full = tenant.CanAddEmployees(18, 3);
        Assert.Equal("tenant.employee_limit_reached", full.Error!.Code);
        Assert.Contains("2 más", full.Error.Message);

        // Bajar el límite por debajo de los activos se permite; solo bloquea nuevas altas.
        Assert.True(tenant.SetEmployeeLimit(5).IsSuccess);
        Assert.Contains("ya los tienes todos", tenant.CanAddEmployees(18, 1).Error!.Message);

        Assert.True(tenant.SetEmployeeLimit(0).IsFailure);
        Assert.True(tenant.SetEmployeeLimit(null).IsSuccess);
        Assert.Null(tenant.EmployeeLimit);
    }

    [Fact]
    public void Anuncio_solo_se_ve_en_su_ventana_y_hasta_archivarse()
    {
        var now = new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);
        var announcement = Announcement.Create(
            "Mantenimiento", "El sábado de 2 a 4 a. m.", AnnouncementSeverity.Maintenance, null, now.AddHours(1), now.AddDays(2), null, now).Value;

        Assert.False(announcement.IsVisible(now));
        Assert.True(announcement.IsVisible(now.AddHours(2)));
        Assert.False(announcement.IsVisible(now.AddDays(3)));

        announcement.Archive(now.AddHours(3));
        Assert.False(announcement.IsVisible(now.AddHours(4)));
    }

    [Fact]
    public void Anuncio_valida_textos_y_ventana()
    {
        var now = new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);
        Assert.True(Announcement.Create(" ", "x", AnnouncementSeverity.Info, null, null, null, null, now).IsFailure);
        Assert.True(Announcement.Create("t", "x", AnnouncementSeverity.Info, null, now, now.AddMinutes(-1), null, now).IsFailure);
        Assert.Equal(
            "announcement.window_past",
            Announcement.Create("t", "x", AnnouncementSeverity.Info, null, now.AddDays(-3), now.AddDays(-1), null, now).Error!.Code);
    }
}
