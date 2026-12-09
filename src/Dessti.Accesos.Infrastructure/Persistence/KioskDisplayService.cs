using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Access;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Dessti.Accesos.Infrastructure.Persistence;

/// <summary>
/// La tableta del kiosco no tiene usuario: se autentica con su token "{empresa}.{kiosco}.{secreto}". La consulta se
/// acota a la empresa del token (mínimo privilegio, igual que el inicio de sesión) y el token se compara por hash.
/// </summary>
internal sealed class KioskDisplayService(AppDbContext db, IAppUrlProvider urls, TimeProvider clock) : IKioskDisplayService
{
    private static readonly Error Invalid = Error.Unauthorized("kiosk.token_invalid", "Este kiosco no está vinculado o su enlace fue reemplazado. Pide al administrador un enlace nuevo.");

    public async Task<Result<KioskDisplayDto>> DisplayAsync(string deviceToken, CancellationToken ct)
    {
        var parts = deviceToken.Split('.');
        if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "N", out var tenantId) || !Guid.TryParseExact(parts[1], "N", out var kioskId))
        {
            return Invalid;
        }

        return await db.WithTenantScopeAsync(tenantId, async () =>
        {
            var kiosk = await db.Kiosks.FirstOrDefaultAsync(k => k.Id == kioskId, ct);
            if (kiosk is null || !kiosk.MatchesDeviceToken(deviceToken))
            {
                return Result<KioskDisplayDto>.Failure(Invalid);
            }

            if (!kiosk.IsActive)
            {
                return Result<KioskDisplayDto>.Failure(Error.Forbidden("kiosk.inactive", "Este kiosco está desactivado."));
            }

            var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            if (tenant is not { IsActive: true })
            {
                return Result<KioskDisplayDto>.Failure(Error.Forbidden("kiosk.inactive", "La empresa no está activa."));
            }

            var now = clock.GetUtcNow();
            var site = kiosk.WorkSiteId is { } siteId ? await db.WorkSites.FirstOrDefaultAsync(s => s.Id == siteId, ct) : null;

            // Confirmaciones de los últimos dos minutos, solo con el nombre de pila (privacidad en una pantalla pública).
            var recent = await db.AccessEvents.AsNoTracking()
                .Where(e => e.KioskId == kiosk.Id && e.RecordedAtUtc >= now.AddMinutes(-2))
                .OrderByDescending(e => e.RecordedAtUtc)
                .Take(6)
                .Join(db.Employees.AsNoTracking(), e => e.EmployeeId, p => p.Id, (e, p) => new { p.FullName, e.Kind, e.OccurredAtUtc })
                .ToListAsync(ct);

            // Se registra la última conexión como mucho una vez por minuto.
            if (kiosk.LastSeenUtc is null || now - kiosk.LastSeenUtc > TimeSpan.FromMinutes(1))
            {
                kiosk.Touch(now);
                await db.SaveChangesAsync(ct);
            }

            var slot = Kiosk.SlotOf(now);
            var code = kiosk.CodeFor(slot);
            return Result<KioskDisplayDto>.Success(new KioskDisplayDto(
                kiosk.Name,
                site?.Name,
                tenant.Name,
                tenant.PrimaryColor,
                tenant.AccentColor,
                urls.PageUrl($"/checar?k={Uri.EscapeDataString(code)}"),
                DateTimeOffset.FromUnixTimeSeconds((slot + 1) * Kiosk.SlotSeconds),
                Kiosk.SlotSeconds,
                recent.Select(r => new KioskRecentDto(r.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0], r.Kind, r.OccurredAtUtc)).ToList()));
        }, ct);
    }
}
