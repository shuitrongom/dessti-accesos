using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Platform;
using Dessti.Accesos.Infrastructure.Persistence;
using Dessti.Accesos.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dessti.Accesos.Infrastructure.Jobs;

/// <summary>Registro de cada resumen diario enviado. La fecha es la clave: garantiza uno por día aunque haya varias instancias.</summary>
public sealed class PlatformDigestLog
{
    public DateOnly Date { get; set; }
    public DateTimeOffset SentAtUtc { get; set; }
    public int AlertCount { get; set; }
    public int Recipients { get; set; }
}

/// <summary>
/// Una vez al día, después de la hora configurada, envía a los super administradores los avisos urgentes y por
/// revisar de la plataforma (saldos, planes llenos, empresas sin actividad, sellos atrasados…). Si no hay nada que
/// revisar no se envía correo. El día se "reserva" en la base antes de enviar para no duplicar.
/// </summary>
internal sealed class PlatformDigestWorker(
    IServiceScopeFactory scopes,
    IOptions<JobsOptions> options,
    TimeProvider clock,
    ILogger<PlatformDigestWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.PlatformDigestEnabled)
        {
            logger.LogInformation("El resumen diario de la plataforma está desactivado.");
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMinutes(3), stoppingToken);
            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Falló el resumen diario de la plataforma.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal.
        }
    }

    /// <summary>Devuelve cuántos correos se enviaron (0 si no tocaba o ya se había enviado).</summary>
    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var local = LocalNow();
        if (local.Hour < Math.Clamp(options.Value.PlatformDigestHour, 0, 23))
        {
            return 0;
        }

        var date = DateOnly.FromDateTime(local.DateTime);
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        if (await db.PlatformDigests.AnyAsync(d => d.Date == date, ct))
        {
            return 0;
        }

        var platform = services.GetRequiredService<PlatformService>();
        var alerts = (await platform.ComputeAlertsAsync(ct)).Where(a => a.Severity >= AlertSeverity.Warning).ToList();
        IReadOnlyList<string> recipients = alerts.Count == 0 ? [] : await platform.SuperAdminEmailsAsync(ct);

        // Se reserva el día antes de enviar: si otra instancia ya lo tomó, la clave única lo impide.
        db.PlatformDigests.Add(new PlatformDigestLog { Date = date, SentAtUtc = clock.GetUtcNow(), AlertCount = alerts.Count, Recipients = recipients.Count });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return 0;
        }

        if (alerts.Count == 0 || recipients.Count == 0)
        {
            return 0;
        }

        var sender = services.GetRequiredService<IEmailSender>();
        var composer = services.GetRequiredService<IEmailComposer>();
        var urls = services.GetRequiredService<IAppUrlProvider>();
        var urgent = alerts.Count(a => a.Severity == AlertSeverity.Critical);
        var subject = urgent > 0
            ? $"Dess-Ti: {urgent} {(urgent == 1 ? "aviso urgente" : "avisos urgentes")} en la plataforma"
            : $"Dess-Ti: {alerts.Count} {(alerts.Count == 1 ? "aviso" : "avisos")} por revisar";
        var facts = alerts
            .Take(25)
            .Select(a => ($"{(a.Severity == AlertSeverity.Critical ? "Urgente" : "Revisar")} · {a.TenantName ?? "Plataforma"}", $"{a.Title}: {a.Detail}"))
            .ToList();
        var paragraphs = new List<string>
        {
            $"Este es el resumen de hoy: {alerts.Count} avisos por revisar, {urgent} urgentes.",
        };
        if (alerts.Count > facts.Count)
        {
            paragraphs.Add($"Se muestran los primeros {facts.Count}; el resto está en el panel.");
        }

        var sent = 0;
        foreach (var email in recipients)
        {
            var message = composer.Notice(email, string.Empty, subject, "Avisos de la plataforma", paragraphs, facts, "Abrir el panel", urls.PageUrl("/plataforma#avisos"));
            if (await sender.SendAsync(message, ct))
            {
                sent++;
            }
        }

        logger.LogInformation("Resumen diario de la plataforma: {Alerts} avisos enviados a {Sent} de {Total} super administradores.", alerts.Count, sent, recipients.Count);
        return sent;
    }

    private DateTimeOffset LocalNow()
    {
        var now = clock.GetUtcNow();
        try
        {
            return TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(options.Value.PlatformDigestTimeZone));
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            logger.LogWarning("Zona horaria {Zone} no válida para el resumen; se usa UTC.", options.Value.PlatformDigestTimeZone);
            return now;
        }
    }
}
