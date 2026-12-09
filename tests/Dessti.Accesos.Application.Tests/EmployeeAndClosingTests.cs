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

public class EmployeeAndClosingTests
{
    // Martes 3 de noviembre de 2026, 12:00 UTC (06:00 en Ciudad de México).
    private static readonly DateTimeOffset Tuesday = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Monday = new(2026, 11, 2);

    private readonly FakeStore _store = new();
    private readonly FakeAuth _auth = new();
    private readonly Tenant _tenant;
    private readonly AttendancePolicy _policy;
    private readonly FakeUser _admin;

    public EmployeeAndClosingTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Tuesday.AddMonths(-6)).Value;
        _store.Tenant = _tenant;
        _policy = AttendancePolicy.Create(_tenant.Id, "General",
        [
            new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 30),
            new PolicyDay(DayOfWeek.Saturday, false, new TimeOnly(9, 0), new TimeOnly(14, 0), 0, 0),
            new PolicyDay(DayOfWeek.Sunday, false, new TimeOnly(9, 0), new TimeOnly(14, 0), 0, 0),
        ]).Value;
        _store.Policies.Add(_policy);
        _admin = new FakeUser { TenantId = _tenant.Id, Roles = [Roles.Admin] };
    }

    private Employee AddEmployee(string number, bool withPolicy = true, DateOnly? hired = null)
    {
        var employee = Employee.Create(_tenant.Id, number, $"Empleado {number}", $"{number}@demo.com", hired ?? new DateOnly(2026, 1, 1), Tuesday).Value;
        if (withPolicy)
        {
            employee.AssignPolicy(_policy.Id);
        }

        _store.EmployeeList.Add(employee);
        return employee;
    }

    private AttendanceClosingService Closing(DateTimeOffset now)
    {
        var clock = new FakeClock(now);
        var service = Build.Attendance(_store, clock);
        return new AttendanceClosingService(_store, _store, _store, service, Build.Schedules(_store), _store, clock);
    }

    private EmployeeAdminHandlers Admin(DateTimeOffset? now = null) =>
        new(_store, _store, _store, _store, _auth, _store, new FakeClock(now ?? Tuesday));

    [Fact]
    public async Task Cierre_registra_falta_de_quien_no_checo()
    {
        var employee = AddEmployee("E1");

        await Closing(Tuesday).CloseRecentDaysAsync(_tenant.Id, CancellationToken.None);

        var monday = Assert.Single(_store.SavedDays, d => d.EmployeeId == employee.Id && d.Date == Monday);
        Assert.Equal(AttendanceStatus.Absent, monday.Status);
    }

    [Fact]
    public async Task Cierre_marca_descanso_en_dias_no_laborales()
    {
        var employee = AddEmployee("E1");

        await Closing(Tuesday).CloseRecentDaysAsync(_tenant.Id, CancellationToken.None);

        var sunday = Assert.Single(_store.SavedDays, d => d.EmployeeId == employee.Id && d.Date == Monday.AddDays(-1));
        Assert.Equal(AttendanceStatus.RestDay, sunday.Status);
    }

    [Fact]
    public async Task Cierre_es_idempotente()
    {
        AddEmployee("E1");
        var closing = Closing(Tuesday);

        var first = await closing.CloseRecentDaysAsync(_tenant.Id, CancellationToken.None);
        var second = await closing.CloseRecentDaysAsync(_tenant.Id, CancellationToken.None);

        Assert.Equal(AttendanceClosingService.CatchUpDays, first);
        Assert.Equal(0, second);
    }

    [Fact]
    public async Task Cierre_omite_empleados_sin_politica_o_dados_de_baja()
    {
        AddEmployee("SIN", withPolicy: false);
        var terminated = AddEmployee("BAJA");
        terminated.Terminate(new DateOnly(2026, 10, 15));

        var processed = await Closing(Tuesday).CloseRecentDaysAsync(_tenant.Id, CancellationToken.None);

        Assert.Equal(0, processed);
        Assert.Empty(_store.SavedDays);
    }

    [Fact]
    public async Task Cierre_marca_salida_faltante_de_un_dia_calculado_antes_de_terminar()
    {
        var employee = AddEmployee("E1");
        var user = new FakeUser { TenantId = _tenant.Id, EmployeeId = employee.Id, Roles = [Roles.Employee] };
        var mondayMorning = new DateTimeOffset(2026, 11, 2, 9, 5, 0, TimeSpan.FromHours(-6));
        var clock = new FakeClock(mondayMorning);
        var register = Build.Register(_store, user, clock);
        await register.HandleAsync(new RegisterAccessCommand(employee.Id, AccessKind.CheckIn, null, null, null, AccessSource.Mobile), CancellationToken.None);
        Assert.False(Assert.Single(_store.SavedDays).MissingCheckOut);

        await Closing(Tuesday).CloseRecentDaysAsync(_tenant.Id, CancellationToken.None);

        var monday = Assert.Single(_store.SavedDays, d => d.Date == Monday);
        Assert.True(monday.MissingCheckOut);
        Assert.Equal(AttendanceStatus.OnTime, monday.Status);
    }

    [Fact]
    public async Task Baja_desactiva_la_cuenta_del_empleado()
    {
        var employee = AddEmployee("E1");

        var result = await Admin().TerminateAsync(employee.Id, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(employee.IsActive);
        Assert.False(_auth.EmployeeAccess[employee.Id]);
    }

    [Fact]
    public async Task Reactivar_devuelve_el_acceso()
    {
        var employee = AddEmployee("E1");
        await Admin().TerminateAsync(employee.Id, null, CancellationToken.None);

        var result = await Admin().ReactivateAsync(employee.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(employee.IsActive);
        Assert.True(_auth.EmployeeAccess[employee.Id]);
    }

    [Fact]
    public async Task Baja_con_fecha_futura_es_rechazada()
    {
        var employee = AddEmployee("E1");

        var result = await Admin().TerminateAsync(employee.Id, new DateOnly(2027, 1, 1), CancellationToken.None);

        Assert.Equal("employee.termination_in_future", result.Error!.Code);
        Assert.True(employee.IsActive);
    }

    [Fact]
    public async Task Actualizar_con_politica_de_otra_empresa_es_rechazado()
    {
        var employee = AddEmployee("E1");
        var foreignPolicy = Guid.CreateVersion7();

        var result = await Admin().UpdateAsync(employee.Id, new UpdateEmployeeCommand("Nuevo nombre", null, null, foreignPolicy, null), CancellationToken.None);

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Equal("Empleado E1", employee.FullName);
    }

    [Fact]
    public async Task Actualizar_cambia_datos_y_politica()
    {
        var employee = AddEmployee("E1", withPolicy: false);

        var result = await Admin().UpdateAsync(employee.Id, new UpdateEmployeeCommand("Ana López", "Ventas", "Gerente", _policy.Id, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("Ana López", employee.FullName);
        Assert.Equal("Ventas", employee.Department);
        Assert.Equal(_policy.Id, employee.PolicyId);
    }

    [Fact]
    public async Task Alta_respeta_el_limite_de_empleados_del_plan()
    {
        AddEmployee("E1");
        AddEmployee("E2");
        Assert.True(_tenant.SetEmployeeLimit(2).IsSuccess);
        var handler = new CreateEmployeeHandler(_store, _store, _store, _store, _auth, new FakeEmail(), new FakeEmailComposer(), new FakeUrls(), _admin, _store, new FakeClock(Tuesday));

        var result = await handler.HandleAsync(
            new CreateEmployeeCommand("E3", "Tercero", "tercero@demo.com", new DateOnly(2026, 11, 1), null, null, null, null, null),
            CancellationToken.None);

        Assert.Equal("tenant.employee_limit_reached", result.Error!.Code);
        Assert.Equal(2, _store.EmployeeList.Count);
    }

    [Fact]
    public async Task Reactivar_respeta_el_limite_de_empleados_del_plan()
    {
        AddEmployee("E1");
        var former = AddEmployee("E2");
        former.Terminate(new DateOnly(2026, 10, 1));
        Assert.True(_tenant.SetEmployeeLimit(1).IsSuccess);

        var result = await Admin().ReactivateAsync(former.Id, CancellationToken.None);

        Assert.Equal("tenant.employee_limit_reached", result.Error!.Code);
        Assert.False(former.IsActive);
    }

    [Fact]
    public async Task Alta_con_contrasena_invalida_no_crea_al_empleado()
    {
        _auth.RejectNewUsers = true;
        var handler = new CreateEmployeeHandler(_store, _store, _store, _store, _auth, new FakeEmail(), new FakeEmailComposer(), new FakeUrls(), _admin, _store, new FakeClock(Tuesday));

        var result = await handler.HandleAsync(
            new CreateEmployeeCommand("E9", "Nuevo", "nuevo@demo.com", new DateOnly(2026, 11, 1), null, null, null, null, "debil"),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Empty(_store.EmployeeList);
        Assert.Empty(_auth.Created);
    }

    [Fact]
    public async Task Alta_con_contrasena_envia_el_correo_de_bienvenida()
    {
        var mail = new FakeEmail();
        var handler = new CreateEmployeeHandler(_store, _store, _store, _store, _auth, mail, new FakeEmailComposer(), new FakeUrls(), _admin, _store, new FakeClock(Tuesday));

        await handler.HandleAsync(
            new CreateEmployeeCommand("E7", "Luis", "luis@demo.com", new DateOnly(2026, 11, 1), null, null, null, null, "Contrasena-Segura-1"),
            CancellationToken.None);

        var sent = Assert.Single(mail.Sent);
        Assert.Equal("luis@demo.com", sent.ToEmail);
    }

    [Fact]
    public async Task Alta_sin_contrasena_no_envia_correo()
    {
        var mail = new FakeEmail();
        var handler = new CreateEmployeeHandler(_store, _store, _store, _store, _auth, mail, new FakeEmailComposer(), new FakeUrls(), _admin, _store, new FakeClock(Tuesday));

        await handler.HandleAsync(
            new CreateEmployeeCommand("E8", "Eva", "eva@demo.com", new DateOnly(2026, 11, 1), null, null, null, null, null),
            CancellationToken.None);

        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task Importacion_crea_validas_e_informa_errores_por_fila()
    {
        AddEmployee("E1");
        var reader = new FakeImportReader(
        [
            new EmployeeImportRow(2, "N1", "Nuevo Uno", "uno@demo.com", null, null, null),
            new EmployeeImportRow(3, "E1", "Duplicado en base", "otro@demo.com", null, null, null),
            new EmployeeImportRow(4, "N2", "Correo repetido", "uno@demo.com", null, null, null),
            new EmployeeImportRow(5, "N3", "", "tres@demo.com", null, null, null),
            new EmployeeImportRow(6, "N4", "Nuevo Cuatro", "cuatro@demo.com", "Ventas", null, null),
        ]);
        var mail = new FakeEmail();
        var handler = Importer(reader, mail);

        var result = await handler.HandleAsync(new MemoryStream(), CancellationToken.None);

        // Fail-closed: con errores no se crea nada, ni cuentas ni correos.
        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.Created);
        Assert.Equal([3, 4, 5], result.Value.Errors.Select(e => e.RowNumber).Order().ToArray());
        Assert.Single(_store.EmployeeList);
        Assert.Empty(_auth.Created);
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task Importacion_valida_crea_empleados_cuentas_temporales_y_correos()
    {
        var reader = new FakeImportReader(
        [
            new EmployeeImportRow(2, "N1", "Nuevo Uno", "uno@demo.com", null, null, null),
            new EmployeeImportRow(3, "N4", "Nuevo Cuatro", "cuatro@demo.com", "Ventas", null, null),
        ]);
        var mail = new FakeEmail();
        var handler = Importer(reader, mail);

        var result = await handler.HandleAsync(new MemoryStream(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Created);
        Assert.Empty(result.Value.Errors);
        Assert.Equal(2, _auth.Created.Count);
        Assert.All(_auth.Created, u => Assert.True(u.MustChangePassword));
        Assert.Equal(2, mail.Sent.Count);
    }

    private ImportEmployeesHandler Importer(FakeImportReader reader, FakeEmail mail) =>
        new(reader, _store, _store, _auth, mail, new FakeEmailComposer(), new FakeUrls(), new FakePasswords(), new FakeReports(), _admin, _store, new FakeClock(Tuesday));

    [Fact]
    public async Task Importacion_de_archivo_vacio_es_rechazada()
    {
        var handler = Importer(new FakeImportReader([]), new FakeEmail());

        var result = await handler.HandleAsync(new MemoryStream(), CancellationToken.None);

        Assert.Equal("import.empty", result.Error!.Code);
    }

    [Fact]
    public async Task Alta_con_contrasena_crea_empleado_y_cuenta()
    {
        var handler = new CreateEmployeeHandler(_store, _store, _store, _store, _auth, new FakeEmail(), new FakeEmailComposer(), new FakeUrls(), _admin, _store, new FakeClock(Tuesday));

        var result = await handler.HandleAsync(
            new CreateEmployeeCommand("E9", "Nuevo", "Nuevo@Demo.com", new DateOnly(2026, 11, 1), null, null, _policy.Id, null, "Contrasena-Segura-1"),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var account = Assert.Single(_auth.Created);
        Assert.Equal(Roles.Employee, account.Role);
        Assert.Equal("nuevo@demo.com", account.Email);
        Assert.Equal(result.Value.Id, account.EmployeeId);
    }
}
