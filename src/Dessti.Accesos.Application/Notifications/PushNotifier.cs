using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Notifications;
using Microsoft.Extensions.Logging;

namespace Dessti.Accesos.Application.Notifications;

/// <param name="Route">Pantalla de la app que se abre al tocar la notificación ("incidences", "home").</param>
public sealed record PushMessage(string Title, string Body, string? Route = null);

public enum PushOutcome
{
    Sent,

    /// <summary>El token ya no sirve (app desinstalada o token vencido): hay que borrarlo.</summary>
    InvalidToken,

    Failed,
    NotConfigured,
}

/// <summary>Entrega un aviso a un teléfono (FCM en Android, APNs en iPhone).</summary>
public interface IPushSender
{
    Task<PushOutcome> SendAsync(PushMessage message, PushPlatform platform, string token, CancellationToken ct);
}

public interface IPushNotifier
{
    /// <summary>Avisa a todos los teléfonos registrados de esas personas. Nunca lanza excepciones: un aviso fallido no debe romper la operación.</summary>
    Task NotifyEmployeesAsync(IReadOnlyCollection<Guid> employeeIds, PushMessage message, CancellationToken ct);
}

public sealed class PushNotifier(IPushDeviceRepository devices, IPushSender sender, IUnitOfWork unitOfWork, ILogger<PushNotifier> logger) : IPushNotifier
{
    public async Task NotifyEmployeesAsync(IReadOnlyCollection<Guid> employeeIds, PushMessage message, CancellationToken ct)
    {
        try
        {
            var targets = await devices.ListForEmployeesAsync(employeeIds, ct);
            var expired = false;
            foreach (var device in targets)
            {
                var outcome = await sender.SendAsync(message, device.Platform, device.Token, ct);
                if (outcome == PushOutcome.InvalidToken)
                {
                    devices.Remove(device);
                    expired = true;
                }
                else if (outcome == PushOutcome.Failed)
                {
                    logger.LogWarning("No se pudo entregar una notificación push ({Platform}).", device.Platform);
                }
            }

            if (expired)
            {
                await unitOfWork.SaveChangesAsync(ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Falló el envío de notificaciones push.");
        }
    }
}
