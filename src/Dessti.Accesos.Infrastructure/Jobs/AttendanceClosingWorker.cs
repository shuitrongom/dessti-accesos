using Dessti.Accesos.Application.Attendance;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dessti.Accesos.Infrastructure.Jobs;

public sealed class JobsOptions
{
    public const string SectionName = "Jobs";

    public bool AttendanceClosingEnabled { get; set; } = true;

    /// <summary>Cada cuántos minutos se ejecuta el cierre de asistencia (mínimo 5).</summary>
    public int AttendanceClosingIntervalMinutes { get; set; } = 60;

    public bool RemindersEnabled { get; set; } = true;

    /// <summary>Cada cuántos minutos se revisan los recordatorios (mínimo 1).</summary>
    public int RemindersIntervalMinutes { get; set; } = 5;

    /// <summary>Resumen diario por correo de los avisos de la plataforma para los super administradores.</summary>
    public bool PlatformDigestEnabled { get; set; } = true;

    /// <summary>Hora local (0-23) a partir de la cual se envía el resumen del día.</summary>
    public int PlatformDigestHour { get; set; } = 8;

    /// <summary>Zona horaria de Dess-Ti para decidir "la hora" del resumen.</summary>
    public string PlatformDigestTimeZone { get; set; } = "America/Mexico_City";
}

/// <summary>
/// Ejecuta periódicamente el cierre de asistencia de cada empresa activa. Cada empresa se procesa
/// en su propio contexto aislado: un error en una no afecta a las demás.
/// En IIS requiere el grupo de aplicaciones en modo "AlwaysRunning" para no detenerse por inactividad.
/// </summary>
internal sealed class AttendanceClosingWorker(
    IServiceScopeFactory scopes,
    IOptions<JobsOptions> options,
    ILogger<AttendanceClosingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.AttendanceClosingEnabled)
        {
            logger.LogInformation("El cierre automático de asistencia está desactivado.");
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Max(5, options.Value.AttendanceClosingIntervalMinutes));

        try
        {
            // Pausa inicial para no competir con el arranque de la aplicación.
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);

            using var timer = new PeriodicTimer(interval);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal de la aplicación.
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        List<Guid> tenantIds;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Única consulta entre empresas; cada empresa se procesa después en su propio alcance.
            tenantIds = await db.WithSystemScopeAsync(
                () => db.Tenants.IgnoreQueryFilters().Where(t => t.IsActive).Select(t => t.Id).ToListAsync(ct),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No se pudo obtener la lista de empresas para el cierre de asistencia.");
            return;
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<AppDbContext>().UseTenant(tenantId);
                var closing = scope.ServiceProvider.GetRequiredService<AttendanceClosingService>();
                var processed = await closing.CloseRecentDaysAsync(tenantId, ct);
                if (processed > 0)
                {
                    logger.LogInformation("Cierre de asistencia: {Count} días procesados en la empresa {TenantId}.", processed, tenantId);
                }

                // Sello de integridad de los días ya cerrados (encadenado con el día anterior).
                var sealedDays = await scope.ServiceProvider.GetRequiredService<Application.Compliance.IntegrityService>().SealPendingDaysAsync(tenantId, ct);
                if (sealedDays > 0)
                {
                    logger.LogInformation("Integridad: {Count} días sellados en la empresa {TenantId}.", sealedDays, tenantId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Falló el cierre de asistencia de la empresa {TenantId}.", tenantId);
            }
        }
    }
}
