using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Domain.Tests;

public class BillingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    private static Tenant NewTenant(BillingCycle cycle = BillingCycle.Monthly, decimal amount = 1500m, DateOnly? start = null) =>
        Tenant.Create("Empresa", "America/Mexico_City", Now, cycle, amount, start).Value;

    [Theory]
    [InlineData(BillingCycle.Monthly, 1200, 1200)]
    [InlineData(BillingCycle.Quarterly, 3000, 1000)]
    [InlineData(BillingCycle.Semiannual, 6000, 1000)]
    [InlineData(BillingCycle.Annual, 12000, 1000)]
    [InlineData(BillingCycle.Lifetime, 50000, 0)]
    public void Equivalente_mensual_por_periodicidad(BillingCycle cycle, int amount, int expected) =>
        Assert.Equal(expected, BillingCycles.MonthlyEquivalent(cycle, amount));

    [Fact]
    public void Equivalente_mensual_redondea_a_centavos()
    {
        Assert.Equal(333.33m, BillingCycles.MonthlyEquivalent(BillingCycle.Quarterly, 1000m));
    }

    [Fact]
    public void Cobros_mensuales_no_se_desfasan_en_fin_de_mes()
    {
        var start = new DateOnly(2026, 1, 31);

        var charges = BillingCycles.ChargesBetween(BillingCycle.Monthly, start, start, new DateOnly(2026, 5, 1)).ToList();

        Assert.Equal(
            [new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31), new DateOnly(2026, 4, 30)],
            charges);
    }

    [Fact]
    public void Proximo_cobro_trimestral()
    {
        var next = BillingCycles.NextCharge(BillingCycle.Quarterly, new DateOnly(2026, 1, 15), new DateOnly(2026, 5, 1));

        Assert.Equal(new DateOnly(2026, 7, 15), next);
    }

    [Fact]
    public void Proximo_cobro_el_mismo_dia_cuenta()
    {
        var next = BillingCycles.NextCharge(BillingCycle.Annual, new DateOnly(2025, 3, 10), new DateOnly(2026, 3, 10));

        Assert.Equal(new DateOnly(2026, 3, 10), next);
    }

    [Fact]
    public void Pago_unico_no_tiene_cobros_posteriores()
    {
        var start = new DateOnly(2026, 2, 1);

        Assert.Equal(start, BillingCycles.NextCharge(BillingCycle.Lifetime, start, new DateOnly(2026, 1, 1)));
        Assert.Null(BillingCycles.NextCharge(BillingCycle.Lifetime, start, new DateOnly(2026, 3, 1)));
    }

    [Fact]
    public void Cambio_de_esquema_registra_valores_anteriores_y_nuevos()
    {
        var tenant = NewTenant(BillingCycle.Monthly, 1500m, new DateOnly(2026, 11, 6));
        var userId = Guid.CreateVersion7();

        var change = tenant.ChangeBilling(BillingCycle.Annual, 15000m, new DateOnly(2026, 12, 1), "Pago anual con descuento", userId, Now);

        Assert.True(change.IsSuccess);
        Assert.Equal(BillingCycle.Monthly, change.Value.PreviousCycle);
        Assert.Equal(1500m, change.Value.PreviousAmount);
        Assert.Equal(BillingCycle.Annual, change.Value.NewCycle);
        Assert.Equal(15000m, change.Value.NewAmount);
        Assert.Equal(userId, change.Value.ChangedByUserId);
        Assert.Equal(BillingCycle.Annual, tenant.BillingCycle);
        Assert.Equal(new DateOnly(2026, 12, 1), tenant.BillingStartDate);
        Assert.Equal(1250m, tenant.MonthlyEquivalent);
    }

    [Fact]
    public void Cambio_sin_diferencias_es_rechazado()
    {
        var tenant = NewTenant(BillingCycle.Monthly, 1500m, new DateOnly(2026, 11, 6));

        var change = tenant.ChangeBilling(BillingCycle.Monthly, 1500m, new DateOnly(2026, 11, 6), null, null, Now);

        Assert.Equal(ErrorType.Conflict, change.Error!.Type);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10.555)]
    [InlineData(20_000_000)]
    public void Monto_invalido_es_rechazado(double amount)
    {
        var result = Tenant.Create("Empresa", "America/Mexico_City", Now, BillingCycle.Monthly, (decimal)amount);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Periodicidad_inexistente_es_rechazada()
    {
        var result = Tenant.Create("Empresa", "America/Mexico_City", Now, (BillingCycle)99, 100m);

        Assert.Equal("tenant.billing_cycle_invalid", result.Error!.Code);
    }

    [Fact]
    public void Fecha_de_inicio_anterior_al_alta_es_rechazada()
    {
        var tenant = NewTenant();

        var change = tenant.ChangeBilling(BillingCycle.Annual, 1000m, new DateOnly(2020, 1, 1), null, null, Now);

        Assert.Equal("tenant.billing_date_invalid", change.Error!.Code);
    }

    [Fact]
    public void Registro_inicial_no_tiene_valores_anteriores()
    {
        var tenant = NewTenant(BillingCycle.Semiannual, 6000m);

        var initial = tenant.RecordInitialBilling(null, Now);

        Assert.Null(initial.PreviousCycle);
        Assert.Equal(BillingCycle.Semiannual, initial.NewCycle);
        Assert.Equal(tenant.Id, initial.TenantId);
    }

    [Fact]
    public void Suspender_y_reactivar_empresa()
    {
        var tenant = NewTenant();

        tenant.Suspend(Now);
        Assert.False(tenant.IsActive);
        Assert.Equal(Now, tenant.SuspendedAtUtc);

        tenant.Activate();
        Assert.True(tenant.IsActive);
        Assert.Null(tenant.SuspendedAtUtc);
    }
}
