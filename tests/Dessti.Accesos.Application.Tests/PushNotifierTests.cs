using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Notifications;
using Dessti.Accesos.Domain.Notifications;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dessti.Accesos.Application.Tests;

public sealed class PushNotifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _employee = Guid.NewGuid();
    private readonly FakeDevices _devices = new();
    private readonly FakeSender _sender = new();
    private readonly FakeUnit _unit = new();

    private PushNotifier Notifier() => new(_devices, _sender, _unit, NullLogger<PushNotifier>.Instance);

    private PushDevice Device(PushPlatform platform, string token)
    {
        var device = PushDevice.Create(_tenant, Guid.NewGuid(), _employee, platform, token, "Teléfono", "1.0.0", Now).Value;
        _devices.Items.Add(device);
        return device;
    }

    [Fact]
    public async Task Envia_a_todos_los_telefonos_del_empleado()
    {
        Device(PushPlatform.Android, "android-token-aaaaaaaaaaaa");
        Device(PushPlatform.Ios, "ios-token-bbbbbbbbbbbbbbbbbb");

        await Notifier().NotifyEmployeesAsync([_employee], new PushMessage("Hola", "Mensaje", "home"), CancellationToken.None);

        Assert.Equal(2, _sender.Sent.Count);
        Assert.Contains(_sender.Sent, s => s.Platform == PushPlatform.Android);
        Assert.Contains(_sender.Sent, s => s.Platform == PushPlatform.Ios);
        Assert.Equal(0, _unit.Saves);
    }

    [Fact]
    public async Task Borra_los_tokens_que_ya_no_sirven()
    {
        Device(PushPlatform.Android, "android-vencido-cccccccccc");
        Device(PushPlatform.Ios, "ios-vigente-dddddddddddddd");
        _sender.Invalid.Add("android-vencido-cccccccccc");

        await Notifier().NotifyEmployeesAsync([_employee], new PushMessage("Hola", "Mensaje"), CancellationToken.None);

        var remaining = Assert.Single(_devices.Items);
        Assert.Equal("ios-vigente-dddddddddddddd", remaining.Token);
        Assert.Equal(1, _unit.Saves);
    }

    [Fact]
    public async Task Un_fallo_del_proveedor_no_rompe_la_operacion()
    {
        Device(PushPlatform.Android, "android-token-eeeeeeeeeeee");
        _sender.Throw = true;

        var exception = await Record.ExceptionAsync(() =>
            Notifier().NotifyEmployeesAsync([_employee], new PushMessage("Hola", "Mensaje"), CancellationToken.None));

        Assert.Null(exception);
        Assert.Single(_devices.Items);
    }

    private sealed class FakeDevices : IPushDeviceRepository
    {
        public List<PushDevice> Items { get; } = [];

        public Task<PushDevice?> GetByTokenAsync(string token, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(d => d.Token == token));

        public Task<IReadOnlyList<PushDevice>> ListForEmployeesAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PushDevice>>(Items.Where(d => d.EmployeeId is { } id && employeeIds.Contains(id)).ToList());

        public void Add(PushDevice device) => Items.Add(device);

        public void Remove(PushDevice device) => Items.Remove(device);
    }

    private sealed class FakeSender : IPushSender
    {
        public List<(PushPlatform Platform, string Token)> Sent { get; } = [];
        public HashSet<string> Invalid { get; } = [];
        public bool Throw { get; set; }

        public Task<PushOutcome> SendAsync(PushMessage message, PushPlatform platform, string token, CancellationToken ct)
        {
            if (Throw)
            {
                throw new InvalidOperationException("Proveedor caído");
            }

            Sent.Add((platform, token));
            return Task.FromResult(Invalid.Contains(token) ? PushOutcome.InvalidToken : PushOutcome.Sent);
        }
    }

    private sealed class FakeUnit : IUnitOfWork
    {
        public int Saves { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken ct)
        {
            Saves++;
            return Task.FromResult(0);
        }
    }
}
