using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Compliance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Application.Incidences;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Compliance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Services;
using Dessti.Accesos.Domain.Tenants;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dessti.Accesos.Application.Tests;

/// <summary>Incidencias, cumplimiento LFT, integridad, kiosco, precisión del GPS, equipos autorizados, turnos nocturnos y rol de turnos.</summary>
public class ComplianceSuiteTests
{
    private static readonly TimeZoneInfo Mexico = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");

    // Martes 10 de noviembre de 2026, 15:00 en Ciudad de México.
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 21, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Monday = new(2026, 11, 9);

    private readonly FakeStore _store = new();
    private readonly FakeEmail _email = new();
    private readonly FakeAuth _auth = new();
    private readonly Tenant _tenant;
    private readonly AttendancePolicy _policy;
    private readonly Employee _supervisor;
    private readonly Employee _employee;

    public ComplianceSuiteTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddYears(-3)).Value;
        _store.Tenant = _tenant;
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        _policy = AttendancePolicy.Create(
            _tenant.Id,
            "Oficina",
            Enum.GetValues<DayOfWeek>().Select(d => new PolicyDay(d, weekdays.Contains(d), new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 60, 60))).Value;
        _store.Policies.Add(_policy);

        _supervisor = Add("S1", "Sofía Supervisora");
        _employee = Add("E1", "Ernesto Empleado");
        _employee.AssignManager(_supervisor.Id);
        _auth.RolesByEmployee[_supervisor.Id] = Roles.Supervisor;
    }

    private Employee Add(string number, string name)
    {
        var e = Employee.Create(_tenant.Id, number, name, $"{number.ToLowerInvariant()}@demo.com", new DateOnly(2024, 1, 1), Now.AddYears(-3)).Value;
        e.AssignPolicy(_policy.Id);
        _store.EmployeeList.Add(e);
        return e;
    }

    private FakeUser EmployeeUser(Employee e, string? userAgent = null) => new()
    {
        TenantId = _tenant.Id,
        EmployeeId = e.Id,
        Roles = [Roles.Employee],
        UserAgent = userAgent ?? "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Safari/537.36",
    };

    private FakeUser SupervisorUser() => new() { TenantId = _tenant.Id, EmployeeId = _supervisor.Id, Roles = [Roles.Supervisor] };

    private FakeUser AdminUser() => new() { TenantId = _tenant.Id, Roles = [Roles.Admin] };

    private IncidenceHandlers Incidences(FakeUser user, DateTimeOffset? now = null)
    {
        var clock = new FakeClock(now ?? Now);
        return new IncidenceHandlers(
            _store, _store, _store, _store, _store, Build.Attendance(_store, clock), Build.Schedules(_store), user,
            new TeamScope(_store, user), _store, _email, new FakeEmailComposer(), new FakeUrls(), NullLogger<IncidenceHandlers>.Instance, clock);
    }

    private static DateTimeOffset Local(DateOnly date, int hour, int minute = 0) => LocalDay.ToUtc(date.ToDateTime(new TimeOnly(hour, minute)), Mexico);

    private void Saved(Employee e, AccessKind kind, DateTimeOffset at, AccessSource source = AccessSource.Web) =>
        _store.SavedEvents.Add(AccessEvent.Create(_tenant.Id, e.Id, kind, at, at, source, selfService: true));

    /* ───────────── Incidencias ───────────── */

    [Fact]
    public async Task Olvido_de_checada_aprobado_agrega_el_movimiento_sin_tocar_los_existentes()
    {
        Saved(_employee, AccessKind.CheckIn, Local(Monday, 9, 0));
        var request = await Incidences(EmployeeUser(_employee)).CreateAsync(
            new CreateIncidenceCommand(null, IncidenceType.MissedPunch, Monday, Monday, "Olvidé checar la salida", AccessKind.CheckOut, new TimeOnly(18, 5)),
            CancellationToken.None);
        Assert.True(request.IsSuccess);
        Assert.Contains(_email.Sent, m => m.ToEmail == _supervisor.Email);

        var approved = await Incidences(SupervisorUser()).ApproveAsync(request.Value.Id, "Ok", CancellationToken.None);

        Assert.True(approved.IsSuccess);
        Assert.Equal(IncidenceStatus.Approved, approved.Value.Status);
        var correction = Assert.Single(_store.SavedEvents, e => e.Source == AccessSource.Correction);
        Assert.Equal(AccessKind.CheckOut, correction.Kind);
        Assert.Equal(request.Value.Id, correction.IncidenceId);
        Assert.False(correction.SelfService);
        var day = Assert.Single(_store.SavedDays, d => d.EmployeeId == _employee.Id && d.Date == Monday);
        Assert.Equal(Local(Monday, 18, 5), day.LastCheckOutUtc);
        Assert.Contains(_email.Sent, m => m.ToEmail == _employee.Email && m.Subject.Contains("aprobada", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Olvido_de_checada_fuera_de_orden_se_rechaza()
    {
        Saved(_employee, AccessKind.CheckIn, Local(Monday, 9, 0));

        var result = await Incidences(EmployeeUser(_employee)).CreateAsync(
            new CreateIncidenceCommand(null, IncidenceType.MissedPunch, Monday, Monday, "Salida", AccessKind.CheckOut, new TimeOnly(8, 0)),
            CancellationToken.None);

        Assert.Equal("incidence.punch_out_of_order", result.Error!.Code);
    }

    [Fact]
    public async Task Nadie_aprueba_sus_propias_solicitudes_salvo_un_administrador()
    {
        var mine = await Incidences(SupervisorUser()).CreateAsync(
            new CreateIncidenceCommand(null, IncidenceType.Permission, Monday, Monday, "Trámite"), CancellationToken.None);
        var employeeTry = await Incidences(EmployeeUser(_employee)).CreateAsync(
            new CreateIncidenceCommand(null, IncidenceType.Permission, Monday, Monday, "Trámite"), CancellationToken.None);

        Assert.Equal("incidence.cannot_review", (await Incidences(SupervisorUser()).ApproveAsync(mine.Value.Id, null, CancellationToken.None)).Error!.Code);
        Assert.Equal("incidence.cannot_review", (await Incidences(EmployeeUser(_employee)).ApproveAsync(employeeTry.Value.Id, null, CancellationToken.None)).Error!.Code);
        Assert.True((await Incidences(AdminUser()).ApproveAsync(mine.Value.Id, null, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Administrador_asigna_horas_extra_aprobadas_en_un_paso_y_el_supervisor_no()
    {
        var assign = new CreateIncidenceCommand(_employee.Id, IncidenceType.OvertimeAuthorization, Monday, Monday, "Cierre de mes", Minutes: 120, ApproveNow: true);

        var byAdmin = await Incidences(AdminUser()).CreateAsync(assign, CancellationToken.None);
        var bySupervisor = await Incidences(SupervisorUser()).CreateAsync(assign with { FromDate = Monday.AddDays(1), ToDate = Monday.AddDays(1) }, CancellationToken.None);

        Assert.True(byAdmin.IsSuccess, byAdmin.Error?.Message);
        Assert.Equal(IncidenceStatus.Approved, byAdmin.Value.Status);
        Assert.Equal("incidence.approve_now_forbidden", bySupervisor.Error!.Code);
    }

    [Fact]
    public async Task Justificante_aprobado_convierte_la_falta_en_dia_justificado()
    {
        // Lunes sin entrada: el cierre lo marca como falta.
        await Build.Attendance(_store, new FakeClock(Now)).RecalculateAsync(_tenant.Id, _employee.Id, Monday, CancellationToken.None);
        await _store.SaveChangesAsync(CancellationToken.None);
        Assert.Equal(AttendanceStatus.Absent, Assert.Single(_store.SavedDays).Status);

        var request = await Incidences(EmployeeUser(_employee)).CreateAsync(
            new CreateIncidenceCommand(null, IncidenceType.AbsenceJustification, Monday, Monday, "Consulta IMSS"), CancellationToken.None);
        await Incidences(SupervisorUser()).ApproveAsync(request.Value.Id, null, CancellationToken.None);

        var day = Assert.Single(_store.SavedDays);
        Assert.Equal(AttendanceStatus.Justified, day.Status);
        Assert.Equal(IncidenceType.AbsenceJustification, day.Justification);
    }

    [Fact]
    public async Task Vacaciones_respetan_el_saldo_de_la_ley_y_no_se_duplican()
    {
        var handler = Incidences(EmployeeUser(_employee));
        var balance = await handler.VacationBalanceAsync(null, CancellationToken.None);
        Assert.Equal(2, balance.Value.ServiceYear);
        Assert.Equal(14, balance.Value.Entitled);

        // Lunes 16 a viernes 20 de noviembre: 5 días hábiles (el fin de semana no cuenta).
        var week = await handler.CreateAsync(
            new CreateIncidenceCommand(null, IncidenceType.Vacation, new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 22), "Viaje"), CancellationToken.None);
        Assert.True(week.IsSuccess);
        Assert.Equal(9, (await handler.VacationBalanceAsync(null, CancellationToken.None)).Value.Available);

        var duplicate = await handler.CreateAsync(
            new CreateIncidenceCommand(null, IncidenceType.Permission, new DateOnly(2026, 11, 18), new DateOnly(2026, 11, 18), "Otro"), CancellationToken.None);
        Assert.Equal("incidence.duplicate", duplicate.Error!.Code);

        var tooMany = await handler.CreateAsync(
            new CreateIncidenceCommand(null, IncidenceType.Vacation, new DateOnly(2026, 11, 23), new DateOnly(2026, 12, 6), "Más"), CancellationToken.None);
        Assert.Equal("incidence.vacation_exceeded", tooMany.Error!.Code);
    }

    [Fact]
    public async Task Bandeja_por_aprobar_del_supervisor_muestra_su_equipo_sin_las_suyas()
    {
        await Incidences(EmployeeUser(_employee)).CreateAsync(new CreateIncidenceCommand(null, IncidenceType.Permission, Monday, Monday, "A"), CancellationToken.None);
        await Incidences(SupervisorUser()).CreateAsync(new CreateIncidenceCommand(null, IncidenceType.Permission, Monday, Monday, "B"), CancellationToken.None);

        var inbox = await Incidences(SupervisorUser()).ListAsync(new IncidenceQuery(null, null, null, null, null, ToReview: true), CancellationToken.None);

        var item = Assert.Single(inbox.Value.Items);
        Assert.Equal(_employee.Id, item.EmployeeId);
        Assert.True(item.CanReview);
        Assert.Equal(1, await Incidences(SupervisorUser()).PendingToReviewAsync(CancellationToken.None));
    }

    /* ───────────── Cumplimiento LFT ───────────── */

    [Fact]
    public async Task Semana_con_jornadas_largas_reporta_extra_doble_triple_e_infracciones()
    {
        // Lunes a viernes de 09:00 a 21:00 con una hora de comida: 11 h trabajadas, 3 h extra por día.
        var monday = new DateOnly(2026, 11, 2);
        for (var i = 0; i < 5; i++)
        {
            var date = monday.AddDays(i);
            var result = new AttendanceResult(AttendanceStatus.OnTime, Local(date, 9), Local(date, 21), 11 * 60, 0, 0, false);
            _store.SavedDays.Add(AttendanceDay.From(_tenant.Id, _employee.Id, date, result, Now));
        }

        var admin = AdminUser();
        var handler = new ComplianceHandler(_store, _store, _store, _store, Build.Schedules(_store), admin, new TeamScope(_store, admin), new FakeClock(Now));
        var week = await handler.WeekAsync(monday.AddDays(2), null, CancellationToken.None);

        Assert.Equal(monday, week.Value.WeekStart);
        Assert.Equal(48, week.Value.LegalWeeklyHours);
        var row = Assert.Single(week.Value.Rows, r => r.EmployeeId == _employee.Id);
        Assert.Equal(9 * 60, row.Week.DoubleMinutes);
        Assert.Equal(6 * 60, row.Week.TripleMinutes);
        Assert.Equal(ComplianceLevel.Violation, row.Week.Level);
        Assert.Equal(15 * 60, row.Week.UnauthorizedOvertimeMinutes);
        Assert.Equal(1, week.Value.Summary.WithViolations);
    }

    [Fact]
    public async Task Empleado_solo_ve_su_propio_cumplimiento()
    {
        var me = EmployeeUser(_employee);
        var handler = new ComplianceHandler(_store, _store, _store, _store, Build.Schedules(_store), me, new TeamScope(_store, me), new FakeClock(Now));

        var mine = await handler.WeekAsync(Monday, null, CancellationToken.None);
        var other = await handler.WeekAsync(Monday, _supervisor.Id, CancellationToken.None);

        Assert.Equal(_employee.Id, Assert.Single(mine.Value.Rows).EmployeeId);
        Assert.Equal("compliance.not_allowed", other.Error!.Code);
    }

    /* ───────────── Integridad ───────────── */

    private IntegrityService Integrity() =>
        new(_store, _store, _store.Signer!, AdminUser(), _store, new FakeClock(Now));

    [Fact]
    public async Task Sella_dias_cerrados_y_verifica_sin_alteraciones()
    {
        _store.Signer = new FakeSigner();
        var monday = new DateOnly(2026, 11, 2);
        _store.PendingEvents.Add(AccessEvent.Create(_tenant.Id, _employee.Id, AccessKind.CheckIn, Local(monday, 9), Local(monday, 9), AccessSource.Web));
        _store.PendingEvents.Add(AccessEvent.Create(_tenant.Id, _employee.Id, AccessKind.CheckOut, Local(monday, 18), Local(monday, 18), AccessSource.Web));
        await _store.SaveChangesAsync(CancellationToken.None);

        var sealedDays = await Integrity().SealPendingDaysAsync(_tenant.Id, CancellationToken.None);
        var report = await Integrity().VerifyAsync(monday, monday.AddDays(6), CancellationToken.None);

        Assert.Equal(7, sealedDays); // del 2 al 8 de noviembre (hoy es 10: se sella hasta dos días antes)
        Assert.Equal(IntegrityStatus.Verified, report.Value.Status);
        Assert.Equal(2, report.Value.EventsChecked);
        Assert.True(report.Value.ChainIntact);
        Assert.Equal(0, await Integrity().SealPendingDaysAsync(_tenant.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Detecta_registros_alterados_o_borrados_directamente_en_la_base()
    {
        _store.Signer = new FakeSigner();
        var monday = new DateOnly(2026, 11, 2);
        _store.PendingEvents.Add(AccessEvent.Create(_tenant.Id, _employee.Id, AccessKind.CheckIn, Local(monday, 9), Local(monday, 9), AccessSource.Web, 19.43, -99.13));
        _store.PendingEvents.Add(AccessEvent.Create(_tenant.Id, _employee.Id, AccessKind.CheckIn, Local(monday.AddDays(1), 9), Local(monday.AddDays(1), 9), AccessSource.Web));
        await _store.SaveChangesAsync(CancellationToken.None);
        await Integrity().SealPendingDaysAsync(_tenant.Id, CancellationToken.None);

        // Alguien cambia la ubicación del lunes y borra el registro del martes.
        typeof(AccessEvent).GetProperty(nameof(AccessEvent.Latitude))!.SetValue(_store.SavedEvents[0], 25.0);
        _store.SavedEvents.RemoveAt(1);

        var report = await Integrity().VerifyAsync(monday, monday.AddDays(6), CancellationToken.None);

        Assert.Equal(IntegrityStatus.Tampered, report.Value.Status);
        // La alteración la delata la firma; el borrado, el sello del día.
        Assert.Equal(1, report.Value.SignatureFailures);
        Assert.Equal(1, report.Value.BrokenSeals);
        Assert.Contains(report.Value.Issues, i => i.Code == "seal.mismatch" && i.Date == monday.AddDays(1));
    }

    /* ───────────── Kiosco, precisión del GPS y equipos autorizados ───────────── */

    private WorkSite StrictSite()
    {
        var site = WorkSite.Create(_tenant.Id, "Matriz", 19.4326, -99.1332, 50, requireInside: true).Value;
        _store.Sites.Add(site);
        _employee.AssignWorkSite(site.Id);
        return site;
    }

    [Fact]
    public async Task Codigo_de_kiosco_vigente_prueba_presencia_sin_gps()
    {
        StrictSite();
        var (kiosk, _) = Kiosk.Create(_tenant.Id, "Recepción", null, Now).Value;
        _store.Kiosks.Add(kiosk);
        var code = kiosk.CodeFor(Kiosk.SlotOf(Now));

        var result = await Build.Register(_store, EmployeeUser(_employee), new FakeClock(Now)).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web, null, code), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var saved = Assert.Single(_store.SavedEvents);
        Assert.Equal(AccessSource.Kiosk, saved.Source);
        Assert.Equal(kiosk.Id, saved.KioskId);
        Assert.True(saved.WithinGeofence);
    }

    [Fact]
    public async Task Codigo_de_kiosco_vencido_se_rechaza_y_queda_el_intento()
    {
        var (kiosk, _) = Kiosk.Create(_tenant.Id, "Recepción", null, Now).Value;
        _store.Kiosks.Add(kiosk);
        var old = kiosk.CodeFor(Kiosk.SlotOf(Now) - 5);

        var result = await Build.Register(_store, EmployeeUser(_employee), new FakeClock(Now)).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web, null, old), CancellationToken.None);

        Assert.Equal("access.kiosk_code_invalid", result.Error!.Code);
        Assert.Equal(AccessRejection.InvalidKioskCode, Assert.Single(_store.Attempts).Reason);
    }

    [Fact]
    public async Task Ubicacion_imprecisa_se_rechaza_en_zona_estricta()
    {
        StrictSite();

        var result = await Build.Register(_store, EmployeeUser(_employee), new FakeClock(Now)).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, 19.4326, -99.1332, AccessSource.Web, 900), CancellationToken.None);

        Assert.Equal("access.low_accuracy", result.Error!.Code);
        var attempt = Assert.Single(_store.Attempts);
        Assert.Equal(AccessRejection.LowAccuracy, attempt.Reason);
        Assert.Equal(900, attempt.AccuracyMeters);
    }

    private const string AppAgent = "DesstiAccesosApp/1.0.0 (iOS 18.2; iPhone 15 Pro; id=abc123)";

    [Fact]
    public async Task App_movil_exige_ubicacion_aunque_la_zona_no_sea_estricta()
    {
        var result = await Build.Register(_store, EmployeeUser(_employee, AppAgent), new FakeClock(Now)).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, null, null, AccessSource.Mobile), CancellationToken.None);

        Assert.Equal("access.location_required", result.Error!.Code);
        Assert.Equal(AccessRejection.LocationRequired, Assert.Single(_store.Attempts).Reason);
    }

    [Fact]
    public async Task App_movil_rechaza_ubicacion_simulada_y_deja_el_intento()
    {
        var result = await Build.Register(_store, EmployeeUser(_employee, AppAgent), new FakeClock(Now)).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, 19.4326, -99.1332, AccessSource.Mobile, 8, null, true), CancellationToken.None);

        Assert.Equal("access.location_mocked", result.Error!.Code);
        Assert.Equal(AccessRejection.MockedLocation, Assert.Single(_store.Attempts).Reason);
        Assert.Empty(_store.SavedEvents);
    }

    [Fact]
    public async Task App_movil_con_ubicacion_precisa_registra_como_app_y_guarda_el_equipo()
    {
        var result = await Build.Register(_store, EmployeeUser(_employee, AppAgent), new FakeClock(Now)).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, 19.4326, -99.1332, AccessSource.Web, 8), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(AccessSource.Mobile, Assert.Single(_store.SavedEvents).Source);
        var device = Assert.Single(_store.Devices);
        Assert.Equal(DeviceKind.MobileApp, device.Kind);
        Assert.Equal("iPhone 15 Pro", device.Model);
        Assert.Equal("iOS 18.2", device.Platform);
    }

    [Fact]
    public async Task Navegador_que_se_declara_movil_se_registra_como_web()
    {
        var result = await Build.Register(_store, EmployeeUser(_employee), new FakeClock(Now)).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, null, null, AccessSource.Mobile), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(AccessSource.Web, Assert.Single(_store.SavedEvents).Source);
    }

    [Fact]
    public void El_equipo_de_la_app_es_el_mismo_aunque_cambie_la_version()
    {
        var v1 = DeviceInfo.Parse("DesstiAccesosApp/1.0.0 (Android 15; SM-S928B; id=zzz999)");
        var v2 = DeviceInfo.Parse("DesstiAccesosApp/1.2.0 (Android 15; SM-S928B; id=zzz999)");

        Assert.Equal(DeviceKind.MobileApp, v1.Kind);
        Assert.Equal(v1.Fingerprint, v2.Fingerprint);
        Assert.Equal("SM-S928B", v1.Model);
    }

    [Fact]
    public async Task Con_equipos_autorizados_el_primero_se_vincula_y_los_demas_esperan_autorizacion()
    {
        _tenant.UpdateSecuritySettings(150, requireApprovedDevices: true, sendCheckInReminders: false, sendWeeklySummary: false);
        var laptop = EmployeeUser(_employee);
        var phone = EmployeeUser(_employee, "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1");

        var first = await Build.Register(_store, laptop, new FakeClock(Now)).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        var second = await Build.Register(_store, phone, new FakeClock(Now.AddMinutes(5))).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckOut, null, null, null, AccessSource.Web), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.Equal("access.device_not_approved", second.Error!.Code);
        Assert.Equal(AccessRejection.UnapprovedDevice, Assert.Single(_store.Attempts).Reason);
        Assert.Contains(_store.Devices, d => d.Approval == DeviceApproval.Pending && d.Platform == "iOS");
    }

    /* ───────────── Turnos nocturnos y rol de turnos ───────────── */

    [Fact]
    public async Task Turno_nocturno_registra_entrada_y_salida_en_el_mismo_dia_laboral()
    {
        var night = AttendancePolicy.Create(
            _tenant.Id,
            "Nocturno",
            Enum.GetValues<DayOfWeek>().Select(d => new PolicyDay(d, d is not (DayOfWeek.Saturday or DayOfWeek.Sunday), new TimeOnly(22, 0), new TimeOnly(6, 0), 10, 60))).Value;
        _store.Policies.Add(night);
        _employee.AssignPolicy(night.Id);
        var me = EmployeeUser(_employee);

        var checkIn = await Build.Register(_store, me, new FakeClock(Local(Monday, 22, 5))).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        var checkOut = await Build.Register(_store, me, new FakeClock(Local(Monday.AddDays(1), 6, 2))).HandleAsync(
            new RegisterAccessCommand(_employee.Id, AccessKind.CheckOut, null, null, null, AccessSource.Web), CancellationToken.None);

        Assert.True(checkIn.IsSuccess);
        Assert.True(checkOut.IsSuccess);
        var day = Assert.Single(_store.SavedDays, d => d.Date == Monday);
        Assert.Equal(AttendanceStatus.OnTime, day.Status);
        Assert.Equal(7 * 60 + 57, day.WorkedMinutes);
        Assert.DoesNotContain(_store.SavedDays, d => d.Date == Monday.AddDays(1) && d.FirstCheckInUtc is not null);
    }

    [Fact]
    public async Task Rol_de_turnos_asigna_descanso_y_recalcula_el_dia()
    {
        await Build.Attendance(_store, new FakeClock(Now)).RecalculateAsync(_tenant.Id, _employee.Id, Monday, CancellationToken.None);
        await _store.SaveChangesAsync(CancellationToken.None);
        Assert.Equal(AttendanceStatus.Absent, Assert.Single(_store.SavedDays).Status);

        var admin = AdminUser();
        var clock = new FakeClock(Now);
        var handler = new ShiftHandlers(_store, _store, _store, _store, Build.Attendance(_store, clock), Build.Schedules(_store), admin, new TeamScope(_store, admin), _store, clock);
        var result = await handler.SetAsync(new SetShiftsCommand([_employee.Id], Monday, Monday, ShiftMode.Rest, null, null, "Descanso por guardia"), CancellationToken.None);

        Assert.Equal(1, result.Value.Assigned);
        Assert.Equal(AttendanceStatus.RestDay, Assert.Single(_store.SavedDays).Status);
        var roster = await handler.ListAsync(Monday, Monday.AddDays(6), CancellationToken.None);
        Assert.True(Assert.Single(roster.Value.Rows.Single(r => r.EmployeeId == _employee.Id).Assignments).IsRest);
    }
}
