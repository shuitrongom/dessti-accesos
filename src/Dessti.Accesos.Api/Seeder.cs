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
        foreach (var role in new[] { Roles.SuperAdmin, Roles.GroupAdmin, Roles.Admin, Roles.Supervisor, Roles.Employee })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }
        }

        var auth = services.GetRequiredService<IAuthService>();
        await SeedSuperAdminAsync(config, services, auth, logger);
        await SeedDemoTenantAsync(config, db, services, auth, logger);
        if (app.Environment.IsDevelopment())
        {
            await SeedDemoGroupAsync(config, db, services, auth, logger);
        }
    }

    /// <summary>
    /// Grupo de demostración (solo en desarrollo): un grupo que paga 2,000 al mes por empresa, con límite de 200, su
    /// administrador y tres empresas aisladas con colores, razón social, una sede y empleados propios. Se crea una vez.
    /// </summary>
    private static async Task SeedDemoGroupAsync(IConfiguration config, AppDbContext db, IServiceProvider services, IAuthService auth, ILogger logger)
    {
        var email = config["Seed:GroupAdminEmail"];
        var password = config["Seed:GroupAdminPassword"] ?? config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        if (await db.WithSystemScopeAsync(() => db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.IsGroup), CancellationToken.None))
        {
            return;
        }

        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var group = Tenant.Create("Grupo Demo", "America/Mexico_City", now, BillingCycle.Monthly, 2000m, DateOnly.FromDateTime(now.UtcDateTime)).Value;
        group.MarkAsGroup();
        group.SetMaxCompanies(200);
        group.SetFiscalData("Grupo Demo Holding, S.A. de C.V.", "GDH010101AB1");

        var companies = new[]
        {
            (Name: "Transportes Demo", Legal: "Transportes Demo, S.A. de C.V.", Rfc: "TDE010101AB1", Primary: "#0F766E", Accent: "#5EEAD4", Site: "Patio Toluca", Lat: 19.2826, Lng: -99.6557),
            (Name: "Construcciones Demo", Legal: "Construcciones Demo, S.A. de C.V.", Rfc: "CDE010101AB1", Primary: "#9A3412", Accent: "#FDBA74", Site: "Obra Metepec", Lat: 19.2511, Lng: -99.6047),
            (Name: "Servicios Demo", Legal: "Servicios Demo, S.C.", Rfc: "SDE010101AB1", Primary: "#6D28D9", Accent: "#C4B5FD", Site: "Oficina CDMX", Lat: 19.4326, Lng: -99.1332),
        };

        await db.AllowCrossTenantWritesAsync(CancellationToken.None);
        db.Tenants.Add(group);
        db.BillingChanges.Add(group.RecordInitialBilling(null, now));
        var created = new List<Tenant>();
        foreach (var c in companies)
        {
            var company = Tenant.CreateCompany(group, c.Name, "America/Mexico_City", c.Legal, c.Rfc, now).Value;
            company.UpdateBranding(c.Primary, c.Accent);
            db.Tenants.Add(company);
            created.Add(company);
        }

        await db.SaveChangesAsync();

        for (var i = 0; i < created.Count; i++)
        {
            var company = created[i];
            var info = companies[i];
            var site = Domain.Employees.WorkSite.Create(company.Id, info.Site, info.Lat, info.Lng, 150);
            if (site.IsSuccess)
            {
                db.WorkSites.Add(site.Value);
            }

            for (var n = 1; n <= 4; n++)
            {
                var employee = Domain.Employees.Employee.Create(
                    company.Id,
                    $"E{n:000}",
                    $"Empleado {n} de {info.Name}",
                    $"empleado{n}.{info.Rfc[..3].ToLowerInvariant()}@demo.local",
                    DateOnly.FromDateTime(now.UtcDateTime).AddMonths(-n),
                    now,
                    "Operación",
                    "Operador");
                if (employee.IsSuccess)
                {
                    db.Employees.Add(employee.Value);
                }
            }
        }

        await db.SaveChangesAsync();

        var admin = await auth.CreateUserAsync(new NewUser(group.Id, email, password, Roles.Admin, null), CancellationToken.None);
        if (admin.Error is { } adminError)
        {
            logger.LogError("No se pudo crear el administrador del grupo demo: {Error}", adminError.Message);
            return;
        }

        var users = services.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByIdAsync(admin.Value.ToString()) is { } user)
        {
            await users.AddToRoleAsync(user, Roles.GroupAdmin);
        }

        // Administrador propio de la primera empresa: solo ve esa empresa.
        var companyAdmin = config["Seed:GroupCompanyAdminEmail"];
        if (!string.IsNullOrWhiteSpace(companyAdmin))
        {
            await auth.CreateUserAsync(new NewUser(created[0].Id, companyAdmin, password, Roles.Admin, null), CancellationToken.None);
        }

        logger.LogInformation("Grupo demo creado: administrador {Email}, {Count} empresas.", email, created.Count);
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
