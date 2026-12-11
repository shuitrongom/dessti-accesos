using Dessti.Accesos.Domain.Hr;

namespace Dessti.Accesos.Domain.Tests;

public class HrDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("GODE561231HDFRRN00", true)]
    [InlineData("GODE561231HDFRRN04", false)] // dígito verificador incorrecto
    [InlineData("GODE561331HDFRRN00", false)] // mes 13
    [InlineData("ABC", false)]
    public void Valida_la_curp_con_su_digito_verificador(string curp, bool valid) =>
        Assert.Equal(valid, MexicanIds.IsCurp(curp));

    [Theory]
    [InlineData("12345678903", true)]
    [InlineData("12345678901", false)]
    [InlineData("1234567890", false)]
    public void Valida_el_nss(string nss, bool valid) => Assert.Equal(valid, MexicanIds.IsNss(nss));

    [Fact]
    public void El_expediente_rechaza_datos_mal_formados_y_normaliza()
    {
        var profile = EmployeeProfile.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        var bad = profile.Update(Data(curp: "XXXX"), Now);
        Assert.Equal("hr.curp_invalid", bad.Error!.Code);

        var ok = profile.Update(Data(curp: "gode561231hdfrrn00", rfc: "gode561231gr8"), Now);
        Assert.True(ok.IsSuccess);
        Assert.Equal("GODE561231HDFRRN00", profile.Curp);
        Assert.Equal("GODE561231GR8", profile.Rfc);

        Assert.Equal("hr.contract_end_indefinite", profile.Update(Data(contract: ContractType.Indefinite, end: new DateOnly(2027, 1, 1)), Now).Error!.Code);
    }

    [Fact]
    public void Un_documento_debe_ser_lo_que_dice_ser()
    {
        byte[] pdf = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31];
        var ok = EmployeeDocument.Create(Guid.NewGuid(), Guid.NewGuid(), DocumentType.Ine, "ine.pdf", "application/pdf", pdf, new DateOnly(2030, 1, 1), null, null, Now);
        Assert.True(ok.IsSuccess);
        Assert.Equal("Valid", ok.Value.StatusOn(new DateOnly(2026, 12, 10)));
        Assert.Equal("ExpiringSoon", ok.Value.StatusOn(new DateOnly(2029, 12, 15)));
        Assert.Equal("Expired", ok.Value.StatusOn(new DateOnly(2030, 1, 2)));

        // Un ejecutable renombrado a .pdf no pasa.
        byte[] exe = [0x4D, 0x5A, 0x90, 0x00, 0x03];
        Assert.Equal("hr.document_format", EmployeeDocument.Create(Guid.NewGuid(), Guid.NewGuid(), DocumentType.Ine, "ine.pdf", "application/pdf", exe, null, null, null, Now).Error!.Code);
    }

    [Fact]
    public void Las_plantillas_de_ingreso_y_salida_no_estan_vacias()
    {
        Assert.NotEmpty(ChecklistTask.OnboardingTemplate);
        Assert.NotEmpty(ChecklistTask.OffboardingTemplate);
        var task = ChecklistTask.Create(Guid.NewGuid(), Guid.NewGuid(), ChecklistKind.Onboarding, "Alta IMSS", 1);
        task.Mark(true, null, Now);
        Assert.True(task.IsDone);
        task.Mark(false, null, Now);
        Assert.False(task.IsDone);
    }

    private static ProfileData Data(string? curp = null, string? rfc = null, ContractType? contract = null, DateOnly? end = null) =>
        new(curp, rfc, null, null, null, null, null, null, null, null, null, null, contract, end, null);
}
