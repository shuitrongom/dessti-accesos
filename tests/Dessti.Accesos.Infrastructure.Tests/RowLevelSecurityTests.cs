using System.Data.Common;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dessti.Accesos.Infrastructure.Tests;

/// <summary>
/// Pruebas de integración contra PostgreSQL real. Solo corren si existe la variable DESSTI_IT_DB
/// (ver scripts/test-integration.ps1). Todo ocurre en una transacción que se revierte: no deja datos.
/// </summary>
public class RowLevelSecurityTests
{
    private static string? ConnectionString => Environment.GetEnvironmentVariable("DESSTI_IT_DB");

    private static AppDbContext Context(DbConnection connection) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new TenantSessionInterceptor())
            .Options);

    private static async Task MigrateAsync(string connectionString)
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new TenantSessionInterceptor())
            .Options);
        await db.Database.MigrateAsync();
    }

    [Fact]
    public async Task El_rol_de_la_aplicacion_no_puede_saltarse_la_rls()
    {
        if (ConnectionString is not { Length: > 0 } cs)
        {
            return;
        }

        await using var connection = new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user", connection);
        var canBypass = (bool)(await command.ExecuteScalarAsync())!;

        Assert.False(canBypass, "El rol de la aplicación es superusuario o tiene BYPASSRLS: la RLS no lo protegería.");
    }

    [Fact]
    public async Task Todas_las_tablas_de_empresa_tienen_rls_forzada()
    {
        if (ConnectionString is not { Length: > 0 } cs)
        {
            Assert.Null(Environment.GetEnvironmentVariable("DESSTI_IT_REQUIRED"));
            return;
        }

        await MigrateAsync(cs);
        await using var connection = new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT count(*) FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = current_schema() AND c.relrowsecurity AND c.relforcerowsecurity
              AND EXISTS (SELECT 1 FROM pg_policies p WHERE p.tablename = c.relname AND p.policyname = 'tenant_isolation')
            """,
            connection);
        var protectedTables = Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);

        // Evidencia para el script de integración: confirma que la prueba corrió contra la base real.
        if (Environment.GetEnvironmentVariable("DESSTI_IT_EVIDENCE") is { Length: > 0 } evidence)
        {
            await File.WriteAllTextAsync(evidence, $"tablas_con_rls_forzada={protectedTables}");
        }

        // 8 de TenantRowLevelSecurity + tenant_logos + employee_devices + access_attempts
        // + incidences, shift_assignments, kiosks, integrity_seals y reminder_logs + employee_photos + push_devices + shift_rules + face_enrollments + access_selfies.
        Assert.Equal(21, protectedTables);
    }

    [Fact]
    public async Task La_base_aisla_empresas_aunque_la_consulta_ignore_los_filtros_de_EF()
    {
        if (ConnectionString is not { Length: > 0 } cs)
        {
            return;
        }

        await MigrateAsync(cs);

        await using var connection = new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var a = Tenant.Create($"RLS A {suffix}", "America/Mexico_City", now).Value;
        var b = Tenant.Create($"RLS B {suffix}", "America/Mexico_City", now).Value;

        // Alta de dos empresas con un empleado cada una, en alcance de plataforma.
        await using (var platform = Context(connection))
        {
            await platform.Database.UseTransactionAsync(tx);
            await platform.AllowCrossTenantWritesAsync(CancellationToken.None);
            platform.Tenants.AddRange(a, b);
            platform.Employees.Add(Employee.Create(a.Id, $"RLS-A-{suffix}", "Empleado A", $"a-{suffix}@rls.test", today, now).Value);
            platform.Employees.Add(Employee.Create(b.Id, $"RLS-B-{suffix}", "Empleado B", $"b-{suffix}@rls.test", today, now).Value);
            await platform.SaveChangesAsync();
        }

        await using var db = Context(connection);
        await db.Database.UseTransactionAsync(tx);
        var marker = $"-{suffix}";

        // Empresa A: aunque se ignoren los filtros de EF, la base solo devuelve sus filas.
        var visible = await db.WithTenantScopeAsync(
            a.Id,
            () => db.Employees.IgnoreQueryFilters().Where(e => e.EmployeeNumber.EndsWith(marker)).Select(e => e.TenantId).ToListAsync(),
            CancellationToken.None);
        Assert.Equal([a.Id], visible);

        var tenantsSeen = await db.WithTenantScopeAsync(
            a.Id,
            () => db.Tenants.IgnoreQueryFilters().CountAsync(t => t.Id == a.Id || t.Id == b.Id),
            CancellationToken.None);
        Assert.Equal(1, tenantsSeen);

        // Una escritura dirigida a otra empresa no afecta ninguna fila.
        var touched = await db.WithTenantScopeAsync(
            a.Id,
            () => db.Database.ExecuteSqlAsync($"UPDATE employees SET full_name = 'alterado' WHERE tenant_id = {b.Id}"),
            CancellationToken.None);
        Assert.Equal(0, touched);

        // Insertar en otra empresa lo rechaza la política (WITH CHECK). El error aborta la transacción,
        // por eso se aísla en un punto de guardado.
        await tx.SaveAsync("antes_de_insertar");
        var insert = await Assert.ThrowsAsync<PostgresException>(() => db.WithTenantScopeAsync(
            a.Id,
            () => db.Database.ExecuteSqlAsync(
                $"INSERT INTO holidays (id, tenant_id, date, name, is_active) VALUES ({Guid.NewGuid()}, {b.Id}, {today}, 'Intruso', true)"),
            CancellationToken.None));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, insert.SqlState);
        await tx.RollbackAsync("antes_de_insertar");

        // Sin empresa ni alcance de sistema no se ve nada.
        var anonymous = await db.WithTenantScopeAsync(
            Guid.Empty,
            () => db.Employees.IgnoreQueryFilters().CountAsync(e => e.EmployeeNumber.EndsWith(marker)),
            CancellationToken.None);
        Assert.Equal(0, anonymous);

        // El alcance de sistema ve ambas empresas, y al terminar se restaura el aislamiento.
        var system = await db.WithSystemScopeAsync(
            () => db.Employees.IgnoreQueryFilters().CountAsync(e => e.EmployeeNumber.EndsWith(marker)),
            CancellationToken.None);
        Assert.Equal(2, system);

        var afterSystem = await db.WithTenantScopeAsync(
            b.Id,
            () => db.Employees.IgnoreQueryFilters().Where(e => e.EmployeeNumber.EndsWith(marker)).Select(e => e.TenantId).ToListAsync(),
            CancellationToken.None);
        Assert.Equal([b.Id], afterSystem);

        await tx.RollbackAsync();
    }
}
