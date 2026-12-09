using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;

namespace Dessti.Accesos.Application.Tests;

public class EmployeePhotoTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 15, 5, 0, TimeSpan.Zero);
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private readonly FakeStore _store = new();
    private readonly Tenant _tenant;
    private readonly Employee _supervisor;
    private readonly Employee _member;
    private readonly Employee _outsider;

    public EmployeePhotoTests()
    {
        _tenant = Tenant.Create("Demo", "America/Mexico_City", Now.AddMonths(-3)).Value;
        _store.Tenant = _tenant;
        _supervisor = Add("S1");
        _member = Add("E1");
        _outsider = Add("E2");
        _member.AssignManager(_supervisor.Id);
    }

    private Employee Add(string number)
    {
        var employee = Employee.Create(_tenant.Id, number, $"Persona {number}", $"{number.ToLowerInvariant()}@demo.com", new DateOnly(2026, 1, 1), Now).Value;
        _store.EmployeeList.Add(employee);
        return employee;
    }

    /// <summary>Normalizador de mentira: acepta lo que empiece con la firma JPEG y lo devuelve tal cual.</summary>
    private sealed class FakeImages : IImageProcessor
    {
        public Result<ProcessedImage> NormalizeAvatar(byte[] original) =>
            original.Length > 2 && original[0] == 0xFF
                ? new ProcessedImage(original, "image/jpeg")
                : new Error("photo.invalid_format", "La foto debe ser una imagen JPG, PNG o WebP.");
    }

    private EmployeePhotoHandlers Handler(FakeUser user) =>
        new(_store, new FakeImages(), new TeamScope(_store, user), user, _store, new FakeClock(Now));

    private FakeUser Admin() => new() { TenantId = _tenant.Id, Roles = [Roles.Admin] };

    private FakeUser As(Employee employee, string role) => new() { TenantId = _tenant.Id, EmployeeId = employee.Id, Roles = [role] };

    [Fact]
    public async Task Administrador_sube_la_foto_de_cualquier_empleado_y_queda_la_version()
    {
        var result = await Handler(Admin()).UploadAsync(_outsider.Id, Jpeg, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value.PhotoVersion);
        Assert.Equal(EmployeePhoto.VersionOf(Now), _outsider.PhotoUpdatedAtUtc is { } at ? EmployeePhoto.VersionOf(at) : null);
        Assert.Single(_store.Photos);
    }

    [Fact]
    public async Task Empleado_solo_cambia_su_propia_foto()
    {
        var me = As(_member, Roles.Employee);

        var own = await Handler(me).UploadAsync(_member.Id, Jpeg, CancellationToken.None);
        var other = await Handler(me).UploadAsync(_outsider.Id, Jpeg, CancellationToken.None);
        var removeOther = await Handler(me).RemoveAsync(_outsider.Id, CancellationToken.None);

        Assert.True(own.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, other.Error!.Type);
        Assert.Equal(ErrorType.Forbidden, removeOther.Error!.Type);
        Assert.Null(_outsider.PhotoUpdatedAtUtc);
    }

    [Fact]
    public async Task Supervisor_ve_la_foto_de_su_equipo_pero_no_la_cambia_ni_ve_la_de_otros()
    {
        await Handler(Admin()).UploadAsync(_member.Id, Jpeg, CancellationToken.None);
        await Handler(Admin()).UploadAsync(_outsider.Id, Jpeg, CancellationToken.None);
        var supervisor = As(_supervisor, Roles.Supervisor);

        var team = await Handler(supervisor).GetAsync(_member.Id, CancellationToken.None);
        var outside = await Handler(supervisor).GetAsync(_outsider.Id, CancellationToken.None);
        var change = await Handler(supervisor).UploadAsync(_member.Id, Jpeg, CancellationToken.None);

        Assert.NotNull(team);
        Assert.Equal("image/jpeg", team.ContentType);
        Assert.Null(outside);
        Assert.Equal(ErrorType.Forbidden, change.Error!.Type);
    }

    [Fact]
    public async Task Rechaza_archivos_vacios_enormes_o_que_no_son_imagen()
    {
        var admin = Handler(Admin());

        Assert.Equal("photo.empty", (await admin.UploadAsync(_member.Id, [], CancellationToken.None)).Error!.Code);
        Assert.Equal("photo.too_large", (await admin.UploadAsync(_member.Id, new byte[EmployeePhotoHandlers.MaxUploadBytes + 1], CancellationToken.None)).Error!.Code);
        Assert.Equal("photo.invalid_format", (await admin.UploadAsync(_member.Id, "<svg/>"u8.ToArray(), CancellationToken.None)).Error!.Code);
        Assert.Empty(_store.Photos);
        Assert.Null(_member.PhotoUpdatedAtUtc);
    }

    [Fact]
    public async Task Cambiar_y_quitar_la_foto_actualiza_la_version_y_borra_el_archivo()
    {
        var admin = Handler(Admin());
        await admin.UploadAsync(_member.Id, Jpeg, CancellationToken.None);
        await admin.UploadAsync(_member.Id, [0xFF, 0xD8, 0xFF, 9, 9], CancellationToken.None);

        Assert.Single(_store.Photos); // Reemplaza, no acumula.

        var removed = await admin.RemoveAsync(_member.Id, CancellationToken.None);

        Assert.True(removed.IsSuccess);
        Assert.Null(removed.Value.PhotoVersion);
        Assert.Empty(_store.Photos);
        Assert.Null(_member.PhotoUpdatedAtUtc);
    }
}
