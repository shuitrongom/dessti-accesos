using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

public class TeamAndAccessTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 15, 5, 0, TimeSpan.Zero);

    private readonly FakeStore _store = new();
    private readonly FakeAuth _auth = new();
    private readonly Tenant _tenant;
    private readonly Employee _supervisor;
    private readonly Employee _teamMember;
    private readonly Employee _outsider;

    public TeamAndAccessTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddMonths(-3)).Value;
        _store.Tenant = _tenant;
        _supervisor = Add("S1", "Sofía Supervisora");
        _teamMember = Add("E1", "Ernesto Equipo");
        _outsider = Add("E2", "Olga Otra Área");
        _teamMember.AssignManager(_supervisor.Id);
        _auth.RolesByEmployee[_supervisor.Id] = Roles.Supervisor;
    }

    private Employee Add(string number, string name)
    {
        var employee = Employee.Create(_tenant.Id, number, name, $"{number.ToLowerInvariant()}@demo.com", new DateOnly(2026, 1, 1), Now).Value;
        _store.EmployeeList.Add(employee);
        return employee;
    }

    private FakeUser SupervisorUser() => new() { TenantId = _tenant.Id, EmployeeId = _supervisor.Id, Roles = [Roles.Supervisor] };

    private FakeUser AdminUser() => new() { TenantId = _tenant.Id, Roles = [Roles.Admin] };

    [Fact]
    public async Task Supervisor_solo_ve_a_su_equipo_y_a_si_mismo()
    {
        var user = SupervisorUser();
        var handler = new ListEmployeesHandler(_store, _auth, new TeamScope(_store, user));

        var result = await handler.HandleAsync(null, null, 1, 50, CancellationToken.None);

        Assert.Equal(
            new[] { _supervisor.Id, _teamMember.Id }.Order(),
            result.Items.Select(e => e.Id).Order());
        Assert.DoesNotContain(result.Items, e => e.Id == _outsider.Id);
    }

    [Fact]
    public async Task Administrador_ve_a_toda_la_empresa()
    {
        var user = AdminUser();
        var handler = new ListEmployeesHandler(_store, _auth, new TeamScope(_store, user));

        var result = await handler.HandleAsync(null, null, 1, 50, CancellationToken.None);

        Assert.Equal(3, result.Items.Count);
    }

    [Fact]
    public async Task Supervisor_no_registra_accesos_fuera_de_su_equipo()
    {
        var user = SupervisorUser();
        var clock = new FakeClock(Now);
        var register = Build.Register(_store, user, clock);

        var outside = await register.HandleAsync(new RegisterAccessCommand(_outsider.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);
        var inside = await register.HandleAsync(new RegisterAccessCommand(_teamMember.Id, AccessKind.CheckIn, null, null, null, AccessSource.Web), CancellationToken.None);

        Assert.Equal("access.not_allowed", outside.Error!.Code);
        Assert.True(inside.IsSuccess);
    }

    [Fact]
    public async Task Supervisor_no_consulta_asistencia_de_otra_area()
    {
        var user = SupervisorUser();
        var report = new AttendanceReportHandler(_store, _store, _store, user, new TeamScope(_store, user), _store, new FakeClock(Now));

        var result = await report.HandleAsync(_outsider.Id, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 2), CancellationToken.None);

        Assert.Equal("report.not_allowed", result.Error!.Code);
    }

    private EmployeeAdminHandlers Admin() => new(_store, _store, _store, _store, _auth, _store, new FakeClock(Now));

    [Fact]
    public async Task Asignar_supervisor_sin_rol_se_rechaza()
    {
        var result = await Admin().UpdateAsync(
            _outsider.Id, new UpdateEmployeeCommand(_outsider.FullName, null, null, null, null, _teamMember.Id), CancellationToken.None);

        Assert.Equal("employee.manager_not_supervisor", result.Error!.Code);
    }

    [Fact]
    public async Task Asignar_supervisor_valido_y_detectar_ciclo()
    {
        var ok = await Admin().UpdateAsync(
            _outsider.Id, new UpdateEmployeeCommand(_outsider.FullName, null, null, null, null, _supervisor.Id), CancellationToken.None);
        Assert.True(ok.IsSuccess);
        Assert.Equal(_supervisor.Id, ok.Value.ManagerId);

        // Si la supervisora quedara a cargo de alguien de su propio equipo se formaría un ciclo.
        _auth.RolesByEmployee[_teamMember.Id] = Roles.Supervisor;
        var cycle = await Admin().UpdateAsync(
            _supervisor.Id, new UpdateEmployeeCommand(_supervisor.FullName, null, null, null, null, _teamMember.Id), CancellationToken.None);
        Assert.Equal("employee.manager_cycle", cycle.Error!.Code);
    }

    [Fact]
    public async Task Baja_del_supervisor_libera_a_su_equipo()
    {
        var result = await Admin().TerminateAsync(_supervisor.Id, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(_teamMember.ManagerId);
    }

    [Fact]
    public async Task Baja_del_ultimo_administrador_se_rechaza()
    {
        _auth.RolesByEmployee[_outsider.Id] = Roles.Admin;

        var result = await Admin().TerminateAsync(_outsider.Id, null, CancellationToken.None);

        Assert.Equal("auth.last_admin", result.Error!.Code);
        Assert.True(_outsider.IsActive);
    }

    private EmployeeAccessHandlers Access(FakeEmail mail, FakeUser? user = null) =>
        new(_store, _store, _auth, new FakePasswords(), mail, new FakeEmailComposer(), new FakeUrls(), user ?? AdminUser(), _store);

    [Fact]
    public async Task Dar_acceso_crea_cuenta_temporal_y_envia_correo()
    {
        var mail = new FakeEmail();

        var result = await Access(mail).GrantAccessAsync(_outsider.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(Roles.Employee, result.Value.Account!.Role);
        Assert.True(Assert.Single(_auth.Created).MustChangePassword);
        Assert.Single(mail.Sent);
    }

    [Fact]
    public async Task Restablecer_contrasena_envia_temporal_y_no_la_devuelve()
    {
        var mail = new FakeEmail();

        var result = await Access(mail).ResetPasswordAsync(_supervisor.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(_auth.TemporaryPasswords);
        Assert.Equal("Temporal", Assert.Single(mail.Sent).Subject);
    }

    [Fact]
    public async Task Nadie_cambia_su_propio_rol()
    {
        var selfAdmin = new FakeUser { TenantId = _tenant.Id, EmployeeId = _supervisor.Id, Roles = [Roles.Admin] };

        var result = await Access(new FakeEmail(), selfAdmin).SetRoleAsync(_supervisor.Id, new SetEmployeeRoleCommand(Roles.Admin), CancellationToken.None);

        Assert.Equal("auth.own_role", result.Error!.Code);
    }
}
