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

public class AccessImportTests
{
    // Miércoles 4 de noviembre de 2026, 20:00 UTC (14:00 en Ciudad de México).
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 20, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Monday = new(2026, 11, 2);

    private readonly FakeStore _store = new();
    private readonly Tenant _tenant;
    private readonly Employee _ana;

    public AccessImportTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddYears(-1)).Value;
        _store.Tenant = _tenant;
        var policy = AttendancePolicy.Create(_tenant.Id, "General",
        [
            new PolicyDay(DayOfWeek.Monday, true, new TimeOnly(9, 0), new TimeOnly(18, 0), 10, 30, 60),
        ]).Value;
        _store.Policies.Add(policy);
        _ana = Employee.Create(_tenant.Id, "E001", "Ana López", "ana@demo.com", new DateOnly(2026, 1, 1), Now).Value;
        _ana.AssignPolicy(policy.Id);
        _store.EmployeeList.Add(_ana);
    }

    private sealed class Reader(IReadOnlyList<AccessImportRow> rows) : IAccessImportReader
    {
        public Result<IReadOnlyList<AccessImportRow>> Read(Stream file) => Result<IReadOnlyList<AccessImportRow>>.Success(rows);
    }

    private ImportAccessesHandler Handler(params AccessImportRow[] rows)
    {
        var clock = new FakeClock(Now);
        var admin = new FakeUser { TenantId = _tenant.Id, Roles = [Roles.Admin] };
        return new ImportAccessesHandler(
            new Reader(rows), _store, _store, _store, Build.Attendance(_store, clock), Build.Schedules(_store), new FakeReports(),
            new TeamScope(_store, admin), admin, _store, clock);
    }

    [Fact]
    public async Task Carga_valida_guarda_movimientos_y_calcula_el_dia()
    {
        var result = await Handler(
            new AccessImportRow(2, "E001", Monday, new TimeOnly(9, 2), new TimeOnly(14, 0), new TimeOnly(14, 55), new TimeOnly(18, 5)))
            .HandleAsync(new MemoryStream(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Value.MovementsStored);
        Assert.Equal(4, _store.SavedEvents.Count);
        Assert.All(_store.SavedEvents, e => Assert.Equal(AccessSource.Import, e.Source));
        var day = Assert.Single(_store.SavedDays);
        Assert.Equal(AttendanceStatus.OnTime, day.Status);
    }

    [Fact]
    public async Task Con_errores_no_se_guarda_nada_y_se_informa_cada_fila()
    {
        var result = await Handler(
            new AccessImportRow(2, "E001", Monday, new TimeOnly(9, 0), null, null, new TimeOnly(18, 0)),
            new AccessImportRow(3, "X999", Monday, new TimeOnly(9, 0), null, null, null),
            new AccessImportRow(4, "E001", Monday.AddDays(1), new TimeOnly(9, 0), new TimeOnly(14, 0), null, null),
            new AccessImportRow(5, "E001", Monday.AddDays(5), new TimeOnly(9, 0), null, null, null),
            new AccessImportRow(6, "E001", Monday.AddDays(-1), new TimeOnly(18, 0), null, null, new TimeOnly(9, 0)))
            .HandleAsync(new MemoryStream(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.MovementsStored);
        Assert.Equal([3, 4, 5, 6], result.Value.Errors.Select(e => e.RowNumber).ToArray());
        Assert.Empty(_store.SavedEvents);
    }

    [Fact]
    public async Task Dia_duplicado_en_el_archivo_se_rechaza()
    {
        var result = await Handler(
            new AccessImportRow(2, "E001", Monday, new TimeOnly(9, 0), null, null, null),
            new AccessImportRow(3, "E001", Monday, new TimeOnly(9, 5), null, null, null))
            .HandleAsync(new MemoryStream(), CancellationToken.None);

        Assert.Equal(3, Assert.Single(result.Value.Errors).RowNumber);
    }
}
