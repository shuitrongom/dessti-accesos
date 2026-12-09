using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Platform;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dessti.Accesos.Infrastructure.Platform;

/// <summary>
/// Anuncios vigentes para la empresa del usuario: los generales y los dirigidos a ella. Nunca expone
/// los dirigidos a otras empresas ni datos internos (quién lo creó, empresa destinataria).
/// </summary>
internal sealed class AnnouncementFeed(AppDbContext db, ICurrentUser currentUser, TimeProvider clock) : IAnnouncementFeed
{
    private const int MaxItems = 5;

    public async Task<IReadOnlyList<ActiveAnnouncementDto>> ListActiveAsync(CancellationToken ct)
    {
        var tenantId = currentUser.TenantId;
        if (tenantId == Guid.Empty)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var items = await db.Announcements.AsNoTracking()
            .Where(a => a.ArchivedAtUtc == null
                && a.StartsAtUtc <= now
                && (a.EndsAtUtc == null || a.EndsAtUtc > now)
                && (a.TenantId == null || a.TenantId == tenantId))
            .OrderByDescending(a => a.StartsAtUtc)
            .Take(MaxItems * 4)
            .Select(a => new ActiveAnnouncementDto(a.Id, a.Title, a.Message, a.Severity, a.StartsAtUtc, a.EndsAtUtc))
            .ToListAsync(ct);

        // La severidad se guarda como texto: se ordena en memoria por su valor (mantenimiento primero).
        return items.OrderByDescending(a => a.Severity).ThenByDescending(a => a.StartsAtUtc).Take(MaxItems).ToList();
    }
}
