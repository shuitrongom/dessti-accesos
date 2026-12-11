using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Domain.Tests;

public class TenantGroupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static Tenant Group()
    {
        var group = Tenant.Create("Grupo Rocca", "America/Mexico_City", Now, BillingCycle.Monthly, 5000).Value;
        group.MarkAsGroup();
        return group;
    }

    [Fact]
    public void Una_empresa_del_grupo_no_se_cobra_y_queda_ligada_al_grupo()
    {
        var group = Group();
        var company = Tenant.CreateCompany(group, "Transportes Centro", "America/Mexico_City", "Transportes Centro, S.A. de C.V.", "tce010203ab1", Now).Value;

        Assert.Equal(group.Id, company.ParentTenantId);
        Assert.False(company.IsGroup);
        Assert.Equal(0, company.BillingAmount);
        Assert.Equal(BillingCycle.Lifetime, company.BillingCycle);
        Assert.Equal("TCE010203AB1", company.Rfc);
    }

    [Fact]
    public void Solo_un_grupo_puede_tener_empresas()
    {
        var single = Tenant.Create("Sola", "America/Mexico_City", Now).Value;
        Assert.Equal("tenant.not_group", Tenant.CreateCompany(single, "Hija", "America/Mexico_City", null, null, Now).Error!.Code);
    }

    [Fact]
    public void Valida_el_formato_del_rfc()
    {
        var tenant = Tenant.Create("Empresa", "America/Mexico_City", Now).Value;
        Assert.Equal("tenant.rfc_invalid", tenant.SetFiscalData("Empresa SA", "12345").Error!.Code);
        Assert.True(tenant.SetFiscalData("Persona", "GODE561231GR8").IsSuccess);
        Assert.True(tenant.SetFiscalData(null, null).IsSuccess);
        Assert.Null(tenant.Rfc);
    }
}
