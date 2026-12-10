using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Domain.Tests;

public class TenantSubscriptionTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    private static Tenant NewTenant() =>
        Tenant.Create("Empresa", "UTC", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)).Value;

    [Fact]
    public void Sin_vencimiento_nunca_se_bloquea()
    {
        var tenant = NewTenant();
        Assert.Equal(SubscriptionState.Unlimited, tenant.SubscriptionStateOn(Today.AddYears(5)));
        Assert.Null(tenant.SubscriptionDaysLeft(Today));
    }

    [Fact]
    public void Estados_segun_la_fecha_vigente_tolerancia_y_vencida()
    {
        var tenant = NewTenant();
        Assert.True(tenant.SetSubscription(Today, Today).IsSuccess);

        Assert.Equal(SubscriptionState.Active, tenant.SubscriptionStateOn(Today));
        Assert.Equal(SubscriptionState.Grace, tenant.SubscriptionStateOn(Today.AddDays(1)));
        Assert.Equal(SubscriptionState.Grace, tenant.SubscriptionStateOn(Today.AddDays(Tenant.SubscriptionGraceDays)));
        Assert.Equal(SubscriptionState.Expired, tenant.SubscriptionStateOn(Today.AddDays(Tenant.SubscriptionGraceDays + 1)));
    }

    [Fact]
    public void Renovar_vigente_suma_a_la_fecha_y_vencida_cuenta_desde_hoy()
    {
        var active = NewTenant();
        active.SetSubscription(new DateOnly(2026, 12, 31), Today);
        Assert.True(active.ExtendSubscription(3, Today).IsSuccess);
        Assert.Equal(new DateOnly(2027, 3, 31), active.SubscriptionEndsOn);

        var expired = NewTenant();
        expired.SetSubscription(new DateOnly(2026, 11, 1), Today);
        Assert.True(expired.ExtendSubscription(1, Today).IsSuccess);
        Assert.Equal(new DateOnly(2027, 1, 9), expired.SubscriptionEndsOn);
        Assert.Equal(SubscriptionState.Active, expired.SubscriptionStateOn(Today));
    }

    [Fact]
    public void Rechaza_meses_y_fechas_fuera_de_rango()
    {
        var tenant = NewTenant();
        Assert.Equal("tenant.subscription_months_invalid", tenant.ExtendSubscription(0, Today).Error!.Code);
        Assert.Equal("tenant.subscription_date_invalid", tenant.SetSubscription(Today.AddYears(11), Today).Error!.Code);
        Assert.True(tenant.SetSubscription(null, Today).IsSuccess);
    }
}
