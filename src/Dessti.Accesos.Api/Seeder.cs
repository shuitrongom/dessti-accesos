using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Identity;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Dessti.Accesos.Api;

/// <summary>
/// Preparación inicial controlada por configuración. Nunca crea datos ni migra la base
/// a menos que se pida de forma explícita (Database:MigrateOnStartup, Seed:Enabled).
/// </summary>
internal static class Seeder
{
    public static async Task RunAsync(WebApplication app)
    {
        var config = app.Configuration;
        var migrate = config.GetValue<bool>("Database:MigrateOnStartup");
        var seed = config.GetValue<bool>("Seed:Enabled");
        if (!migrate && !seed)
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Seeder");

        if (migrate)
        {
            await db.Database.MigrateAsync();
            logger.LogInformation("Migraciones aplicadas.");
        }

        if (!seed)
        {
            return;
        }

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in new[] { Roles.SuperAdmin, Roles.Admin, Roles.Supervisor, Roles.Employee })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }
        }

        var auth = services.GetRequiredService<IAuthService>();
        await SeedSuperAdminAsync(config, services, auth, logger);
        await SeedDemoTenantAsync(config, db, services, auth, logger);
    }

    private static async Task SeedSuperAdminAsync(IConfiguration config, IServiceProvider services, IAuthService auth, ILogger logger)
    {
        var email = config["Seed:SuperAdminEmail"];
        var password = config["Seed:SuperAdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Faltan Seed:SuperAdminEmail o Seed:SuperAdminPassword. No se creó el super administrador.");
            return;
        }

        var users = services.GetRequiredService<UserManager<AppUser>>();
        if ((await users.GetUsersInRoleAsync(Roles.SuperAdmin)).Count > 0)
        {
            return;
        }

        var created = await auth.CreateUserAsync(new NewUser(null, email, password, Roles.SuperAdmin, null), CancellationToken.None);
        if (created.Error is { } error)
        {
            logger.LogError("No se pudo crear el super administrador: {Error}", error.Message);
            return;
        }

        logger.LogInformation("Super administrador creado ({Email}).", email);
    }

    /// <summary>Empresa de demostración para desarrollo. Solo se crea si no existe ninguna empresa.</summary>
    private static async Task SeedDemoTenantAsync(IConfiguration config, AppDbContext db, IServiceProvider services, IAuthService auth, ILogger logger)
    {
        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        if (await db.WithSystemScopeAsync(() => db.Tenants.IgnoreQueryFilters().AnyAsync(), CancellationToken.None))
        {
            return;
        }

        var clock = services.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow();
        var tenant = Tenant.Create(
            config["Seed:TenantName"] ?? "Empresa Demo",
            config["Seed:TimeZoneId"] ?? "America/Mexico_City",
            now,
            BillingCycle.Monthly,
            0m);
        if (tenant.Error is { } tenantError)
        {
            logger.LogError("No se pudo crear la empresa demo: {Error}", tenantError.Message);
            return;
        }

        db.UseTenant(tenant.Value.Id);
        db.Tenants.Add(tenant.Value);
        db.BillingChanges.Add(tenant.Value.RecordInitialBilling(null, now));
        await db.SaveChangesAsync();

        var admin = await auth.CreateUserAsync(new NewUser(tenant.Value.Id, email, password, Roles.Admin, null), CancellationToken.None);
        if (admin.Error is { } adminError)
        {
            logger.LogError("No se pudo crear el administrador de la empresa demo: {Error}", adminError.Message);
            return;
        }

        logger.LogInformation("Empresa demo y administrador creados ({Email}).", email);
    }
}
