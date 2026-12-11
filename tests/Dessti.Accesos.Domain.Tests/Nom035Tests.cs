using Dessti.Accesos.Domain.Hr;

namespace Dessti.Accesos.Domain.Tests;

public class Nom035Tests
{
    [Fact]
    public void Las_guias_tienen_el_numero_oficial_de_preguntas_y_cada_item_esta_en_un_dominio()
    {
        Assert.Equal(20, Nom035.GuideI.Length);
        Assert.Equal(46, Nom035.GuideII.Length);
        Assert.Equal(72, Nom035.GuideIII.Length);

        Assert.Equal(Enumerable.Range(1, 46), Nom035.GuideIIDomains.SelectMany(d => d.Items).Order());
        Assert.Equal(Enumerable.Range(1, 46), Nom035.GuideIICategories.SelectMany(c => c.Items).Order());
        Assert.Equal(Enumerable.Range(1, 72), Nom035.GuideIIIDomains.SelectMany(d => d.Items).Order());
        Assert.Equal(Enumerable.Range(1, 72), Nom035.GuideIIICategories.SelectMany(c => c.Items).Order());
    }

    [Fact]
    public void Guia_I_canaliza_segun_el_criterio_de_la_norma()
    {
        var none = Enumerable.Repeat(false, 20).ToList();
        Assert.False(Nom035.GuideIRequiresClinical(none));

        // Sí en la Sección I y un Sí en la II: requiere atención.
        var withMemories = none.ToList();
        withMemories[1] = true;
        withMemories[6] = true;
        Assert.True(Nom035.GuideIRequiresClinical(withMemories));

        // Sí en la Sección I y solo dos en la III: no basta.
        var twoAvoidance = none.ToList();
        twoAvoidance[0] = true;
        twoAvoidance[8] = true;
        twoAvoidance[9] = true;
        Assert.False(Nom035.GuideIRequiresClinical(twoAvoidance));
        twoAvoidance[10] = true;
        Assert.True(Nom035.GuideIRequiresClinical(twoAvoidance));

        // Sin acontecimiento en la Sección I no cuenta lo demás.
        var noEvent = Enumerable.Repeat(true, 20).ToList();
        for (var i = 0; i < 6; i++)
        {
            noEvent[i] = false;
        }

        Assert.False(Nom035.GuideIRequiresClinical(noEvent));
    }

    [Fact]
    public void Guia_III_todo_favorable_da_riesgo_nulo_y_todo_desfavorable_muy_alto()
    {
        var favorable = AnswersFor(Nom035.GuideIII, worst: false);
        var good = Nom035.Score(Nom035Guide.III, favorable, true, true).Value;
        Assert.Equal(0, good.FinalScore);
        Assert.Equal(Nom035Level.Null, good.FinalLevel);

        var unfavorable = AnswersFor(Nom035.GuideIII, worst: true);
        var bad = Nom035.Score(Nom035Guide.III, unfavorable, true, true).Value;
        Assert.Equal(72 * 4, bad.FinalScore);
        Assert.Equal(Nom035Level.VeryHigh, bad.FinalLevel);
        Assert.All(bad.Domains, d => Assert.Equal(Nom035Level.VeryHigh, d.Level));
    }

    [Fact]
    public void Los_items_condicionados_no_cuentan_si_no_aplican_y_falta_una_respuesta_es_error()
    {
        var unfavorable = AnswersFor(Nom035.GuideII, worst: true);
        var full = Nom035.Score(Nom035Guide.II, unfavorable, true, true).Value.FinalScore;
        var noCustomersNoTeam = Nom035.Score(Nom035Guide.II, unfavorable, false, false).Value.FinalScore;
        Assert.Equal(full - (6 * 4), noCustomersNoTeam);

        var missing = new Dictionary<int, int>(unfavorable);
        missing.Remove(10);
        Assert.Equal("nom035.incomplete", Nom035.Score(Nom035Guide.II, missing, true, true).Error!.Code);
    }

    [Theory]
    [InlineData(19, Nom035Level.Null)]
    [InlineData(20, Nom035Level.Low)]
    [InlineData(45, Nom035Level.Medium)]
    [InlineData(70, Nom035Level.High)]
    [InlineData(90, Nom035Level.VeryHigh)]
    public void Rangos_de_la_calificacion_final_guia_II(int score, Nom035Level expected) =>
        Assert.Equal(expected, Nom035.Level(score, [20, 45, 70, 90]));

    /// <summary>Opción que da 0 puntos (favorable) o 4 puntos (desfavorable) en cada ítem.</summary>
    private static Dictionary<int, int> AnswersFor(Nom035Item[] items, bool worst)
    {
        var answers = new Dictionary<int, int>();
        foreach (var item in items)
        {
            // Probar ambas opciones extremas y quedarse con la que da el puntaje buscado.
            var single = new Dictionary<int, int>(items.ToDictionary(i => i.Number, _ => 0)) { [item.Number] = 0 };
            var guide = items.Length == 46 ? Nom035Guide.II : Nom035Guide.III;
            var scoreAt0 = Nom035.Score(guide, single, true, true).Value.FinalScore;
            single[item.Number] = 4;
            var scoreAt4 = Nom035.Score(guide, single, true, true).Value.FinalScore;
            var zeroIsWorse = scoreAt0 > scoreAt4;
            answers[item.Number] = worst == zeroIsWorse ? 0 : 4;
        }

        return answers;
    }
}
