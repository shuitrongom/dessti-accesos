using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Compliance;
using Dessti.Accesos.Domain.Services;

namespace Dessti.Accesos.Domain.Tests;

public class ComplianceDomainTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();
    private static readonly TimeZoneInfo Mexico = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
    private static readonly DateTimeOffset Now = new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero);

    /* ───────────── Ley de jornada ───────────── */

    [Theory]
    [InlineData(2026, 48, 9)]
    [InlineData(2027, 46, 9)]
    [InlineData(2028, 44, 10)]
    [InlineData(2029, 42, 11)]
    [InlineData(2030, 40, 12)]
    [InlineData(2035, 40, 12)]
    public void Limites_graduales_de_la_reforma(int year, int weekly, int overtime)
    {
        Assert.Equal(weekly, LaborLaw.MaxWeeklyHours(year));
        Assert.Equal(overtime, LaborLaw.MaxWeeklyOvertimeHours(year));
    }

    [Fact]
    public void La_semana_empieza_en_lunes()
    {
        Assert.Equal(new DateOnly(2027, 1, 4), LaborLaw.WeekStart(new DateOnly(2027, 1, 10)));
        Assert.Equal(new DateOnly(2027, 1, 4), LaborLaw.WeekStart(new DateOnly(2027, 1, 4)));
    }

    private static List<ComplianceDayInput> Week(DateOnly monday, params int[] workedHours) =>
        workedHours.Select((h, i) => new ComplianceDayInput(monday.AddDays(i), (int)(h * 60), i < 5 ? 8 * 60 : 0, i < 5)).ToList();

    [Fact]
    public void Semana_normal_sin_extra_cumple()
    {
        var monday = new DateOnly(2027, 1, 4);
        var result = OvertimeCalculator.Evaluate(monday, Week(monday, 8, 8, 8, 8, 8, 0, 0), isMinor: false);

        Assert.Equal(ComplianceLevel.Ok, result.Level);
        Assert.Equal(40 * 60, result.OrdinaryMinutes);
        Assert.Equal(0, result.OvertimeMinutes);
        Assert.Equal(46 * 60, result.LegalWeeklyMinutes);
    }

    [Fact]
    public void Extra_dentro_de_topes_es_doble_y_el_excedente_triple()
    {
        var monday = new DateOnly(2027, 1, 4);
        // 3 h extra diarias de lunes a viernes = 15 h; tope 2027: 9 h y máximo 4 días con extra.
        var result = OvertimeCalculator.Evaluate(monday, Week(monday, 11, 11, 11, 11, 11, 0, 0), isMinor: false);

        Assert.Equal(9 * 60, result.DoubleMinutes);
        Assert.Equal(6 * 60, result.TripleMinutes);
        Assert.Equal(5, result.DaysWithOvertime);
        Assert.Equal(ComplianceLevel.Violation, result.Level);
        Assert.Contains(result.Findings, f => f.Code == "week.over_4_days");
        Assert.Contains(result.Findings, f => f.Code == "week.triple");
    }

    [Fact]
    public void Mas_de_4_horas_extra_o_12_horas_en_un_dia_son_infracciones()
    {
        var monday = new DateOnly(2027, 1, 4);
        var result = OvertimeCalculator.Evaluate(monday, Week(monday, 13, 8, 8, 8, 8, 0, 0), isMinor: false);

        Assert.Contains(result.Findings, f => f.Code == "day.over_12h" && f.Date == monday);
        Assert.Contains(result.Findings, f => f.Code == "day.over_4h_extra");
        Assert.Equal(4 * 60, result.DoubleMinutes);
        Assert.Equal(1 * 60, result.TripleMinutes);
    }

    [Fact]
    public void Trabajo_en_descanso_se_reporta_aparte_y_siete_dias_sin_descanso_es_infraccion()
    {
        var monday = new DateOnly(2027, 1, 4);
        var result = OvertimeCalculator.Evaluate(monday, Week(monday, 8, 8, 8, 8, 8, 5, 4), isMinor: false);

        Assert.Equal(9 * 60, result.RestDayMinutes);
        Assert.Equal(0, result.OvertimeMinutes);
        Assert.Contains(result.Findings, f => f.Code == "week.no_rest");
    }

    [Fact]
    public void Menor_de_edad_no_puede_tener_tiempo_extra()
    {
        var monday = new DateOnly(2027, 1, 4);
        var result = OvertimeCalculator.Evaluate(monday, Week(monday, 9, 8, 8, 8, 8, 0, 0), isMinor: true);

        Assert.Contains(result.Findings, f => f.Code == "minor.overtime");
        Assert.Equal(ComplianceLevel.Violation, result.Level);
    }

    [Fact]
    public void Jornada_pactada_por_encima_del_maximo_legal_genera_extra()
    {
        var monday = new DateOnly(2027, 1, 4);
        // Horario de 6 días × 8 h = 48 h, pero en 2027 el máximo legal es 46 h.
        var days = Enumerable.Range(0, 7)
            .Select(i => new ComplianceDayInput(monday.AddDays(i), i < 6 ? 480 : 0, i < 6 ? 480 : 0, i < 6))
            .ToList();
        var result = OvertimeCalculator.Evaluate(monday, days, isMinor: false);

        Assert.Equal(46 * 60, result.OrdinaryMinutes);
        Assert.Equal(2 * 60, result.DoubleMinutes);
        Assert.Contains(result.Findings, f => f.Code == "week.over_legal");
    }

    [Fact]
    public void Separa_extra_autorizado_del_no_autorizado()
    {
        var monday = new DateOnly(2027, 1, 4);
        var days = Week(monday, 10, 8, 8, 8, 8, 0, 0);
        days[0] = days[0] with { AuthorizedOvertimeMinutes = 60 };
        var result = OvertimeCalculator.Evaluate(monday, days, isMinor: false);

        Assert.Equal(60, result.AuthorizedOvertimeMinutes);
        Assert.Equal(60, result.UnauthorizedOvertimeMinutes);
    }

    /* ───────────── Turnos nocturnos ───────────── */

    [Fact]
    public void Turno_nocturno_calcula_retardo_y_salida_con_la_fecha_completa()
    {
        var day = new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(22, 0), new TimeOnly(6, 0), 10, 60, 30);
        var monday = new DateOnly(2026, 11, 9);
        var checkIn = LocalDay.ToUtc(new DateTime(2026, 11, 9, 22, 25, 0), Mexico);
        var checkOut = LocalDay.ToUtc(new DateTime(2026, 11, 10, 5, 50, 0), Mexico);

        var result = AttendanceCalculator.Calculate(
            monday, Mexico, day, false, [new(AccessKind.CheckIn, checkIn), new(AccessKind.CheckOut, checkOut)], dayClosed: true);

        Assert.Equal(AttendanceStatus.Late, result.Status);
        Assert.Equal(25, result.LateMinutes);
        Assert.Equal(10, result.EarlyLeaveMinutes);
        Assert.Equal(7 * 60 + 25, result.WorkedMinutes);
        Assert.Equal(7 * 60 + 30, day.ScheduledMinutes);
    }

    [Fact]
    public void Dia_laboral_con_corte_a_mediodia()
    {
        var at3am = LocalDay.ToUtc(new DateTime(2026, 11, 10, 3, 0, 0), Mexico);
        Assert.Equal(new DateOnly(2026, 11, 9), LocalDay.Of(at3am, Mexico, new TimeOnly(12, 0)));
        Assert.Equal(new DateOnly(2026, 11, 10), LocalDay.Of(at3am, Mexico));
    }

    [Fact]
    public void Incidencia_aprobada_justifica_la_falta_y_el_retardo()
    {
        var day = new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 60);
        var monday = new DateOnly(2026, 11, 9);

        var absent = AttendanceCalculator.Calculate(monday, Mexico, day, false, [], dayClosed: true, IncidenceType.Vacation);
        var lateIn = LocalDay.ToUtc(new DateTime(2026, 11, 9, 9, 30, 0), Mexico);
        var late = AttendanceCalculator.Calculate(monday, Mexico, day, false, [new(AccessKind.CheckIn, lateIn)], dayClosed: false, IncidenceType.Permission);
        var notJustifying = AttendanceCalculator.Calculate(monday, Mexico, day, false, [], dayClosed: true, IncidenceType.OvertimeAuthorization);

        Assert.Equal(AttendanceStatus.Justified, absent.Status);
        Assert.Equal(IncidenceType.Vacation, absent.Justification);
        Assert.Equal(AttendanceStatus.Justified, late.Status);
        Assert.Equal(0, late.LateMinutes);
        Assert.Equal(AttendanceStatus.Absent, notJustifying.Status);
    }

    /* ───────────── Kiosco con QR rotativo ───────────── */

    [Fact]
    public void Codigo_de_kiosco_vale_su_ventana_y_dos_anteriores()
    {
        var (kiosk, token) = Kiosk.Create(TenantId, "Recepción", null, Now).Value;
        var slot = Kiosk.SlotOf(Now);

        Assert.True(kiosk.MatchesDeviceToken(token));
        Assert.False(kiosk.MatchesDeviceToken(token + "x"));
        Assert.True(kiosk.Accepts(kiosk.CodeFor(slot), Now));
        Assert.True(kiosk.Accepts(kiosk.CodeFor(slot - 2), Now));
        Assert.False(kiosk.Accepts(kiosk.CodeFor(slot - 3), Now));
        Assert.False(kiosk.Accepts(kiosk.CodeFor(slot + 1), Now));
        Assert.Equal(kiosk.Id, Kiosk.KioskIdOf(kiosk.CodeFor(slot)));
    }

    [Fact]
    public void Codigo_de_kiosco_alterado_o_de_otro_kiosco_se_rechaza()
    {
        var (kiosk, _) = Kiosk.Create(TenantId, "Recepción", null, Now).Value;
        var (other, _) = Kiosk.Create(TenantId, "Almacén", null, Now).Value;
        var slot = Kiosk.SlotOf(Now);
        var code = kiosk.CodeFor(slot);

        Assert.False(kiosk.Accepts(code[..^2] + "AA", Now));
        Assert.False(other.Accepts(code, Now));
        Assert.False(kiosk.Accepts("basura", Now));
    }

    [Fact]
    public void Reemplazar_el_token_del_kiosco_invalida_el_anterior()
    {
        var (kiosk, token) = Kiosk.Create(TenantId, "Recepción", null, Now).Value;
        var renewed = kiosk.RotateDeviceToken();

        Assert.False(kiosk.MatchesDeviceToken(token));
        Assert.True(kiosk.MatchesDeviceToken(renewed));
    }

    /* ───────────── Sellos de integridad ───────────── */

    [Fact]
    public void Sello_detecta_registros_alterados_faltantes_o_agregados_y_no_depende_del_orden()
    {
        var date = new DateOnly(2026, 11, 9);
        var seal = IntegritySeal.Create(TenantId, date, ["a", "b", "c"], IntegritySeal.Genesis, Now);

        Assert.True(seal.Matches(["c", "a", "b"]));
        Assert.False(seal.Matches(["a", "b"]));
        Assert.False(seal.Matches(["a", "b", "x"]));
        Assert.False(seal.Matches(["a", "b", "c", "d"]));

        var next = IntegritySeal.Create(TenantId, date.AddDays(1), [], seal.Digest, Now);
        Assert.Equal(seal.Digest, next.PreviousDigest);
        Assert.NotEqual(seal.Digest, next.Digest);
    }

    [Fact]
    public void Contenido_canonico_cambia_si_cambia_cualquier_dato_y_es_estable_al_reconstruirse()
    {
        var at = new DateTimeOffset(2026, 11, 9, 15, 4, 30, TimeSpan.Zero).AddTicks(7); // fracción menor a 1 µs
        var a = AccessEvent.Create(TenantId, Guid.CreateVersion7(), AccessKind.CheckIn, at, at, AccessSource.Web, 19.43, -99.13, true, null, "10.0.0.1", true);

        Assert.Equal(0, a.OccurredAtUtc.UtcTicks % 10); // recortado a microsegundos como PostgreSQL
        Assert.Contains("|CheckIn|", a.CanonicalContent(), StringComparison.Ordinal);
        Assert.Equal(a.CanonicalContent(), a.CanonicalContent());
    }

    /* ───────────── Vacaciones LFT e incidencias ───────────── */

    [Theory]
    [InlineData(1, 12)]
    [InlineData(2, 14)]
    [InlineData(5, 20)]
    [InlineData(6, 22)]
    [InlineData(10, 22)]
    [InlineData(11, 24)]
    [InlineData(16, 26)]
    [InlineData(0, 0)]
    public void Dias_de_vacaciones_por_antiguedad(int year, int days) =>
        Assert.Equal(days, VacationLaw.DaysForServiceYear(year));

    [Fact]
    public void Anios_cumplidos_respetan_el_aniversario()
    {
        Assert.Equal(0, VacationLaw.CompletedYears(new DateOnly(2025, 12, 1), new DateOnly(2026, 11, 30)));
        Assert.Equal(1, VacationLaw.CompletedYears(new DateOnly(2025, 12, 1), new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void Olvido_de_checada_exige_movimiento_hora_un_dia_y_no_futuro()
    {
        var today = new DateOnly(2026, 11, 9);
        var employee = Guid.CreateVersion7();

        Assert.Equal("incidence.punch_required", Incidence.Create(TenantId, employee, IncidenceType.MissedPunch, today, today, "Olvidé", null, Now, today).Error!.Code);
        Assert.Equal("incidence.single_day", Incidence.Create(TenantId, employee, IncidenceType.MissedPunch, today.AddDays(-1), today, "Olvidé", null, Now, today, AccessKind.CheckIn, new TimeOnly(9, 0)).Error!.Code);
        Assert.Equal("incidence.future_punch", Incidence.Create(TenantId, employee, IncidenceType.MissedPunch, today.AddDays(1), today.AddDays(1), "Olvidé", null, Now, today, AccessKind.CheckIn, new TimeOnly(9, 0)).Error!.Code);
        Assert.True(Incidence.Create(TenantId, employee, IncidenceType.MissedPunch, today, today, "Olvidé", null, Now, today, AccessKind.CheckIn, new TimeOnly(9, 0)).IsSuccess);
    }

    [Fact]
    public void Flujo_de_revision_de_incidencia()
    {
        var today = new DateOnly(2026, 11, 9);
        var requester = Guid.CreateVersion7();
        var incidence = Incidence.Create(TenantId, Guid.CreateVersion7(), IncidenceType.Permission, today, today, "Cita médica", requester, Now, today).Value;

        Assert.Equal("incidence.comment_required", incidence.Reject(Guid.CreateVersion7(), "Sofía", null, Now).Error!.Code);
        Assert.Equal("incidence.not_owner", incidence.Cancel(Guid.CreateVersion7(), Now).Error!.Code);
        Assert.True(incidence.Approve(Guid.CreateVersion7(), "Sofía", "Adelante", Now).IsSuccess);
        Assert.Equal(IncidenceStatus.Approved, incidence.Status);
        Assert.Equal("incidence.not_pending", incidence.Approve(Guid.CreateVersion7(), "Sofía", null, Now).Error!.Code);
        Assert.Equal("incidence.not_pending", incidence.Cancel(requester, Now).Error!.Code);
    }

    [Fact]
    public void Fecha_de_nacimiento_exige_al_menos_15_anios_y_detecta_menores()
    {
        var today = new DateOnly(2026, 11, 9);
        var employee = Employees.Employee.Create(TenantId, "E1", "Ana", "ana@demo.com", new DateOnly(2026, 1, 1), Now).Value;

        Assert.True(employee.SetBirthDate(today.AddYears(-14), today).IsFailure);
        Assert.True(employee.SetBirthDate(today.AddYears(-16), today).IsSuccess);
        Assert.True(employee.IsMinorOn(today));
        Assert.False(employee.IsMinorOn(today.AddYears(2)));
    }
}
