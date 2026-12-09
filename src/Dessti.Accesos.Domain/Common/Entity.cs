namespace Dessti.Accesos.Domain.Common;

/// <summary>Entidad base. Usa GUID v7 (ordenable por tiempo) para mejor rendimiento de índices.</summary>
public abstract class Entity
{
    protected Entity() => Id = Guid.CreateVersion7();

    public Guid Id { get; protected set; }
}

/// <summary>Entidad que pertenece a una empresa (tenant). El aislamiento de datos se aplica por TenantId.</summary>
public abstract class TenantEntity : Entity
{
    public Guid TenantId { get; protected set; }
}
