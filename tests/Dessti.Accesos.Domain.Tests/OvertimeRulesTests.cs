using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Compliance;

namespace Dessti.Accesos.Domain.Tests;

public class OvertimeRulesTests
{
    private static readonly DateOnly Monday = new(2026, 11, 2);

    private static WeekCompliance Week(OvertimeRules? rules, int worked, int authorized = 0) =>
        OvertimeCalculator.Evaluate(
            Monday,
            [new ComplianceDayInput(Monday, worked, 480, true, authorized, rules)],
            isMinor: false);

    [Fact]
    public void Sin_reglas_todo_el_excedente_cuenta_como_antes()
    {
        var week = Week(null, 500);
        Assert.Equal(20, week.DoubleMinutes);
        Assert.Equal(20, week.UnauthorizedOvertimeMinutes);
    }

    [Fact]
    public void El_minimo_descarta_excedentes_pequenos()
    {
        var rules = new OvertimeRules(ThresholdMinutes: 30);
        Assert.Equal(0, Week(rules, 500).OvertimeMinutes);
        Assert.Equal(40, Week(rules, 520).OvertimeMinutes);
    }

    [Fact]
    public void El_redondeo_va_hacia_abajo_en_bloques()
    {
        var rules = new OvertimeRules(RoundingMinutes: 15);
        Assert.Equal(30, Week(rules, 480 + 44).DoubleMinutes);
        Assert.Equal(45, Week(rules, 480 + 45).DoubleMinutes);
    }

    [Fact]
    public void Exigir_autorizacion_solo_paga_lo_autorizado_y_reporta_el_resto()
    {
        var rules = new OvertimeRules(RequireAuthorization: true);

        var none = Week(rules, 540);
        Assert.Equal(0, none.OvertimeMinutes);
        Assert.Equal(60, none.UnauthorizedOvertimeMinutes);

        var partial = Week(rules, 540, authorized: 40);
        Assert.Equal(40, partial.DoubleMinutes);
        Assert.Equal(20, partial.UnauthorizedOvertimeMinutes);

        var full = Week(rules, 540, authorized: 120);
        Assert.Equal(60, full.DoubleMinutes);
        Assert.Equal(0, full.UnauthorizedOvertimeMinutes);
    }

    [Fact]
    public void Valida_minimo_y_redondeo()
    {
        Assert.NotNull(new OvertimeRules(ThresholdMinutes: 121).Validate());
        Assert.NotNull(new OvertimeRules(RoundingMinutes: 7).Validate());
        Assert.Null(new OvertimeRules(true, 15, 15).Validate());
    }

    [Fact]
    public void Una_politica_conserva_las_reglas_si_no_se_envian_al_editar()
    {
        var days = new[] { new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 30, 60) };
        var policy = AttendancePolicy.Create(Guid.NewGuid(), "General", days, new OvertimeRules(true, 20, 15)).Value;

        Assert.True(policy.Update("General", days).IsSuccess);
        Assert.Equal(new OvertimeRules(true, 20, 15), policy.Overtime);

        Assert.True(policy.Update("General", days, new OvertimeRules()).IsSuccess);
        Assert.Equal(OvertimeRules.Default, policy.Overtime);
    }
}
