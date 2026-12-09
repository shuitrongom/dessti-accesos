using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

/// <summary>Asignaciones permanentes (sin fecha de fin) del rol de turnos.</summary>
public class ShiftRuleTests
{
    // Martes 10 de noviembre de 2026, 15:00 en Ciudad de México.
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 21, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Monday = new(2026, 11, 9);

    private readonly FakeStore _store = new();
    private readonly Tenant _tenant;
    private readonly AttendancePolicy _office;
    private readonly AttendancePolicy _night;
    private readonly Employee _ana;
    private readonly Employee _beto;

    public ShiftRuleTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddYears(-3)).Value;
        _store.Tenant = _tenant;
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        _office = AttendancePolicy.Create(
            _tenant.Id, "Oficina",
            Enum.GetValues<DayOfWeek>().Select(d => new PolicyDay(d, weekdays.Contains(d), new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 60, 60))).Value;
        _night = AttendancePolicy.Create(
            _tenant.Id, "Nocturno 21:00 a 06:00",
            Enum.GetValues<DayOfWeek>().Select(d => new PolicyDay(d, weekdays.Contains(d), new TimeOnly(21, 0), new TimeOnly(6, 0), 10, 60, 45))).Value;
        _store.Policies.Add(_office);
        _store.Policies.Add(_night);
        _ana = Add("E1", "Ana");
        _beto = Add("E2", "Beto");
    }

    private Employee Add(string number, string name)
    {
        var e = Employee.Create(_tenant.Id, number, name, $"{number.ToLowerInvariant()}@demo.com", new DateOnly(2024, 1, 1), Now.AddYears(-3)).Value;
        e.AssignPolicy(_office.Id);
        _store.EmployeeList.Add(e);
        return e;
    }

    private ShiftHandlers Handler()
    {
        var admin = new FakeUser { TenantId = _tenant.Id, Roles = [Roles.Admin] };
        var clock = new FakeClock(Now);
        return new ShiftHandlers(_store, _store, _store, _store, Build.Attendance(_store, clock), Build.Schedules(_store), admin, new TeamScope(_store, admin), _store, clock);
    }

    private async Task<Guid?> PolicyOnAsync(Employee employee, DateOnly date) =>
        (await Build.Schedules(_store).ForAsync(employee, date, CancellationToken.None)).PolicyId;

    [Fact]
    public async Task Permanente_aplica_desde_la_fecha_en_adelante_sin_filas_por_dia()
    {
        var result = await Handler().SetAsync(
            new SetShiftsCommand([_ana.Id], Monday, Monday, ShiftMode.Policy, _night.Id, null, "Turno nocturno fijo", Permanent: true), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(1, result.Value.Assigned);
        Assert.Empty(_store.Shifts); // Una sola regla, no una fila por día.
        var rule = Assert.Single(_store.ShiftRuleList);
        Assert.Null(rule.EndDate);

        Assert.Equal(_office.Id, await PolicyOnAsync(_ana, Monday.AddDays(-1)));        // Antes del inicio: su política habitual.
        Assert.Equal(_night.Id, await PolicyOnAsync(_ana, Monday));
        Assert.Equal(_night.Id, await PolicyOnAsync(_ana, new DateOnly(2027, 6, 15)));  // Meses después sigue vigente.
        Assert.Equal(_night.Id, await PolicyOnAsync(_ana, new DateOnly(2031, 1, 2)));
        Assert.Equal(_office.Id, await PolicyOnAsync(_beto, Monday.AddDays(3)));         // Otra persona no se afecta.
    }

    [Fact]
    public async Task Permanente_ignora_la_fecha_final_y_con_dias_de_la_semana_solo_aplica_a_esos_dias()
    {
        var saturday = new DateOnly(2026, 11, 14);
        await Handler().SetAsync(
            new SetShiftsCommand([_ana.Id], Monday, Monday.AddDays(-30), ShiftMode.Rest, null, [DayOfWeek.Wednesday], null, Permanent: true), CancellationToken.None);

        var rule = Assert.Single(_store.ShiftRuleList);
        Assert.Equal("0001000", rule.WeekdaysCode);
        Assert.Null(await PolicyOnAsync(_ana, Monday.AddDays(2)));                       // Miércoles: descanso (política nula).
        Assert.Equal(_office.Id, await PolicyOnAsync(_ana, Monday.AddDays(1)));          // Martes: habitual.
        Assert.Null(await PolicyOnAsync(_ana, Monday.AddDays(9)));                       // Otro miércoles, más adelante.
        Assert.Equal(_office.Id, await PolicyOnAsync(_ana, saturday));
    }

    [Fact]
    public async Task Una_regla_nueva_reemplaza_las_asignaciones_por_fecha_posteriores_y_la_mas_reciente_manda()
    {
        var handler = Handler();
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday.AddDays(5), Monday.AddDays(6), ShiftMode.Rest, null, null, null), CancellationToken.None);
        Assert.Equal(2, _store.Shifts.Count);

        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday, Monday, ShiftMode.Policy, _night.Id, null, null, Permanent: true), CancellationToken.None);
        Assert.Empty(_store.Shifts); // Los descansos sueltos estorbarían a la regla: se reemplazan.

        // Una segunda regla permanente que empieza después gana desde su fecha.
        var from = Monday.AddDays(14);
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], from, from, ShiftMode.Policy, _office.Id, null, null, Permanent: true), CancellationToken.None);
        Assert.Equal(_night.Id, await PolicyOnAsync(_ana, from.AddDays(-1)));
        Assert.Equal(_office.Id, await PolicyOnAsync(_ana, from));
        Assert.Equal(_office.Id, await PolicyOnAsync(_ana, from.AddDays(400)));
    }

    [Fact]
    public async Task Repetir_la_misma_regla_la_actualiza_y_no_la_duplica()
    {
        var handler = Handler();
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday, Monday, ShiftMode.Policy, _night.Id, null, null, Permanent: true), CancellationToken.None);
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday, Monday, ShiftMode.Rest, null, null, null, Permanent: true), CancellationToken.None);

        var rule = Assert.Single(_store.ShiftRuleList);
        Assert.True(rule.IsRestDay);
    }

    [Fact]
    public async Task Quitar_permanente_corta_la_regla_un_dia_antes_y_conserva_el_pasado()
    {
        var handler = Handler();
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday.AddDays(-14), Monday.AddDays(-14), ShiftMode.Policy, _night.Id, null, null, Permanent: true), CancellationToken.None);
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday.AddDays(-5), Monday.AddDays(-5), ShiftMode.Policy, _night.Id, null, null, Permanent: true), CancellationToken.None);
        Assert.Equal(2, _store.ShiftRuleList.Count);

        // Desde hoy (martes) vuelve a su política habitual.
        var today = Monday.AddDays(1);
        var cleared = await handler.SetAsync(new SetShiftsCommand([_ana.Id], today, today, ShiftMode.Clear, null, null, null, Permanent: true), CancellationToken.None);

        Assert.True(cleared.IsSuccess, cleared.Error?.Message);
        Assert.All(_store.ShiftRuleList, r => Assert.Equal(today.AddDays(-1), r.EndDate));
        Assert.Equal(_night.Id, await PolicyOnAsync(_ana, today.AddDays(-1)));  // El pasado no cambia.
        Assert.Equal(_office.Id, await PolicyOnAsync(_ana, today));
        Assert.Equal(_office.Id, await PolicyOnAsync(_ana, today.AddDays(200)));
    }

    [Fact]
    public async Task Quitar_permanente_desde_el_inicio_de_la_regla_la_elimina()
    {
        var handler = Handler();
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday, Monday, ShiftMode.Policy, _night.Id, null, null, Permanent: true), CancellationToken.None);

        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday, Monday, ShiftMode.Clear, null, null, null, Permanent: true), CancellationToken.None);

        Assert.Empty(_store.ShiftRuleList);
        Assert.Equal(_office.Id, await PolicyOnAsync(_ana, Monday.AddDays(30)));
    }

    [Fact]
    public async Task El_rol_muestra_las_celdas_de_la_regla_como_permanentes_y_las_fechas_propias_tienen_prioridad()
    {
        var handler = Handler();
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday, Monday, ShiftMode.Policy, _night.Id, null, null, Permanent: true), CancellationToken.None);
        // Un descanso puntual el jueves por encima de la regla.
        await handler.SetAsync(new SetShiftsCommand([_ana.Id], Monday.AddDays(3), Monday.AddDays(3), ShiftMode.Rest, null, null, null), CancellationToken.None);

        var roster = await handler.ListAsync(Monday, Monday.AddDays(6), CancellationToken.None);
        var cells = roster.Value.Rows.Single(r => r.EmployeeId == _ana.Id).Assignments.ToDictionary(c => c.Date);

        Assert.Equal(7, cells.Count);
        Assert.True(cells[Monday].Permanent);
        Assert.Equal(_night.Id, cells[Monday].PolicyId);
        Assert.False(cells[Monday.AddDays(3)].Permanent);
        Assert.True(cells[Monday.AddDays(3)].IsRest);
        Assert.Empty(roster.Value.Rows.Single(r => r.EmployeeId == _beto.Id).Assignments);
    }

    [Fact]
    public async Task Rechaza_inicios_permanentes_demasiado_lejos()
    {
        var handler = Handler();

        var past = await handler.SetAsync(
            new SetShiftsCommand([_ana.Id], Monday.AddDays(-200), Monday, ShiftMode.Rest, null, null, null, Permanent: true), CancellationToken.None);
        var future = await handler.SetAsync(
            new SetShiftsCommand([_ana.Id], Monday.AddYears(3), Monday, ShiftMode.Rest, null, null, null, Permanent: true), CancellationToken.None);

        Assert.Equal("shift.invalid_start", past.Error!.Code);
        Assert.Equal("shift.invalid_start", future.Error!.Code);
        Assert.Empty(_store.ShiftRuleList);
    }

    [Fact]
    public void Codigo_de_dias_y_cobertura_de_la_regla()
    {
        Assert.Null(ShiftRule.CodeOf(null));
        Assert.Null(ShiftRule.CodeOf([]));
        Assert.Null(ShiftRule.CodeOf(Enum.GetValues<DayOfWeek>()));
        Assert.Equal("0100010", ShiftRule.CodeOf([DayOfWeek.Monday, DayOfWeek.Friday]));

        var rule = ShiftRule.Create(_tenant.Id, _ana.Id, Monday, _night.Id, [DayOfWeek.Monday], null, Now).Value;
        Assert.True(rule.Covers(Monday));
        Assert.False(rule.Covers(Monday.AddDays(1)));
        Assert.False(rule.Covers(Monday.AddDays(-7)));
        Assert.True(rule.Covers(Monday.AddDays(7 * 80)));
        rule.EndOn(Monday.AddDays(6), Now);
        Assert.False(rule.Covers(Monday.AddDays(7)));
    }
}
