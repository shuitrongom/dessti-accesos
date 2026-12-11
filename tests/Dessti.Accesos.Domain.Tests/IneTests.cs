using Dessti.Accesos.Domain.Hr;

namespace Dessti.Accesos.Domain.Tests;

public class IneTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    // Persona ficticia: GODE561231HDFRRN00 (CURP válida) · clave de elector GODERN56123109H100.
    private const string Curp = "GODE561231HDFRRN00";
    private const string Key = "GODERN56123109H100";

    /// <summary>MRZ ficticia construida con los dígitos verificadores ICAO correctos.</summary>
    private static (string L1, string L2, string L3) Mrz(string cic = "123456789", string birth = "561231", string expiry = "301231")
    {
        var l1 = $"IDMEX{cic}{IneMrzParser.Check(cic)}<<0123456789012";
        var l2Body = $"{birth}{IneMrzParser.Check(birth)}M{expiry}{IneMrzParser.Check(expiry)}MEX<<<<<<<<<<<";
        var composite = IneMrzParser.Check(string.Concat(l1.AsSpan(5, 25), l2Body.AsSpan(0, 7), l2Body.AsSpan(8, 7), l2Body.AsSpan(18, 11)));
        var l2 = l2Body + composite;
        return (l1, l2, "GOMEZ<DIAZ<<ERNESTO<<<<<<<<<<<");
    }

    [Fact]
    public void Lee_la_mrz_y_valida_sus_digitos_verificadores()
    {
        var (l1, l2, l3) = Mrz();
        var mrz = IneMrzParser.Parse(l1, l2, l3);
        Assert.NotNull(mrz);
        Assert.True(mrz.AllChecksValid);
        Assert.Equal("123456789", mrz.DocumentNumber);
        Assert.Equal(new DateOnly(1956, 12, 31), mrz.BirthDate);
        Assert.Equal("GOMEZ DIAZ", mrz.Surnames);
        Assert.Equal("ERNESTO", mrz.GivenNames);

        // Un solo dígito alterado rompe la verificación.
        var tampered = IneMrzParser.Parse(l1.Replace("123456789", "123456788", StringComparison.Ordinal), l2, l3);
        Assert.False(tampered!.AllChecksValid);
    }

    [Fact]
    public void Una_credencial_coherente_y_vigente_queda_verificada()
    {
        var (l1, l2, l3) = Mrz();
        var data = new IneData("ERNESTO GOMEZ DIAZ", Curp, Key, "123456789", null, 2030, l1, l2, l3);
        var (status, checks) = IneValidator.Validate(data, "Ernesto Gómez Díaz", Today, duplicated: false);
        Assert.True(status == IneStatus.Verified, string.Join(" | ", checks.Where(c => !c.Passed).Select(c => c.Label)));
    }

    [Fact]
    public void Vencida_o_duplicada_se_rechaza_y_un_nombre_distinto_va_a_revision()
    {
        var (l1, l2, l3) = Mrz(expiry: "241231");
        var expired = IneValidator.Validate(new IneData("ERNESTO GOMEZ DIAZ", Curp, Key, "123456789", null, 2024, l1, l2, l3), "Ernesto Gómez Díaz", Today, false);
        Assert.Equal(IneStatus.Rejected, expired.Status);

        var (a, b, c) = Mrz();
        var duplicated = IneValidator.Validate(new IneData("ERNESTO GOMEZ DIAZ", Curp, Key, "123456789", null, 2030, a, b, c), "Ernesto Gómez Díaz", Today, true);
        Assert.Equal(IneStatus.Rejected, duplicated.Status);

        var otherPerson = IneValidator.Validate(new IneData("ERNESTO GOMEZ DIAZ", Curp, Key, "123456789", null, 2030, a, b, c), "María López Ruiz", Today, false);
        Assert.Equal(IneStatus.NeedsReview, otherPerson.Status);
    }

    [Fact]
    public void La_curp_y_la_clave_de_elector_deben_ser_de_la_misma_persona()
    {
        var (l1, l2, l3) = Mrz();
        var mismatch = IneValidator.Validate(new IneData(null, Curp, "GODERN70010109H100", "123456789", null, 2030, l1, l2, l3), "Ernesto Gómez Díaz", Today, false);
        Assert.Contains(mismatch.Checks, x => x.Code == "curp_key_match" && !x.Passed);
        Assert.NotEqual(IneStatus.Verified, mismatch.Status);
    }

    [Theory]
    [InlineData("Ernesto Gómez Díaz", "GOMEZ DIAZ ERNESTO", 1.0)]
    [InlineData("María de la Luz Pérez", "MARIA LUZ PEREZ", 1.0)]
    [InlineData("Ana López", "Pedro Ruiz", 0.0)]
    public void Compara_nombres_sin_acentos_ni_orden(string a, string b, double expected) =>
        Assert.Equal(expected, IneValidator.NameSimilarity(a, b), 2);
}
