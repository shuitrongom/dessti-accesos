using System.Data.Common;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Audit;
using Dessti.Accesos.Domain.Compliance;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Application.Platform;
using Dessti.Accesos.Domain.Platform;
using Dessti.Accesos.Infrastructure.Persistence;
using Dessti.Accesos.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Dessti.Accesos.Infrastructure.Tests;

/// <summary>
/// Actividad, bitácora y salud de la plataforma contra PostgreSQL real. Solo corre con DESSTI_IT_DB.
/// Todo ocurre en una transacción que se revierte.
/// </summary>
public class PlatformInsightsTests
{
    private static string? ConnectionString => Environment.GetEnvironmentVariable("DESSTI_IT_DB");

    private static AppDbContext Context(DbConnection connection) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new TenantSessionInterceptor())
            .Options);

    private sealed class User(string role, Guid? tenantId = null) : ICurrentUser
    {
        public Guid? UserId { get; } = Guid.CreateVersion7();
        public Guid TenantId => tenantId ?? Guid.Empty;
        public Guid? EmployeeId => null;
        public string? IpAddress => "127.0.0.1";
        public string? UserAgent => "pruebas";
        public bool IsInRole(string name) => name == role;
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Host : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Dessti.Accesos.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    // El servicio de autenticación solo se usa al dar de alta empresas; estas consultas no lo tocan.
    private static PlatformService Service(AppDbContext db, string role, DateTimeOffset now) =>
        new(db, null!, null!, new User(role), Options.Create(new PlatformOptions()), new Host(), new Clock(now));

    [Fact]
    public async Task Actividad_bitacora_y_salud_agregan_por_empresa_y_exigen_super_administrador()
    {
        if (ConnectionString is not { Length: > 0 } cs)
        {
            return;
        }

        await using (var migrate = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                         .UseNpgsql(cs).UseSnakeCaseNamingConvention().AddInterceptors(new TenantSessionInterceptor()).Options))
        {
            await migrate.Database.MigrateAsync();
        }

        await using var connection = new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();

        var now = new DateTimeOffset(2026, 11, 2, 15, 0, 0, TimeSpan.Zero);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var a = Tenant.Create($"Insights A {suffix}", "America/Mexico_City", now.AddDays(-30)).Value;
        var b = Tenant.Create($"Insights B {suffix}", "America/Mexico_City", now.AddDays(-30)).Value;
        var ana = Employee.Create(a.Id, $"IA-{suffix}", "Ana", $"ana-{suffix}@insights.test", new DateOnly(2026, 1, 1), now).Value;
        var beto = Employee.Create(b.Id, $"IB-{suffix}", "Beto", $"beto-{suffix}@insights.test", new DateOnly(2026, 1, 1), now).Value;
        // Fecha lejana: la entrada queda primero aunque la base local tenga más bitácora.
        var auditAt = new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);

        await using (var platform = Context(connection))
        {
            await platform.Database.UseTransactionAsync(tx);
            await platform.AllowCrossTenantWritesAsync(CancellationToken.None);
            platform.Tenants.AddRange(a, b);
            platform.Employees.AddRange(ana, beto);
            platform.AccessEvents.AddRange(
                AccessEvent.Create(a.Id, ana.Id, AccessKind.CheckIn, now.AddHours(-2), now.AddHours(-2), AccessSource.Web),
                AccessEvent.Create(a.Id, ana.Id, AccessKind.MealStart, now.AddHours(-1), now.AddHours(-1), AccessSource.Web),
                AccessEvent.Create(b.Id, beto.Id, AccessKind.CheckIn, now.AddDays(-3), now.AddDays(-3), AccessSource.Web),
                // Hace 10 días: cuenta para "última actividad" pero no para las ventanas de 24 h ni 7 días.
                AccessEvent.Create(b.Id, beto.Id, AccessKind.CheckOut, now.AddDays(-10), now.AddDays(-10), AccessSource.Web));
            platform.IntegritySeals.Add(IntegritySeal.Create(a.Id, new DateOnly(2026, 11, 1), ["huella"], IntegritySeal.Genesis, now));
            platform.AuditEntries.Add(AuditEntry.Create(a.Id, null, "Created", "Tenant", a.Id.ToString(), "Alta de prueba", "10.0.0.9", auditAt));
            await platform.SaveChangesAsync();
        }

        await using var db = Context(connection);
        await db.Database.UseTransactionAsync(tx);

        // Sin el rol de super administrador no se ve nada.
        var denied = await Service(db, Roles.Admin, now).ActivityAsync(CancellationToken.None);
        Assert.True(denied.IsFailure);

        var service = Service(db, Roles.SuperAdmin, now);

        var activity = await service.ActivityAsync(CancellationToken.None);
        Assert.True(activity.IsSuccess);
        var rowA = Assert.Single(activity.Value.Tenants, t => t.TenantId == a.Id);
        var rowB = Assert.Single(activity.Value.Tenants, t => t.TenantId == b.Id);
        Assert.Equal((2, 2, 1), (rowA.Events24Hours, rowA.Events7Days, rowA.ActiveEmployees));
        Assert.Equal(now.AddHours(-1), rowA.LastEventUtc);
        Assert.Equal(new DateOnly(2026, 11, 1), rowA.LastSealDate);
        Assert.Equal((0, 1), (rowB.Events24Hours, rowB.Events7Days));
        Assert.Equal(now.AddDays(-3), rowB.LastEventUtc);
        Assert.Null(rowB.LastSealDate);
        Assert.Equal(14, activity.Value.Daily.Count);
        Assert.Equal(new DateOnly(2026, 11, 2), activity.Value.Daily[^1].Date);
        Assert.True(activity.Value.Daily[^1].Events >= 2);

        var audit = await service.AuditAsync(50, CancellationToken.None);
        Assert.True(audit.IsSuccess);
        var entry = Assert.Single(audit.Value, e => e.TenantId == a.Id);
        Assert.Equal(("Created", a.Name, "10.0.0.9"), (entry.Action, entry.TenantName, entry.IpAddress));

        var health = await service.HealthAsync(CancellationToken.None);
        Assert.True(health.IsSuccess);
        Assert.True(health.Value.DatabaseOnline);
        Assert.Equal(0, health.Value.PendingMigrations);
        Assert.True(health.Value.AppliedMigrations > 0);
        Assert.True(health.Value.TablesWithForcedRls >= 16);
        Assert.StartsWith("PostgreSQL", health.Value.DatabaseVersion);
        Assert.Equal("Testing", health.Value.Environment);

        await tx.RollbackAsync();
    }

    [Fact]
    public async Task Pagos_plan_anuncios_y_avisos_de_la_plataforma()
    {
        if (ConnectionString is not { Length: > 0 } cs)
        {
            return;
        }

        await using (var migrate = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                         .UseNpgsql(cs).UseSnakeCaseNamingConvention().AddInterceptors(new TenantSessionInterceptor()).Options))
        {
            await migrate.Database.MigrateAsync();
        }

        await using var connection = new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();

        var now = new DateTimeOffset(2026, 11, 9, 15, 0, 0, TimeSpan.Zero);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        // Mensual de 1 000 desde el 1 de septiembre: sep, oct y nov = 3 000 por cobrar al 9 de noviembre.
        var a = Tenant.Create($"Cobro A {suffix}", "America/Mexico_City", new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
            BillingCycle.Monthly, 1000, new DateOnly(2026, 9, 1)).Value;
        var b = Tenant.Create($"Cobro B {suffix}", "America/Mexico_City", new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero)).Value;
        var people = Enumerable.Range(1, 9)
            .Select(i => Employee.Create(a.Id, $"P{i}-{suffix}", $"Persona {i}", $"p{i}-{suffix}@cobro.test", new DateOnly(2026, 9, 1), now).Value)
            .ToList();

        await using (var platform = Context(connection))
        {
            await platform.Database.UseTransactionAsync(tx);
            await platform.AllowCrossTenantWritesAsync(CancellationToken.None);
            platform.Tenants.AddRange(a, b);
            platform.BillingChanges.Add(a.RecordInitialBilling(null, now));
            platform.Employees.AddRange(people);
            await platform.SaveChangesAsync();
        }

        await using var db = Context(connection);
        await db.Database.UseTransactionAsync(tx);
        var service = Service(db, Roles.SuperAdmin, now);

        var empty = await service.StatementAsync(a.Id, CancellationToken.None);
        Assert.Equal((3000m, 0m, 3000m), (empty.Value.Expected, empty.Value.Paid, empty.Value.Balance));
        Assert.Equal(3, empty.Value.Charges.Count);

        var paid = await service.RecordPaymentAsync(a.Id, new RecordPaymentCommand(2000, new DateOnly(2026, 11, 2), PaymentMethod.Transfer, "SPEI 77", null), CancellationToken.None);
        Assert.Equal(1000m, paid.Value.Balance);
        var wrong = await service.RecordPaymentAsync(a.Id, new RecordPaymentCommand(500, new DateOnly(2026, 11, 3), PaymentMethod.Cash, null, null), CancellationToken.None);
        Assert.Equal(500m, wrong.Value.Balance);

        var wrongId = wrong.Value.Payments.First(p => p.Amount == 500).Id;
        var voided = await service.VoidPaymentAsync(wrongId, new VoidPaymentCommand("Capturado por error"), CancellationToken.None);
        Assert.Equal(1000m, voided.Value.Balance);
        Assert.True(voided.Value.Payments.Single(p => p.Id == wrongId).IsVoided);
        Assert.True((await service.VoidPaymentAsync(wrongId, new VoidPaymentCommand("otra vez"), CancellationToken.None)).IsFailure);

        // La base protege el registro contable aunque alguien lo intente por fuera de la aplicación.
        await tx.SaveAsync("antes_de_borrar");
        await using (var delete = new NpgsqlCommand("DELETE FROM tenant_payments WHERE id = @id", connection, tx))
        {
            delete.Parameters.AddWithValue("id", wrongId);
            await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());
        }

        await tx.RollbackAsync("antes_de_borrar");

        var rows = await service.ListTenantsAsync(CancellationToken.None);
        Assert.Equal(1000m, rows.Value.Single(r => r.Id == a.Id).Balance);

        // Plan de 10 empleados con 9 activos: aviso de "cerca del límite".
        var plan = await service.SetPlanAsync(a.Id, new SetPlanCommand(10), CancellationToken.None);
        Assert.Equal(10, plan.Value.EmployeeLimit);
        Assert.True((await service.SetPlanAsync(a.Id, new SetPlanCommand(0), CancellationToken.None)).IsFailure);

        var alerts = await service.AlertsAsync(CancellationToken.None);
        var mine = alerts.Value.Where(x => x.TenantId == a.Id).Select(x => x.Kind).ToHashSet();
        Assert.Contains("balance_due", mine);
        Assert.Contains("plan_near", mine);
        Assert.Contains("no_activity", mine);
        Assert.DoesNotContain(alerts.Value, x => x.TenantId == b.Id && x.Kind == "balance_due");

        var audit = await service.AuditAsync(200, CancellationToken.None);
        Assert.Contains(audit.Value, e => e.TenantId == a.Id && e.Action == "PaymentRecorded");
        Assert.Contains(audit.Value, e => e.TenantId == a.Id && e.Action == "PaymentVoided");
        Assert.Contains(audit.Value, e => e.TenantId == a.Id && e.Action == "PlanChanged");

        // Anuncios: uno general, uno solo para B y uno archivado.
        var general = await service.CreateAnnouncementAsync(
            new CreateAnnouncementCommand($"General {suffix}", "Mantenimiento el sábado.", AnnouncementSeverity.Maintenance, null, null, now.AddDays(2)), CancellationToken.None);
        var onlyB = await service.CreateAnnouncementAsync(
            new CreateAnnouncementCommand($"Solo B {suffix}", "Hola B.", AnnouncementSeverity.Info, b.Id, null, null), CancellationToken.None);
        var archived = await service.CreateAnnouncementAsync(
            new CreateAnnouncementCommand($"Viejo {suffix}", "Ya no.", AnnouncementSeverity.Warning, null, null, null), CancellationToken.None);
        Assert.True((await service.ArchiveAnnouncementAsync(archived.Value.Id, CancellationToken.None)).IsSuccess);

        var feedA = await new AnnouncementFeed(db, new User(Roles.Admin, a.Id), new Clock(now.AddMinutes(1))).ListActiveAsync(CancellationToken.None);
        var feedB = await new AnnouncementFeed(db, new User(Roles.Employee, b.Id), new Clock(now.AddMinutes(1))).ListActiveAsync(CancellationToken.None);
        Assert.Contains(feedA, x => x.Id == general.Value.Id);
        Assert.DoesNotContain(feedA, x => x.Id == onlyB.Value.Id || x.Id == archived.Value.Id);
        Assert.Contains(feedB, x => x.Id == onlyB.Value.Id);

        await tx.RollbackAsync();
    }
}
