using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

public class RegisterAccessTests
{
    // Lunes 2 de noviembre de 2026, 09:05 en Ciudad de México (UTC-6) => 15:05 UTC.
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 15, 5, 0, TimeSpan.Zero);

    private readonly FakeStore _store = new();
    private readonly Employee _employee;
    private readonly Tenant _tenant;
    private readonly WorkSite _site;

    private FakeRealtime Realtime { get; } = new();

    public RegisterAccessTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now).Value;
        var tenantId = _tenant.Id;
        _store.Tenant = _tenant;

        var policy = AttendancePolicy.Create(tenantId, "General",
        [
            new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 30),
        ]).Value;
        _store.Policies.Add(policy);

        _site = WorkSite.Create(tenantId, "Oficina", 19.4326, -99.1332, 200).Value;
        _store.Sites.Add(_site);

        _employee = Employee.Create(tenantId, "E001", "Ana López", "ana@demo.com", new DateOnly(2026, 1, 1), Now).Value;
        _employee.AssignPolicy(policy.Id);
        _employee.AssignWorkSite(_site.Id);
        _store.EmployeeList.Add(_employee);
    }

    private RegisterAccessHandler Handler(FakeUser user, DateTimeOffset? now = null)
    {
        var clock = new FakeClock(now ?? Now);
        return Build.Register(_store, user, clock, Realtime);
    }

    private FakeUser EmployeeUser() => new() { TenantId = _tenant.Id, EmployeeId = _employee.Id, Roles = [Roles.Employee] };

    private FakeUser AdminUser() => new() { TenantId = _tenant.Id, Roles = [Roles.Admin] };

    private RegisterAccessCommand CheckIn(double? lat = null, double? lon = null, DateTimeOffset? at = null) =>
        new(_employee.Id, AccessKind.CheckIn, at, lat, lon, AccessSource.Mobile);

    [Fact]
    public async Task Entrada_puntual_se_guarda_y_calcula_asistencia()
    {
        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var day = Assert.Single(_store.SavedDays);
        Assert.Equal(AttendanceStatus.OnTime, day.Status);
        Assert.Single(_store.SavedEvents);
    }

    [Fact]
    public async Task Salida_sin_entrada_es_rechazada()
    {
        var command = new RegisterAccessCommand(_employee.Id, AccessKind.CheckOut, null, null, null, AccessSource.Web);

        var result = await Handler(EmployeeUser()).HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("access.invalid_sequence", result.Error!.Code);
        Assert.Empty(_store.SavedEvents);
        Assert.Empty(Realtime.Sent);
    }

    [Fact]
    public async Task Acceso_guardado_se_difunde_en_vivo_a_su_empresa()
    {
        await Handler(EmployeeUser()).HandleAsync(CheckIn(), CancellationToken.None);

        var (tenantId, activity) = Assert.Single(Realtime.Sent);
        Assert.Equal(_tenant.Id, tenantId);
        Assert.Equal("Ana López", activity.EmployeeName);
        Assert.Equal(AccessKind.CheckIn, activity.Kind);
    }

    [Fact]
    public async Task No_se_puede_registrar_dos_entradas_seguidas()
    {
        var handler = Handler(EmployeeUser());
        await handler.HandleAsync(CheckIn(), CancellationToken.None);

        var second = await handler.HandleAsync(CheckIn(), CancellationToken.None);

        Assert.True(second.IsFailure);
        Assert.Single(_store.SavedEvents);
    }

    [Fact]
    public async Task Empleado_no_puede_registrar_acceso_de_otro()
    {
        var other = new FakeUser { TenantId = _tenant.Id, EmployeeId = Guid.CreateVersion7(), Roles = [Roles.Employee] };

        var result = await Handler(other).HandleAsync(CheckIn(), CancellationToken.None);

        Assert.Equal(ErrorType.Forbidden, result.Error!.Type);
    }

    [Fact]
    public async Task Administrador_si_puede_registrar_en_nombre_de_un_empleado()
    {
        var result = await Handler(AdminUser()).HandleAsync(CheckIn(), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Registro_con_fecha_futura_es_rechazado()
    {
        var future = Now.AddHours(2);

        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(at: future), CancellationToken.None);

        Assert.Equal("access.future_timestamp", result.Error!.Code);
    }

    [Fact]
    public async Task Empleado_dado_de_baja_no_puede_registrar()
    {
        _employee.Terminate(new DateOnly(2026, 10, 1));

        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(), CancellationToken.None);

        Assert.Equal("employee.inactive", result.Error!.Code);
    }

    [Fact]
    public async Task Entrada_dentro_de_la_geocerca_se_marca_como_valida()
    {
        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(19.4330, -99.1332), CancellationToken.None);

        Assert.True(result.Value.WithinGeofence);
    }

    [Fact]
    public async Task Entrada_fuera_de_la_geocerca_se_marca_como_invalida_pero_se_registra()
    {
        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(19.5000, -99.1332), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.WithinGeofence);
    }

    [Fact]
    public async Task Jornada_completa_calcula_horas_trabajadas()
    {
        var checkIn = new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.FromHours(-6));
        var checkOut = new DateTimeOffset(2026, 11, 2, 18, 0, 0, TimeSpan.FromHours(-6));

        await Handler(EmployeeUser(), checkIn.AddMinutes(1)).HandleAsync(CheckIn(at: checkIn), CancellationToken.None);
        var outCommand = new RegisterAccessCommand(_employee.Id, AccessKind.CheckOut, checkOut, null, null, AccessSource.Mobile);
        await Handler(EmployeeUser(), checkOut.AddMinutes(1)).HandleAsync(outCommand, CancellationToken.None);

        var day = Assert.Single(_store.SavedDays);
        Assert.Equal(9 * 60, day.WorkedMinutes);
        Assert.Equal(AttendanceStatus.OnTime, day.Status);
    }

    private void MakeStrict(int radius = 50)
    {
        var strict = WorkSite.Create(_tenant.Id, "Matriz", 19.4326, -99.1332, radius, requireInside: true).Value;
        _store.Sites.Add(strict);
        _employee.AssignWorkSite(strict.Id);
    }

    [Fact]
    public async Task Modo_estricto_rechaza_el_registro_fuera_de_la_zona()
    {
        MakeStrict();

        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(19.4500, -99.1332), CancellationToken.None);

        Assert.Equal("access.outside_geofence", result.Error!.Code);
        Assert.Contains("Matriz", result.Error.Message);
        Assert.Empty(_store.SavedEvents);
    }

    [Fact]
    public async Task Intento_fuera_de_zona_queda_registrado_para_el_reporte()
    {
        MakeStrict();

        await Handler(EmployeeUser()).HandleAsync(CheckIn(19.4500, -99.1332), CancellationToken.None);

        var attempt = Assert.Single(_store.Attempts);
        Assert.Equal(AccessRejection.OutsideGeofence, attempt.Reason);
        Assert.True(attempt.DistanceMeters > 1000);

        // Evidencia: desde dónde quiso registrar, contra qué zona y con qué equipo (aunque la sede cambie después).
        Assert.Equal((19.4500, -99.1332), (attempt.Latitude, attempt.Longitude));
        Assert.Equal(WorkZoneKind.Office, attempt.ZoneKind);
        Assert.Equal("Matriz", attempt.ZoneName);
        Assert.NotNull(attempt.ZoneLatitude);
        Assert.NotNull(attempt.ZoneRadiusMeters);
        Assert.NotNull(attempt.DeviceId);
    }

    [Fact]
    public async Task Registro_aceptado_guarda_la_zona_que_aplicaba()
    {
        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(19.4500, -99.1332), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var saved = Assert.Single(_store.SavedEvents);
        Assert.False(saved.WithinGeofence);
        Assert.Equal(WorkZoneKind.Office, saved.ZoneKind);
        Assert.Equal("Oficina", saved.ZoneName);
        Assert.Equal(200, saved.ZoneRadiusMeters);
    }

    /// <summary>Lunes (día de prueba) en home office con domicilio a unos 7 km de la sede.</summary>
    private void MakeHomeOfficeMonday()
    {
        var home = HomeLocation.Create("Calle Hogar 10", 19.3600, -99.1600, 40).Value;
        var week = WorkWeek.From(new Dictionary<DayOfWeek, WorkMode> { [DayOfWeek.Monday] = WorkMode.Home });
        Assert.True(_employee.ConfigureWorkModality(week, home).IsSuccess);
    }

    [Fact]
    public async Task Home_office_rechaza_registrar_desde_la_oficina()
    {
        MakeHomeOfficeMonday();

        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(19.4326, -99.1332), CancellationToken.None);

        Assert.Equal("access.outside_geofence", result.Error!.Code);
        Assert.Contains("home office", result.Error.Message);
        Assert.Empty(_store.SavedEvents);
    }

    [Fact]
    public async Task Home_office_acepta_registrar_desde_casa_y_registra_el_equipo()
    {
        MakeHomeOfficeMonday();

        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(19.36005, -99.16001), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.WithinGeofence);
        var device = Assert.Single(_store.Devices);
        Assert.Equal("Windows", device.Platform);
        Assert.Equal("Chrome", device.Browser);
    }

    [Fact]
    public async Task Estado_de_hoy_en_home_office_muestra_el_domicilio()
    {
        MakeHomeOfficeMonday();
        var handler = Build.Today(_store, EmployeeUser(), new FakeClock(Now));

        var result = await handler.HandleAsync(null, CancellationToken.None);

        Assert.Equal(WorkMode.Home, result.Value.WorkMode);
        Assert.Equal(WorkZoneKind.Home, result.Value.Site!.Kind);
        Assert.True(result.Value.Site.RequireInside);
    }

    [Fact]
    public async Task Modo_estricto_exige_ubicacion()
    {
        MakeStrict();

        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(), CancellationToken.None);

        Assert.Equal("access.location_required", result.Error!.Code);
        Assert.Empty(_store.SavedEvents);
    }

    [Fact]
    public async Task Modo_estricto_acepta_el_registro_dentro_de_la_zona()
    {
        MakeStrict();

        var result = await Handler(EmployeeUser()).HandleAsync(CheckIn(19.43262, -99.1332), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.WithinGeofence);
    }

    [Fact]
    public async Task Modo_estricto_no_aplica_cuando_un_administrador_captura_por_el_empleado()
    {
        MakeStrict();

        var result = await Handler(AdminUser()).HandleAsync(CheckIn(), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Estado_de_hoy_incluye_la_sede_para_validar_antes_de_registrar()
    {
        MakeStrict(radius: 10);
        var handler = Build.Today(_store, EmployeeUser(), new FakeClock(Now));

        var result = await handler.HandleAsync(null, CancellationToken.None);

        var site = result.Value.Site;
        Assert.NotNull(site);
        Assert.True(site.RequireInside);
        Assert.Equal(10, site.RadiusMeters);
    }

    [Fact]
    public async Task Estado_de_hoy_sin_registros_solo_permite_entrada()
    {
        var clock = new FakeClock(Now);
        var handler = Build.Today(_store, EmployeeUser(), clock);

        var result = await handler.HandleAsync(null, CancellationToken.None);

        Assert.Equal([AccessKind.CheckIn], result.Value.AllowedNext);
        Assert.Empty(result.Value.Events);
    }

    [Fact]
    public async Task Estado_de_hoy_despues_de_la_entrada_permite_comida_o_salida()
    {
        await Handler(EmployeeUser()).HandleAsync(CheckIn(), CancellationToken.None);
        var handler = Build.Today(_store, EmployeeUser(), new FakeClock(Now));

        var result = await handler.HandleAsync(null, CancellationToken.None);

        Assert.Equal([AccessKind.MealStart, AccessKind.CheckOut], result.Value.AllowedNext);
        Assert.Single(result.Value.Events);
    }

    [Fact]
    public async Task Estado_de_hoy_incluye_el_horario_programado()
    {
        var handler = Build.Today(_store, EmployeeUser(), new FakeClock(Now));

        var result = await handler.HandleAsync(null, CancellationToken.None);

        var schedule = result.Value.Schedule;
        Assert.NotNull(schedule);
        Assert.True(schedule.IsWorkday);
        Assert.Equal(new TimeOnly(9, 0), schedule.Start);
        Assert.Equal(new TimeOnly(18, 0), schedule.End);
        Assert.False(result.Value.IsHoliday);
    }

    [Fact]
    public async Task Estado_de_hoy_indica_si_es_festivo()
    {
        _store.Holidays.Add(Holiday.Create(_tenant.Id, new DateOnly(2026, 11, 2), "Día festivo de prueba").Value);
        var handler = Build.Today(_store, EmployeeUser(), new FakeClock(Now));

        var result = await handler.HandleAsync(null, CancellationToken.None);

        Assert.True(result.Value.IsHoliday);
    }

    [Fact]
    public async Task Empleado_no_puede_consultar_el_estado_de_otro()
    {
        var other = new FakeUser { TenantId = _tenant.Id, EmployeeId = Guid.CreateVersion7(), Roles = [Roles.Employee] };
        var handler = Build.Today(_store, other, new FakeClock(Now));

        var result = await handler.HandleAsync(_employee.Id, CancellationToken.None);

        Assert.Equal(ErrorType.Forbidden, result.Error!.Type);
    }

    [Fact]
    public async Task Validador_rechaza_coordenadas_incompletas()
    {
        var validator = new RegisterAccessValidator();

        var result = await validator.ValidateAsync(CheckIn(lat: 19.4, lon: null));

        Assert.False(result.IsValid);
    }
}
