using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Dessti.Accesos.Infrastructure.Persistence;

/// <summary>
/// Al abrir cada conexión fija dos variables de sesión de PostgreSQL:
///   app.tenant_id   — empresa activa; las políticas RLS la usan para filtrar.
///   app.bypass_rls  — 'on' solo para el super administrador y tareas de sistema, que operan entre empresas.
/// Es una segunda barrera de aislamiento, por debajo de los filtros de consulta de EF Core.
/// </summary>
internal sealed class TenantSessionInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        Apply(connection, eventData);
        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await ApplyAsync(connection, eventData, cancellationToken);
        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    private static (Guid TenantId, bool Bypass) Resolve(ConnectionEndEventData eventData)
    {
        if (eventData.Context is AppDbContext db)
        {
            return (db.CurrentTenantId, db.BypassTenantFilter);
        }

        // Contexto de diseño (migraciones): sin empresa y sin bypass.
        return (Guid.Empty, false);
    }

    private static void Apply(DbConnection connection, ConnectionEndEventData eventData)
    {
        var (tenantId, bypass) = Resolve(eventData);
        using var command = connection.CreateCommand();
        Configure(command, tenantId, bypass);
        command.ExecuteNonQuery();
    }

    private static Task ApplyAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken ct)
    {
        var (tenantId, bypass) = Resolve(eventData);
        return ApplyAsync(connection, tenantId, bypass, ct);
    }

    /// <summary>Fija las variables de sesión sobre una conexión ya abierta.</summary>
    internal static async Task ApplyAsync(DbConnection connection, Guid tenantId, bool bypass, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        Configure(command, tenantId, bypass);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void Configure(DbCommand command, Guid tenantId, bool bypass)
    {
        // set_config con parámetros: el valor nunca se concatena en el texto SQL.
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false), set_config('app.bypass_rls', @bypass, false);";
        command.Parameters.Add(new NpgsqlParameter("tenant", tenantId.ToString()));
        command.Parameters.Add(new NpgsqlParameter("bypass", bypass ? "on" : "off"));
    }
}
