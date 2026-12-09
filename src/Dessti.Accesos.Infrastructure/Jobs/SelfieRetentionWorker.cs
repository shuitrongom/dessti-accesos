using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dessti.Accesos.Infrastructure.Jobs;

/// <summary>
/// Retención de selfies: cada 6 horas elimina, empresa por empresa, las selfies de movimientos con más de 90 días.
/// Las selfies de referencia no se borran aquí: se reemplazan cuando el empleado vuelve a tomarla.
/// </summary>
internal sealed class SelfieRetentionWorker(IServiceScopeFactory scopes, ILogger<SelfieRetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            using var timer = new PeriodicTimer(Interval);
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
                () => db.Tenants.IgnoreQueryFilters().Where(t => t.IsActive).Select(t => t.Id).ToListAsync(ct),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No se pudo obtener la lista de empresas para la retención de selfies.");
            return;
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<AppDbContext>().UseTenant(tenantId);
                var deleted = await scope.ServiceProvider.GetRequiredService<SelfieRetentionService>().PurgeExpiredAsync(ct);
                if (deleted > 0)
                {
                    logger.LogInformation("Retención: {Count} selfies de más de 90 días eliminadas en la empresa {TenantId}.", deleted, tenantId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Falló la retención de selfies de la empresa {TenantId}.", tenantId);
            }
        }
    }
}
