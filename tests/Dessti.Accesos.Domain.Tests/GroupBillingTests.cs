using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Domain.Tests;

public class GroupBillingTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private static Tenant Group(decimal pricePerCompany)
    {
        var group = Tenant.Create("Grupo", "America/Mexico_City", Now, BillingCycle.Monthly, pricePerCompany, new DateOnly(2026, 10, 1)).Value;
        group.MarkAsGroup();
        return group;
    }

    [Fact]
    public void Cada_corte_cobra_precio_por_empresa_activa_ese_dia()
    {
        var group = Group(2000m);
        // 25 empresas dadas de alta durante octubre; el corte del 1 de noviembre las cobra todas.
        var companies = Enumerable.Range(1, 25).Select(d => new CompanyLifetime(new DateOnly(2026, 10, d), null)).ToList();

        var charges = BillingLedger.ExpectedCharges([], group, new DateOnly(2026, 11, 1), companies);

        var october = charges.Single(c => c.Date == new DateOnly(2026, 10, 1));
        Assert.Equal(1, october.Units);
        Assert.Equal(2000m, october.Amount);

        var november = charges.Single(c => c.Date == new DateOnly(2026, 11, 1));
        Assert.Equal(25, november.Units);
        Assert.Equal(50_000m, november.Amount);
        Assert.Equal(2000m, november.UnitPrice);
    }

    [Fact]
    public void Una_empresa_suspendida_antes_del_corte_no_se_cobra()
    {
        var group = Group(1000m);
        var companies = new List<CompanyLifetime>
        {
            new(new DateOnly(2026, 10, 1), null),
            new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 20)),
        };

        var november = BillingLedger.ExpectedCharges([], group, new DateOnly(2026, 11, 1), companies).Single(c => c.Date == new DateOnly(2026, 11, 1));
        Assert.Equal(1, november.Units);
        Assert.Equal(1000m, november.Amount);
    }

    [Fact]
    public void Un_grupo_sin_empresas_no_genera_cobro_y_respeta_el_limite()
    {
        var group = Group(2000m);
        Assert.Empty(BillingLedger.ExpectedCharges([], group, new DateOnly(2026, 12, 1), []));

        Assert.True(group.SetMaxCompanies(2).IsSuccess);
        Assert.True(group.CanAddCompany(1).IsSuccess);
        Assert.Equal("group.company_limit_reached", group.CanAddCompany(2).Error!.Code);
    }

    [Fact]
    public void Una_empresa_independiente_se_cobra_como_siempre()
    {
        var single = Tenant.Create("Sola", "America/Mexico_City", Now, BillingCycle.Monthly, 350m, new DateOnly(2026, 10, 1)).Value;
        var charges = BillingLedger.ExpectedCharges([], single, new DateOnly(2026, 11, 1));
        Assert.All(charges, c => Assert.Equal(350m, c.Amount));
        Assert.Equal(2, charges.Count);
    }
}
