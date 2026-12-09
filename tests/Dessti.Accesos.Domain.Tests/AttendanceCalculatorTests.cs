using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;

namespace Dessti.Accesos.Domain.Tests;

public class AttendanceCalculatorTests
{
    // México no usa horario de verano desde 2022: UTC-6 fijo.
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
    private static readonly DateOnly Monday = new(2026, 11, 2);

    private static readonly PolicyDay Workday = new(
        DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(18, 0), LateToleranceMinutes: 10, AbsenceThresholdMinutes: 30);

    private static AccessPunch Punch(AccessKind kind, int hour, int minute) =>
        new(kind, new DateTimeOffset(2026, 11, 2, hour, minute, 0, TimeSpan.FromHours(-6)).ToUniversalTime());

    private static AttendanceResult Run(
        IReadOnlyCollection<AccessPunch> punches,
        PolicyDay? day = null,
        bool holiday = false,
        bool closed = true,
        bool useDefaultDay = true) =>
        AttendanceCalculator.Calculate(Monday, Tz, useDefaultDay ? day ?? Workday : day, holiday, punches, closed);

    [Fact]
    public void Entrada_dentro_de_tolerancia_es_puntual()
    {
        var r = Run([Punch(AccessKind.CheckIn, 9, 10), Punch(AccessKind.CheckOut, 18, 0)]);

        Assert.Equal(AttendanceStatus.OnTime, r.Status);
        Assert.Equal(0, r.LateMinutes);
    }

    [Fact]
    public void Entrada_pasada_la_tolerancia_es_retardo()
    {
        var r = Run([Punch(AccessKind.CheckIn, 9, 20), Punch(AccessKind.CheckOut, 18, 0)]);

        Assert.Equal(AttendanceStatus.Late, r.Status);
        Assert.Equal(20, r.LateMinutes);
    }

    [Fact]
    public void Entrada_pasado_el_umbral_cuenta_como_falta()
    {
        var r = Run([Punch(AccessKind.CheckIn, 9, 45), Punch(AccessKind.CheckOut, 18, 0)]);

        Assert.Equal(AttendanceStatus.Absent, r.Status);
        Assert.Equal(45, r.LateMinutes);
    }

    [Fact]
    public void Sin_entrada_con_dia_cerrado_es_falta()
    {
        var r = Run([], closed: true);

        Assert.Equal(AttendanceStatus.Absent, r.Status);
    }

    [Fact]
    public void Sin_entrada_con_dia_abierto_queda_pendiente()
    {
        var r = Run([], closed: false);

        Assert.Equal(AttendanceStatus.Pending, r.Status);
    }

    [Fact]
    public void Dia_festivo_tiene_prioridad_sobre_el_horario()
    {
        var r = Run([], holiday: true);

        Assert.Equal(AttendanceStatus.Holiday, r.Status);
    }

    [Fact]
    public void Dia_no_laboral_es_descanso()
    {
        var rest = Workday with { IsWorkday = false };

        var r = Run([], rest);

        Assert.Equal(AttendanceStatus.RestDay, r.Status);
    }

    [Fact]
    public void Empleado_sin_politica_queda_sin_horario_y_no_se_confunde_con_descanso()
    {
        var r = Run([], useDefaultDay: false);

        Assert.Equal(AttendanceStatus.NoSchedule, r.Status);
    }

    [Fact]
    public void Los_cuatro_movimientos_quedan_registrados()
    {
        var r = Run(
        [
            Punch(AccessKind.CheckIn, 9, 0),
            Punch(AccessKind.MealStart, 14, 0),
            Punch(AccessKind.MealEnd, 15, 0),
            Punch(AccessKind.CheckOut, 18, 0),
        ]);

        Assert.NotNull(r.FirstCheckInUtc);
        Assert.NotNull(r.MealStartUtc);
        Assert.NotNull(r.MealEndUtc);
        Assert.NotNull(r.LastCheckOutUtc);
        Assert.Equal(Punch(AccessKind.MealStart, 14, 0).OccurredAtUtc, r.MealStartUtc);
    }

    [Fact]
    public void Comida_mas_larga_que_la_permitida_marca_el_exceso()
    {
        var withMeal = Workday with { MealMinutes = 45 };

        var r = Run(
        [
            Punch(AccessKind.CheckIn, 9, 0),
            Punch(AccessKind.MealStart, 14, 0),
            Punch(AccessKind.MealEnd, 15, 0),
            Punch(AccessKind.CheckOut, 18, 0),
        ], withMeal);

        Assert.Equal(15, r.MealOverMinutes);
    }

    [Fact]
    public void Comida_dentro_de_lo_permitido_no_marca_exceso()
    {
        var withMeal = Workday with { MealMinutes = 60 };

        var r = Run(
        [
            Punch(AccessKind.CheckIn, 9, 0),
            Punch(AccessKind.MealStart, 14, 0),
            Punch(AccessKind.MealEnd, 15, 0),
            Punch(AccessKind.CheckOut, 18, 0),
        ], withMeal);

        Assert.Equal(0, r.MealOverMinutes);
    }

    [Fact]
    public void Politica_sin_comida_definida_nunca_marca_exceso()
    {
        var r = Run(
        [
            Punch(AccessKind.CheckIn, 9, 0),
            Punch(AccessKind.MealStart, 12, 0),
            Punch(AccessKind.MealEnd, 15, 0),
            Punch(AccessKind.CheckOut, 18, 0),
        ]);

        Assert.Equal(0, r.MealOverMinutes);
    }

    [Fact]
    public void Horas_trabajadas_descuentan_la_comida()
    {
        var r = Run(
        [
            Punch(AccessKind.CheckIn, 9, 0),
            Punch(AccessKind.MealStart, 14, 0),
            Punch(AccessKind.MealEnd, 15, 0),
            Punch(AccessKind.CheckOut, 18, 0),
        ]);

        // 9 horas de presencia menos 1 hora de comida.
        Assert.Equal(8 * 60, r.WorkedMinutes);
    }

    [Fact]
    public void Salida_anticipada_se_calcula_contra_el_horario()
    {
        var r = Run([Punch(AccessKind.CheckIn, 9, 0), Punch(AccessKind.CheckOut, 17, 15)]);

        Assert.Equal(45, r.EarlyLeaveMinutes);
    }

    [Fact]
    public void Entrada_sin_salida_en_dia_cerrado_marca_salida_faltante()
    {
        var r = Run([Punch(AccessKind.CheckIn, 9, 0)], closed: true);

        Assert.True(r.MissingCheckOut);
        Assert.Equal(0, r.WorkedMinutes);
    }

    [Fact]
    public void Entrada_sin_salida_en_dia_abierto_no_es_anomalia()
    {
        var r = Run([Punch(AccessKind.CheckIn, 9, 0)], closed: false);

        Assert.False(r.MissingCheckOut);
    }

    [Fact]
    public void La_zona_horaria_define_la_hora_local_de_entrada()
    {
        // 15:05 UTC = 09:05 en Ciudad de México => puntual. Si se interpretara en UTC sería retardo.
        var punch = new AccessPunch(AccessKind.CheckIn, new DateTimeOffset(2026, 11, 2, 15, 5, 0, TimeSpan.Zero));

        var r = Run([punch]);

        Assert.Equal(AttendanceStatus.OnTime, r.Status);
    }

    [Fact]
    public void El_orden_de_los_registros_recibidos_no_altera_el_resultado()
    {
        var a = Run([Punch(AccessKind.CheckOut, 18, 0), Punch(AccessKind.CheckIn, 9, 20)]);
        var b = Run([Punch(AccessKind.CheckIn, 9, 20), Punch(AccessKind.CheckOut, 18, 0)]);

        Assert.Equal(a, b);
    }
}
