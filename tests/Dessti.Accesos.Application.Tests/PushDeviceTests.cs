using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Notifications;
using Dessti.Accesos.Domain.Notifications;

namespace Dessti.Accesos.Application.Tests;

public class PushDeviceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 11, 15, 0, 0, TimeSpan.Zero);
    private static readonly string Token = new('a', 40);

    private sealed class FakePushDevices : IPushDeviceRepository
    {
        public List<PushDevice> Items { get; } = [];

        public Task<PushDevice?> GetByTokenAsync(string token, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(d => d.Token == token));

        public Task<IReadOnlyList<PushDevice>> ListForEmployeesAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PushDevice>>(Items.Where(d => d.EmployeeId is { } id && employeeIds.Contains(id)).ToList());

        public void Add(PushDevice device) => Items.Add(device);

        public void Remove(PushDevice device) => Items.Remove(device);
    }

    private readonly FakePushDevices _devices = new();
    private readonly Guid _tenant = Guid.CreateVersion7();

    private (PushDeviceHandlers Handler, FakeUser User) For(Guid? employeeId = null)
    {
        var user = new FakeUser { TenantId = _tenant, EmployeeId = employeeId ?? Guid.CreateVersion7(), Roles = [Roles.Employee] };
        return (new PushDeviceHandlers(_devices, user, new FakeStore(), new FakeClock(Now)), user);
    }

    [Fact]
    public async Task Registra_un_telefono_y_si_se_repite_el_token_solo_lo_actualiza()
    {
        var (handler, user) = For();

        var first = await handler.RegisterAsync(new RegisterPushDeviceCommand(Token, "android", "Pixel 9", "1.0.0"), CancellationToken.None);
        var again = await handler.RegisterAsync(new RegisterPushDeviceCommand(Token, "ANDROID", "Pixel 9 Pro", "1.0.1"), CancellationToken.None);

        Assert.True(first.IsSuccess && again.IsSuccess);
        var device = Assert.Single(_devices.Items);
        Assert.Equal((user.EmployeeId, PushPlatform.Android, "Pixel 9 Pro", "1.0.1"), (device.EmployeeId, device.Platform, device.DeviceName, device.AppVersion));
    }

    [Fact]
    public async Task Un_telefono_compartido_pasa_al_ultimo_usuario_que_inicia_sesion()
    {
        var (anaHandler, _) = For();
        var (betoHandler, beto) = For();
        await anaHandler.RegisterAsync(new RegisterPushDeviceCommand(Token, "ios", null, null), CancellationToken.None);

        await betoHandler.RegisterAsync(new RegisterPushDeviceCommand(Token, "ios", null, null), CancellationToken.None);

        Assert.Equal(beto.EmployeeId, Assert.Single(_devices.Items).EmployeeId);
    }

    [Fact]
    public async Task Rechaza_tokens_o_plataformas_invalidos()
    {
        var (handler, _) = For();

        Assert.Equal("push.token_invalid", (await handler.RegisterAsync(new RegisterPushDeviceCommand("corto", "ios", null, null), CancellationToken.None)).Error!.Code);
        Assert.Equal("push.token_invalid", (await handler.RegisterAsync(new RegisterPushDeviceCommand(null, "ios", null, null), CancellationToken.None)).Error!.Code);
        Assert.Equal("push.platform_invalid", (await handler.RegisterAsync(new RegisterPushDeviceCommand(Token, "windows", null, null), CancellationToken.None)).Error!.Code);
        Assert.Empty(_devices.Items);
    }

    [Fact]
    public async Task Solo_el_dueno_da_de_baja_su_telefono()
    {
        var (owner, _) = For();
        var (other, _) = For();
        await owner.RegisterAsync(new RegisterPushDeviceCommand(Token, "ios", null, null), CancellationToken.None);

        await other.UnregisterAsync(new UnregisterPushDeviceCommand(Token), CancellationToken.None);
        Assert.Single(_devices.Items);

        var removed = await owner.UnregisterAsync(new UnregisterPushDeviceCommand(Token), CancellationToken.None);
        Assert.True(removed.IsSuccess);
        Assert.Empty(_devices.Items);
    }
}
