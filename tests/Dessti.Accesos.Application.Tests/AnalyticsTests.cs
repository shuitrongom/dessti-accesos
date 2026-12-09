using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Attendance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

public class AnalyticsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 20, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Monday = new(2026, 11, 2);

    private readonly FakeStore _store = new();
    private readonly Tenant _tenant;
    private readonly Employee _ana;
    private readonly Employee _beto;

    public AnalyticsTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddYears(-1)).Value;
        _store.Tenant = _tenant;
        _ana = Employee.Create(_tenant.Id, "E1", "Ana", "ana@demo.com", new DateOnly(2026, 1, 1), Now, "Ventas").Value;
        _beto = Employee.Create(_tenant.Id, "E2", "Beto", "beto@demo.com", new DateOnly(2026, 1, 1), Now, "Ventas").Value;
        _store.EmployeeList.AddRange([_ana, _beto]);

        // Ana: puntual, retardo, falta sin registro. Beto: puntual y llegada después del umbral (entrada con falta).
        Day(_ana, Monday, AttendanceStatus.OnTime, checkedIn: true);
        Day(_ana, Monday.AddDays(1), AttendanceStatus.Late, checkedIn: true);
        Day(_ana, Monday.AddDays(2), AttendanceStatus.Absent, checkedIn: false);
        Day(_beto, Monday, AttendanceStatus.OnTime, checkedIn: true);
        Day(_beto, Monday.AddDays(1), AttendanceStatus.Absent, checkedIn: true);
        Day(_beto, Monday.AddDays(5), AttendanceStatus.RestDay, checkedIn: false);
    }

    private void Day(Employee employee, DateOnly date, AttendanceStatus status, bool checkedIn)
    {
        var checkIn = checkedIn ? new DateTimeOffset(date.ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero) : (DateTimeOffset?)null;
        var result = new AttendanceResult(status, checkIn, checkIn?.AddHours(9), checkedIn ? 480 : 0, status == AttendanceStatus.Late ? 15 : 0, 0, false);
        _store.SavedDays.Add(AttendanceDay.From(_tenant.Id, employee.Id, date, result, Now));
    }

    private AttendanceAnalyticsHandler Handler()
    {
        var admin = new FakeUser { TenantId = _tenant.Id, Roles = [Roles.Admin] };
        var report = new AttendanceReportHandler(_store, _store, _store, admin, new TeamScope(_store, admin), _store, new FakeClock(Now));
        return new AttendanceAnalyticsHandler(report, _store);
    }

    [Fact]
    public async Task Por_empleado_calcula_porcentajes_sobre_dias_laborales()
    {
        var result = await Handler().HandleAsync(Monday, Monday.AddDays(6), AnalyticsGroupBy.Employee, CancellationToken.None);

        var ana = result.Value.Rows.Single(r => r.Label == "Ana");
        Assert.Equal(3, ana.Workdays);
        Assert.Equal(1, ana.OnTime);
        Assert.Equal(1, ana.Late);
        Assert.Equal(1, ana.NoRecord);
        Assert.Equal(1d / 3, ana.Punctuality, 6);

        var beto = result.Value.Rows.Single(r => r.Label == "Beto");
        Assert.Equal(2, beto.Workdays); // El descanso no cuenta.
        Assert.Equal(1, beto.EntryWithAbsence);
        Assert.Equal(0, beto.NoRecord);
    }

    [Fact]
    public async Task Fila_general_y_agrupacion_por_departamento()
    {
        var result = await Handler().HandleAsync(Monday, Monday.AddDays(6), AnalyticsGroupBy.Department, CancellationToken.None);

        var ventas = Assert.Single(result.Value.Rows);
        Assert.Equal("Ventas", ventas.Label);
        Assert.Equal(2, ventas.People);
        Assert.Equal(5, result.Value.General.Workdays);
        Assert.Equal(2, result.Value.General.OnTime);
        Assert.Equal(3, result.Value.Trend.Count(t => t.OnTime + t.Late + t.Absent > 0));
    }
}
