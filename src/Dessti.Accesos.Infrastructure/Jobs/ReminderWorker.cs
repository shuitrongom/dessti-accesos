using Dessti.Accesos.Application.Notifications;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dessti.Accesos.Infrastructure.Jobs;

/// <summary>
/// Revisa cada pocos minutos los recordatorios por correo de cada empresa activa (entrada no registrada y resumen
/// semanal). Cada empresa se procesa en su propio alcance; los avisos son idempotentes.
/// </summary>
internal sealed class ReminderWorker(
    IServiceScopeFactory scopes,
    IOptions<JobsOptions> options,
    ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.RemindersEnabled)
        {
            logger.LogInformation("Los recordatorios automáticos están desactivados.");
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.RemindersIntervalMinutes));
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
            using var timer = new PeriodicTimer(interval);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal.
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        List<Guid> tenantIds;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            tenantIds = await db.WithSystemScopeAsync(
                () => db.Tenants.IgnoreQueryFilters()
                    .Where(t => t.IsActive && (t.SendCheckInReminders || t.SendWeeklySummary || t.SubscriptionEndsOn != null))
                    .Select(t => t.Id)
                    .ToListAsync(ct),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No se pudo obtener la lista de empresas para los recordatorios.");
            return;
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<AppDbContext>().UseTenant(tenantId);
                var sent = await scope.ServiceProvider.GetRequiredService<ReminderService>().RunAsync(tenantId, ct);
                if (sent > 0)
                {
                    logger.LogInformation("Recordatorios: {Count} avisos enviados en la empresa {TenantId}.", sent, tenantId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Fallaron los recordatorios de la empresa {TenantId}.", tenantId);
            }
        }
    }
}
