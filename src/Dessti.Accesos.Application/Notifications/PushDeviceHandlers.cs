using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Domain.Notifications;

namespace Dessti.Accesos.Application.Notifications;

/// <param name="Platform">"android" o "ios".</param>
public sealed record RegisterPushDeviceCommand(string? Token, string? Platform, string? DeviceName, string? AppVersion);

public sealed record UnregisterPushDeviceCommand(string? Token);

public interface IPushDeviceRepository
{
    Task<PushDevice?> GetByTokenAsync(string token, CancellationToken ct);
    Task<IReadOnlyList<PushDevice>> ListForEmployeesAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken ct);
    void Add(PushDevice device);
    void Remove(PushDevice device);
}

/// <summary>Altas y bajas de los teléfonos que reciben notificaciones push (cada usuario administra los suyos).</summary>
public sealed class PushDeviceHandlers(IPushDeviceRepository devices, ICurrentUser currentUser, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task<Result> RegisterAsync(RegisterPushDeviceCommand command, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.no_session", "No hay una sesión activa.");
        }

        if (PushDevice.CheckToken(command.Token) is { } invalidToken)
        {
            return invalidToken;
        }

        if (!TryParsePlatform(command.Platform, out var platform))
        {
            return new Error("push.platform_invalid", "La plataforma debe ser android o ios.");
        }

        var token = command.Token!.Trim();
        var now = clock.GetUtcNow();
        var existing = await devices.GetByTokenAsync(token, ct);
        if (existing is null)
        {
            var created = PushDevice.Create(currentUser.TenantId, userId, currentUser.EmployeeId, platform, token, command.DeviceName, command.AppVersion, now);
            if (created.IsFailure)
            {
                return created.Error!;
            }

            devices.Add(created.Value);
        }
        else
        {
            existing.Refresh(userId, currentUser.EmployeeId, platform, command.DeviceName, command.AppVersion, now);
        }

        await unitOfWork.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>Se llama al cerrar sesión: el teléfono deja de recibir avisos de esa cuenta.</summary>
    public async Task<Result> UnregisterAsync(UnregisterPushDeviceCommand command, CancellationToken ct)
    {
        if (PushDevice.CheckToken(command.Token) is { } invalidToken)
        {
            return invalidToken;
        }

        // Solo se elimina si es del propio usuario: nadie puede dar de baja el teléfono de otra persona.
        if (await devices.GetByTokenAsync(command.Token!.Trim(), ct) is { } existing && existing.UserId == currentUser.UserId)
        {
            devices.Remove(existing);
            await unitOfWork.SaveChangesAsync(ct);
        }

        return Result.Success();
    }

    private static bool TryParsePlatform(string? text, out PushPlatform platform)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "android":
                platform = PushPlatform.Android;
                return true;
            case "ios":
                platform = PushPlatform.Ios;
                return true;
            default:
                platform = default;
                return false;
        }
    }
}
