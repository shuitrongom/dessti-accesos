using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Application.Incidences;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

public class AccessHistoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 15, 5, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 2);

    private readonly FakeStore _store = new();
    private readonly Tenant _tenant;
    private readonly Employee _supervisor;
    private readonly Employee _member;
    private readonly Employee _outsider;

    public AccessHistoryTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddMonths(-3)).Value;
        _store.Tenant = _tenant;
        _supervisor = Add("S1", "Sofía Supervisora");
        _member = Add("E1", "Ernesto Equipo");
        _outsider = Add("E2", "Olga Otra Área");
        _member.AssignManager(_supervisor.Id);
    }

    private Employee Add(string number, string name)
    {
        var employee = Employee.Create(_tenant.Id, number, name, $"{number.ToLowerInvariant()}@demo.com", new DateOnly(2026, 1, 1), Now).Value;
        _store.EmployeeList.Add(employee);
        return employee;
    }

    private FakeUser EmployeeUser(Employee e) => new() { TenantId = _tenant.Id, EmployeeId = e.Id, Roles = [Roles.Employee] };

    private FakeUser SupervisorUser() => new() { TenantId = _tenant.Id, EmployeeId = _supervisor.Id, Roles = [Roles.Supervisor] };

    private FakeUser AdminUser() => new() { TenantId = _tenant.Id, Roles = [Roles.Admin] };

    private RegisterAccessHandler Register(FakeUser user, DateTimeOffset at)
    {
        var clock = new FakeClock(at);
        return Build.Register(_store, user, clock);
    }

    private AccessHistoryHandler History(FakeUser user) =>
        new(_store, _store, _store, _store, user, new TeamScope(_store, user), new FakeClock(Now));

    private static AccessHistoryQuery Query(Guid? employeeId = null, MovementOutcome? outcome = null, AccessKind? kind = null) =>
        new(employeeId, Today, Today, kind, outcome);

    [Fact]
    public async Task Empleado_ve_sus_registros_y_sus_intentos_rechazados_del_mas_reciente_al_mas_antiguo()
    {
        var me = EmployeeUser(_member);
        // Salida sin entrada: se rechaza por secuencia y queda como intento.
        await Register(me, Now.AddMinutes(-30)).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.CheckOut, null, null, null, AccessSource.Web), CancellationToken.None);
        await Register(me, Now).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        await Register(EmployeeUser(_outsider), Now).HandleAsync(new RegisterAccessCommand(_outsider.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);

        var result = await History(me).HandleAsync(Query(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var items = result.Value.Items;
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.Equal(_member.Id, i.EmployeeId));

        var accepted = items[0];
        Assert.Equal(MovementOutcome.Accepted, accepted.Outcome);
        Assert.Equal(AccessKind.CheckIn, accepted.Kind);
        Assert.Equal("Chrome en Windows", accepted.Device);
        Assert.Equal("127.0.0.1", accepted.IpAddress);
        Assert.True(accepted.SelfService);
        Assert.Equal(Today, accepted.LocalDate);

        var rejected = items[1];
        Assert.Equal(MovementOutcome.Rejected, rejected.Outcome);
        Assert.Equal(AccessRejection.InvalidSequence, rejected.RejectionReason);

        Assert.Equal(new AccessHistorySummaryDto(2, 1, 1, 0, 1, 0, 0), result.Value.Summary);
        Assert.Equal("America/Mexico_City", result.Value.TimeZoneId);
    }

    [Fact]
    public async Task Hoja_agrupa_por_persona_y_dia_y_calcula_el_tiempo()
    {
        var me = EmployeeUser(_member);
        await Register(me, Now).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        await Register(me, Now.AddHours(4)).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.MealStart, null, null, null, AccessSource.Web), CancellationToken.None);
        await Register(me, Now.AddHours(5)).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.MealEnd, null, null, null, AccessSource.Web), CancellationToken.None);
        await Register(me, Now.AddHours(9)).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.CheckOut, null, null, null, AccessSource.Web), CancellationToken.None);
        await Register(EmployeeUser(_outsider), Now).HandleAsync(new RegisterAccessCommand(_outsider.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);

        var sheet = await History(AdminUser()).SheetAsync(Query(), CancellationToken.None);

        Assert.Equal(2, sheet.Value.Total);
        var row = sheet.Value.Items.Single(r => r.EmployeeId == _member.Id);
        Assert.Equal((Now, Now.AddHours(9)), (row.CheckInUtc, row.CheckOutUtc));
        Assert.Equal(4, row.Accepted);
        Assert.Equal(8 * 60, row.WorkedMinutes); // 9 h menos 1 h de comida
        Assert.Null(sheet.Value.Items.Single(r => r.EmployeeId == _outsider.Id).WorkedMinutes);

        var onlyIssues = await History(AdminUser()).SheetAsync(Query() with { OnlyIssues = true }, CancellationToken.None);
        Assert.Equal(0, onlyIssues.Value.Total);
    }

    [Fact]
    public async Task Busqueda_encuentra_por_nombre_o_numero_y_nunca_amplia_el_alcance_del_supervisor()
    {
        foreach (var person in new[] { _supervisor, _member, _outsider })
        {
            await Register(EmployeeUser(person), Now).HandleAsync(new RegisterAccessCommand(person.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        }

        var admin = await History(AdminUser()).HandleAsync(Query() with { Search = "olga" }, CancellationToken.None);
        var byNumber = await History(AdminUser()).SheetAsync(Query() with { Search = "e1" }, CancellationToken.None);
        var supervisor = await History(SupervisorUser()).HandleAsync(Query() with { Search = "olga" }, CancellationToken.None);
        var nobody = await History(AdminUser()).HandleAsync(Query() with { Search = "zzz" }, CancellationToken.None);

        Assert.Equal(_outsider.Id, Assert.Single(admin.Value.Items).EmployeeId);
        Assert.Equal(_member.Id, Assert.Single(byNumber.Value.Items).EmployeeId);
        Assert.Empty(supervisor.Value.Items); // Olga no es de su equipo: la búsqueda no la vuelve visible.
        Assert.Empty(nobody.Value.Items);
    }

    private TeamOverviewHandler Overview(FakeUser user) =>
        new(_store, _store, _store, _store, user, new TeamScope(_store, user), IncidenceHandlersFor(user), new FakeClock(Now));

    private IncidenceHandlers IncidenceHandlersFor(FakeUser user)
    {
        var clock = new FakeClock(Now);
        return new IncidenceHandlers(
            _store, _store, _store, _store, _store, Build.Attendance(_store, clock), Build.Schedules(_store), user,
            new TeamScope(_store, user), _store, new FakeEmail(), new FakeEmailComposer(), new FakeUrls(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<IncidenceHandlers>.Instance, clock);
    }

    [Fact]
    public async Task Resumen_del_equipo_cuenta_presentes_en_turno_y_respeta_el_alcance()
    {
        foreach (var person in new[] { _supervisor, _member, _outsider })
        {
            await Register(EmployeeUser(person), Now).HandleAsync(new RegisterAccessCommand(person.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        }

        // Una salida sin entrada del día: intento rechazado de hoy.
        await Register(EmployeeUser(_outsider), Now.AddMinutes(1)).HandleAsync(new RegisterAccessCommand(_outsider.Id, AccessKind.MealEnd, null, null, null, AccessSource.Web), CancellationToken.None);

        var admin = await Overview(AdminUser()).HandleAsync(CancellationToken.None);
        var supervisor = await Overview(SupervisorUser()).HandleAsync(CancellationToken.None);

        Assert.True(admin.IsSuccess);
        Assert.Equal(Today, admin.Value.Today);
        Assert.Equal(new DateOnly(2026, 11, 1), admin.Value.MonthStart);
        Assert.Equal((3, 3), (admin.Value.PresentToday, admin.Value.InShiftNow));
        Assert.Equal(1, admin.Value.RejectedToday);
        Assert.Equal(TeamOverviewHandler.TrendDays, admin.Value.Daily.Count);
        Assert.Equal(Today, admin.Value.Daily[^1].Date);
        Assert.Equal("America/Mexico_City", admin.Value.TimeZoneId);

        // El supervisor solo ve a su equipo (él y Ernesto): ni a Olga ni su intento rechazado.
        Assert.Equal((2, 2), (supervisor.Value.PresentToday, supervisor.Value.InShiftNow));
        Assert.Equal(0, supervisor.Value.RejectedToday);
    }

    [Fact]
    public async Task Empleado_no_puede_consultar_el_historial_de_otro()
    {
        var result = await History(EmployeeUser(_member)).HandleAsync(Query(_outsider.Id), CancellationToken.None);

        Assert.Equal("history.not_allowed", result.Error!.Code);
    }

    [Fact]
    public async Task Supervisor_ve_a_su_equipo_y_a_si_mismo_pero_no_a_otras_areas()
    {
        foreach (var person in new[] { _supervisor, _member, _outsider })
        {
            await Register(EmployeeUser(person), Now).HandleAsync(new RegisterAccessCommand(person.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        }

        var result = await History(SupervisorUser()).HandleAsync(Query(), CancellationToken.None);

        Assert.Equal(new[] { _supervisor.Id, _member.Id }.Order(), result.Value.Items.Select(i => i.EmployeeId).Order());
        Assert.Equal("history.not_allowed", (await History(SupervisorUser()).HandleAsync(Query(_outsider.Id), CancellationToken.None)).Error!.Code);
    }

    [Fact]
    public async Task Registro_capturado_por_el_administrador_no_cuenta_como_autoservicio()
    {
        await Register(AdminUser(), Now).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);

        var item = Assert.Single((await History(AdminUser()).HandleAsync(Query(), CancellationToken.None)).Value.Items);

        Assert.False(item.SelfService);
        Assert.Null(item.Device);
    }

    [Fact]
    public async Task Filtra_por_resultado_y_por_tipo_de_movimiento()
    {
        var me = EmployeeUser(_member);
        await Register(me, Now.AddMinutes(-30)).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.MealEnd, null, null, null, AccessSource.Web), CancellationToken.None);
        await Register(me, Now.AddMinutes(-20)).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        await Register(me, Now).HandleAsync(new RegisterAccessCommand(_member.Id, AccessKind.MealStart, null, null, null, AccessSource.Web), CancellationToken.None);

        var rejected = await History(me).HandleAsync(Query(outcome: MovementOutcome.Rejected), CancellationToken.None);
        var checkIns = await History(me).HandleAsync(Query(kind: AccessKind.CheckIn), CancellationToken.None);

        Assert.Equal(AccessKind.MealEnd, Assert.Single(rejected.Value.Items).Kind);
        Assert.Equal(MovementOutcome.Accepted, Assert.Single(checkIns.Value.Items).Outcome);
    }

    [Fact]
    public async Task Pagina_en_orden_estable()
    {
        var me = EmployeeUser(_member);
        var kinds = new[] { AccessKind.CheckIn, AccessKind.MealStart, AccessKind.MealEnd, AccessKind.CheckOut };
        for (var i = 0; i < kinds.Length; i++)
        {
            await Register(me, Now.AddMinutes(i * 10)).HandleAsync(new RegisterAccessCommand(_member.Id, kinds[i], null, null, null, AccessSource.Web), CancellationToken.None);
        }

        var history = History(me);
        var first = await history.HandleAsync(Query() with { PageSize = 3 }, CancellationToken.None);
        var second = await history.HandleAsync(Query() with { PageSize = 3, Page = 2 }, CancellationToken.None);

        Assert.Equal(4, first.Value.Total);
        Assert.Equal([AccessKind.CheckOut, AccessKind.MealEnd, AccessKind.MealStart], first.Value.Items.Select(i => i.Kind));
        Assert.Equal(AccessKind.CheckIn, Assert.Single(second.Value.Items).Kind);
    }

    [Fact]
    public async Task Rechaza_rangos_invalidos_o_mayores_a_diez_anios()
    {
        var history = History(EmployeeUser(_member));

        var inverted = await history.HandleAsync(new AccessHistoryQuery(null, Today, Today.AddDays(-1)), CancellationToken.None);
        var huge = await history.HandleAsync(new AccessHistoryQuery(null, Today.AddDays(-3661), Today), CancellationToken.None);

        Assert.Equal("history.invalid_range", inverted.Error!.Code);
        Assert.Equal("history.range_too_large", huge.Error!.Code);
    }

    [Fact]
    public async Task Historial_completo_de_asistencia_se_permite_para_una_persona_pero_no_para_toda_la_empresa()
    {
        var from = Today.AddYears(-3);
        var admin = AdminUser();
        var report = new AttendanceReportHandler(_store, _store, _store, admin, new TeamScope(_store, admin), _store, new FakeClock(Now));

        var single = await report.HandleAsync(_member.Id, from, Today, CancellationToken.None);
        var everyone = await report.HandleAsync(null, from, Today, CancellationToken.None);

        Assert.True(single.IsSuccess);
        Assert.Equal("report.range_too_large", everyone.Error!.Code);
    }
}
