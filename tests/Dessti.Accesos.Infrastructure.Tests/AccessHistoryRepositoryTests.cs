using System.Data.Common;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Access;
using Dessti.Accesos.Domain.Employees;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dessti.Accesos.Infrastructure.Tests;

/// <summary>
/// Historial combinado (UNION ALL de registros e intentos) contra PostgreSQL real. Solo corre con DESSTI_IT_DB.
/// Todo ocurre en una transacción que se revierte.
/// </summary>
public class AccessHistoryRepositoryTests
{
    private static string? ConnectionString => Environment.GetEnvironmentVariable("DESSTI_IT_DB");

    private static AppDbContext Context(DbConnection connection) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new TenantSessionInterceptor())
            .Options);

    [Fact]
    public async Task Combina_registros_e_intentos_pagina_filtra_y_aisla_por_empresa()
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
        var a = Tenant.Create($"Hist A {suffix}", "America/Mexico_City", now).Value;
        var b = Tenant.Create($"Hist B {suffix}", "America/Mexico_City", now).Value;
        var ana = Employee.Create(a.Id, $"HA-{suffix}", "Ana", $"ana-{suffix}@hist.test", new DateOnly(2026, 1, 1), now).Value;
        var beto = Employee.Create(b.Id, $"HB-{suffix}", "Beto", $"beto-{suffix}@hist.test", new DateOnly(2026, 1, 1), now).Value;

        await using (var platform = Context(connection))
        {
            await platform.Database.UseTransactionAsync(tx);
            await platform.AllowCrossTenantWritesAsync(CancellationToken.None);
            platform.Tenants.AddRange(a, b);
            platform.Employees.AddRange(ana, beto);
            platform.AccessEvents.AddRange(
                AccessEvent.Create(a.Id, ana.Id, AccessKind.CheckIn, now, now, AccessSource.Web, 19.43, -99.13, true, null, "10.0.0.1", true),
                AccessEvent.Create(a.Id, ana.Id, AccessKind.MealStart, now.AddHours(4), now.AddHours(4), AccessSource.Mobile, null, null, null, null, null, true),
                AccessEvent.Create(a.Id, ana.Id, AccessKind.CheckOut, now.AddHours(9), now.AddHours(9), AccessSource.Import, selfService: false),
                AccessEvent.Create(b.Id, beto.Id, AccessKind.CheckIn, now, now, AccessSource.Web));
            var attemptOutside = AccessAttempt.Create(a.Id, ana.Id, AccessKind.CheckIn, AccessRejection.OutsideGeofence, now.AddMinutes(-5), 19.5, -99.2, 850, "10.0.0.2");
            attemptOutside.SetAccuracy(35);
            attemptOutside.RecordContext(null, new ZoneSnapshot(WorkZoneKind.Office, "Matriz", 19.43, -99.13, 100));
            platform.AccessAttempts.Add(attemptOutside);
            await platform.SaveChangesAsync();
        }

        await using var db = Context(connection);
        await db.Database.UseTransactionAsync(tx);
        var repo = new AccessEventRepository(db);
        var all = new AccessMovementFilter(now.AddDays(-1), now.AddDays(1), null, null, null);

        var page1 = await db.WithTenantScopeAsync(a.Id, () => repo.ListMovementsAsync(all, 1, 3, CancellationToken.None), CancellationToken.None);
        var page2 = await db.WithTenantScopeAsync(a.Id, () => repo.ListMovementsAsync(all, 2, 3, CancellationToken.None), CancellationToken.None);
        var counts = await db.WithTenantScopeAsync(a.Id, () => repo.CountMovementsAsync(all, CancellationToken.None), CancellationToken.None);

        // Solo la empresa A, del más reciente al más antiguo; el intento rechazado es el más antiguo.
        Assert.Equal(4, page1.Total);
        Assert.Equal([AccessKind.CheckOut, AccessKind.MealStart, AccessKind.CheckIn], page1.Items.Select(i => i.Kind));
        Assert.All(page1.Items.Concat(page2.Items), i => Assert.Equal(ana.Id, i.EmployeeId));

        var checkIn = page1.Items[2];
        Assert.False(checkIn.Rejected);
        Assert.Equal(AccessSource.Web, checkIn.Source);
        Assert.Equal("10.0.0.1", checkIn.IpAddress);
        Assert.True(checkIn.WithinGeofence);
        Assert.True(checkIn.SelfService);
        Assert.Equal(now, checkIn.OccurredAtUtc);

        var attempt = Assert.Single(page2.Items);
        Assert.True(attempt.Rejected);
        Assert.Equal(AccessRejection.OutsideGeofence, attempt.Reason);
        Assert.Equal(850, attempt.DistanceMeters);
        Assert.Null(attempt.Source);
        Assert.Equal(35, attempt.AccuracyMeters);
        Assert.Equal(new ZoneSnapshot(WorkZoneKind.Office, "Matriz", 19.43, -99.13, 100), attempt.Zone);
        Assert.Null(checkIn.Zone);

        Assert.Equal(new AccessMovementCounts(3, 1, 0, 1, 1, 1), counts);

        // Filtros compuestos sobre el UNION: solo rechazados, por tipo y por empleado.
        var rejectedOnly = await db.WithTenantScopeAsync(
            a.Id, () => repo.ListMovementsAsync(all with { Rejected = true }, 1, 10, CancellationToken.None), CancellationToken.None);
        var checkIns = await db.WithTenantScopeAsync(
            a.Id, () => repo.ListMovementsAsync(all with { Kind = AccessKind.CheckIn }, 1, 10, CancellationToken.None), CancellationToken.None);
        var nobody = await db.WithTenantScopeAsync(
            a.Id, () => repo.ListMovementsAsync(all with { EmployeeIds = new HashSet<Guid> { beto.Id } }, 1, 10, CancellationToken.None), CancellationToken.None);

        Assert.Equal(1, rejectedOnly.Total);
        Assert.Equal(2, checkIns.Total);
        Assert.Equal(0, nobody.Total);

        // Hoja por persona y día: la salida de las 00:00 UTC es 18:00 del mismo día en Ciudad de México.
        var sheet = await db.WithTenantScopeAsync(
            a.Id, () => repo.ListSheetAsync(all, "America/Mexico_City", onlyIssues: false, 1, 50, CancellationToken.None), CancellationToken.None);
        var row = Assert.Single(sheet.Items);
        Assert.Equal((ana.Id, new DateOnly(2026, 11, 2)), (row.EmployeeId, row.LocalDate));
        Assert.Equal((now, now.AddHours(4), now.AddHours(9)), (row.CheckInUtc, row.MealStartUtc, row.CheckOutUtc));
        Assert.Null(row.MealEndUtc);
        Assert.Equal((3, 1, 0), (row.Accepted, row.Rejected, row.OutsideGeofence));
        Assert.Equal(("Ana", $"HA-{suffix}"), (row.FullName, row.EmployeeNumber));

        var issues = await db.WithTenantScopeAsync(
            a.Id, () => repo.ListSheetAsync(all, "America/Mexico_City", onlyIssues: true, 1, 50, CancellationToken.None), CancellationToken.None);
        Assert.Equal(1, issues.Total);

        // Búsqueda en el servidor: encuentra por número y no ve empleados de otra empresa.
        var employeesRepo = new EmployeeRepository(db);
        var byNumber = await db.WithTenantScopeAsync(a.Id, () => employeesRepo.SearchIdsAsync($"ha-{suffix}", 10, CancellationToken.None), CancellationToken.None);
        var otherTenant = await db.WithTenantScopeAsync(a.Id, () => employeesRepo.SearchIdsAsync($"hb-{suffix}", 10, CancellationToken.None), CancellationToken.None);
        var wildcard = await db.WithTenantScopeAsync(a.Id, () => employeesRepo.SearchIdsAsync("%", 10, CancellationToken.None), CancellationToken.None);
        Assert.Equal([ana.Id], byNumber);
        Assert.Empty(otherTenant);
        Assert.DoesNotContain(beto.Id, wildcard);

        await tx.RollbackAsync();
    }
}
