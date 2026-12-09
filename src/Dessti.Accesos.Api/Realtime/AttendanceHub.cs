using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Dessti.Accesos.Api.Realtime;

/// <summary>
/// Canal en tiempo real de la empresa. Solo escucha (los clientes no envían comandos): al conectar, cada
/// usuario entra a los grupos que le corresponden según sus claims, que el servidor valida en el token.
///   managers:{empresa}  → administradores y supervisores, reciben la actividad de todo el equipo.
///   employee:{empleado} → los dispositivos del propio empleado, para sincronizar su jornada.
/// </summary>
[Authorize(Policy = "TenantUser")]
internal sealed class AttendanceHub : Hub
{
    public const string Path = "/hubs/attendance";

    public static string ManagersGroup(Guid tenantId) => $"managers:{tenantId:N}";

    public static string EmployeeGroup(Guid employeeId) => $"employee:{employeeId:N}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        if (user is null || !Guid.TryParse(user.FindFirst(AppClaims.TenantId)?.Value, out var tenantId))
        {
            Context.Abort();
            return;
        }

        if (user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Supervisor))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, ManagersGroup(tenantId));
        }

        if (Guid.TryParse(user.FindFirst(AppClaims.EmployeeId)?.Value, out var employeeId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, EmployeeGroup(employeeId));
        }

        await base.OnConnectedAsync();
    }
}

/// <summary>Difunde los eventos por SignalR. Nunca lanza: un aviso perdido no debe afectar la operación.</summary>
internal sealed class SignalRRealtimeNotifier(IHubContext<AttendanceHub> hub, ILogger<SignalRRealtimeNotifier> logger) : IRealtimeNotifier
{
    public const string AccessRegisteredEvent = "accessRegistered";

    public async Task AccessRegisteredAsync(Guid tenantId, AccessActivity activity, CancellationToken ct)
    {
        try
        {
            await hub.Clients
                .Groups(AttendanceHub.ManagersGroup(tenantId), AttendanceHub.EmployeeGroup(activity.EmployeeId))
                .SendAsync(AccessRegisteredEvent, activity, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudo difundir en tiempo real un acceso de la empresa {TenantId}.", tenantId);
        }
    }
}
