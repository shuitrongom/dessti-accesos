using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Audit;

/// <summary>Bitácora de auditoría inmutable: quién hizo qué, cuándo y desde dónde.</summary>
public sealed class AuditEntry : TenantEntity
{
    private AuditEntry()
    {
        Action = string.Empty;
        EntityName = string.Empty;
    }

    public Guid? UserId { get; private set; }
    public string Action { get; private set; }
    public string EntityName { get; private set; }
    public string? EntityId { get; private set; }

    /// <summary>Detalle del cambio en formato JSON.</summary>
    public string? Details { get; private set; }

    public string? IpAddress { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }

    public static AuditEntry Create(
        Guid tenantId,
        Guid? userId,
        string action,
        string entityName,
        string? entityId,
        string? details,
        string? ipAddress,
        DateTimeOffset nowUtc) => new()
        {
            TenantId = tenantId,
            UserId = userId,
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            Details = details,
            IpAddress = ipAddress,
            OccurredAtUtc = nowUtc,
        };
}
