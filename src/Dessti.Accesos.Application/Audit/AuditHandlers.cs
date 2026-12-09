using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Application.Audit;

/// <summary>Bitácora de cambios de la empresa (empleados, sedes, políticas, festivos, incidencias, turnos, kioscos…).</summary>
public sealed class AuditHandlers(IAuditRepository audit)
{
    public const int MaxPageSize = 100;

    public async Task<Result<PagedResult<AuditEntryRow>>> ListAsync(string? entity, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int page, int pageSize, CancellationToken ct)
    {
        if (fromUtc is { } from && toUtc is { } to && to < from)
        {
            return new Error("audit.invalid_range", "La fecha final no puede ser anterior a la inicial.");
        }

        if (entity is { Length: > 60 })
        {
            return new Error("audit.invalid_entity", "El filtro de entidad no es válido.");
        }

        return await audit.ListAsync(entity, fromUtc, toUtc, Math.Max(1, page), Math.Clamp(pageSize, 1, MaxPageSize), ct);
    }
}
