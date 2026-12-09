using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Employees;
using Dessti.Accesos.Domain.Access;

namespace Dessti.Accesos.Application.Access;

public sealed record DeviceDto(
    Guid Id,
    DeviceKind Kind,
    string Platform,
    string Browser,
    string? Model,
    string? LastIpAddress,
    DateTimeOffset FirstSeenUtc,
    DateTimeOffset LastSeenUtc,
    int UseCount,
    DeviceApproval Approval = DeviceApproval.Approved);

/// <param name="AccessStatus">NoAccount (sin cuenta), Active, Suspended o Pending (aún con contraseña temporal).</param>
public sealed record EmployeeDevicesDto(
    Guid EmployeeId,
    string EmployeeNumber,
    string FullName,
    string Email,
    bool EmployeeActive,
    string AccessStatus,
    string? Role,
    IReadOnlyList<DeviceDto> Devices);

/// <summary>
/// Activación de dispositivos: por empleado, el estado de su acceso y los equipos (navegador de computadora o de
/// celular, con IP) desde los que registra. La app móvil nativa (APK/IPA) llegará en la fase 2.
/// </summary>
public sealed class DeviceHandlers(
    IEmployeeRepository employees,
    IDeviceRepository devices,
    IAuthService auth,
    TeamScope scope,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Autoriza o bloquea un equipo (solo cuenta si la empresa exige equipos autorizados).</summary>
    public async Task<Domain.Common.Result<DeviceDto>> SetApprovalAsync(Guid deviceId, bool approve, CancellationToken ct)
    {
        var found = await devices.GetManyAsync([deviceId], ct);
        var device = found.Count > 0 ? found[0] : null;
        if (device is null || !await scope.CanSeeAsync(device.EmployeeId, ct))
        {
            return Domain.Common.Error.NotFound("device.not_found", "El equipo no existe.");
        }

        // GetManyAsync no rastrea cambios: se vuelve a cargar el equipo con seguimiento.
        var tracked = await devices.FindAsync(device.EmployeeId, device.Fingerprint, ct);
        if (tracked is null)
        {
            return Domain.Common.Error.NotFound("device.not_found", "El equipo no existe.");
        }

        if (approve)
        {
            tracked.Approve(clock.GetUtcNow());
        }
        else
        {
            tracked.Block(clock.GetUtcNow());
        }

        await unitOfWork.SaveChangesAsync(ct);
        return new DeviceDto(tracked.Id, tracked.Kind, tracked.Platform, tracked.Browser, tracked.Model, tracked.LastIpAddress, tracked.FirstSeenUtc, tracked.LastSeenUtc, tracked.UseCount, tracked.Approval);
    }

    public async Task<IReadOnlyList<EmployeeDevicesDto>> ListAsync(string? search, CancellationToken ct)
    {
        var visible = await scope.VisibleEmployeeIdsAsync(ct);
        var people = await employees.ListAsync(search, null, 1, 500, ct, visible);
        var ids = people.Items.Select(e => e.Id).ToHashSet();
        var accounts = await auth.GetEmployeeAccountsAsync(ids, ct);
        var byEmployee = (await devices.ListAsync(ids, ct))
            .GroupBy(d => d.EmployeeId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.LastSeenUtc).ToList());

        return people.Items
            .Select(e =>
            {
                var account = accounts.GetValueOrDefault(e.Id);
                var status = account is null ? "NoAccount"
                    : !account.IsActive ? "Suspended"
                    : account.MustChangePassword ? "Pending"
                    : "Active";
                return new EmployeeDevicesDto(
                    e.Id,
                    e.EmployeeNumber,
                    e.FullName,
                    e.Email,
                    e.IsActive,
                    status,
                    account?.Role,
                    byEmployee.GetValueOrDefault(e.Id)?
                        .Select(d => new DeviceDto(d.Id, d.Kind, d.Platform, d.Browser, d.Model, d.LastIpAddress, d.FirstSeenUtc, d.LastSeenUtc, d.UseCount, d.Approval))
                        .ToList() ?? []);
            })
            .ToList();
    }
}
