using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Tenants;
using Dessti.Accesos.Infrastructure.Identity;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dessti.Accesos.Infrastructure.Tests;

/// <summary>
/// Grupo de empresas contra PostgreSQL real (solo con DESSTI_IT_DB): el administrador del grupo entra a una empresa de
/// su grupo, no puede entrar a una ajena, y la suspensión o la suscripción vencida del grupo bloquean a sus empresas.
/// </summary>
public class TenantGroupFlowTests
{
    private static string? ConnectionString => Environment.GetEnvironmentVariable("DESSTI_IT_DB");

    [Fact]
    public async Task El_admin_de_grupo_solo_entra_a_sus_empresas_y_el_grupo_bloquea_a_sus_empresas()
    {
        if (ConnectionString is not { Length: > 0 } cs)
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = cs,
                ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
                ["ASPNETCORE_ENVIRONMENT"] = "Development",
                ["Jobs:AttendanceClosingEnabled"] = "false",
                ["Jobs:RemindersEnabled"] = "false",
            })
            .Build();

        var services = new ServiceCollection().AddLogging();
        services.AddInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (!await roles.RoleExistsAsync(Roles.GroupAdmin) || !await roles.RoleExistsAsync(Roles.Admin))
        {
            return; // Base sin semilla de roles: no aplica.
        }

        var now = DateTimeOffset.UtcNow;
        var group = Tenant.Create($"Grupo {Guid.NewGuid():N}", "America/Mexico_City", now).Value;
        group.MarkAsGroup();
        var company = Tenant.CreateCompany(group, "Empresa A", "America/Mexico_City", null, null, now).Value;
        var other = Tenant.Create($"Ajena {Guid.NewGuid():N}", "America/Mexico_City", now).Value;

        await db.AllowCrossTenantWritesAsync(CancellationToken.None);
        db.Tenants.AddRange(group, company, other);
        await db.SaveChangesAsync();

        var email = $"grupo-{Guid.NewGuid():N}@prueba.test";
        const string password = "Prueba-Segura-2026!";
        var userId = (await auth.CreateUserAsync(new NewUser(group.Id, email, password, Roles.Admin, null), CancellationToken.None)).Value;
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        await users.AddToRoleAsync(user, Roles.GroupAdmin);

        try
        {
            // Entra a una empresa de su grupo: el token queda acotado a esa empresa y conserva el grupo.
            var inside = await auth.SwitchCompanyAsync(userId, company.Id, null, CancellationToken.None);
            Assert.True(inside.IsSuccess, inside.Error?.Message);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(inside.Value.AccessToken);
            Assert.Equal(company.Id.ToString(), jwt.Claims.First(c => c.Type == AppClaims.TenantId).Value);
            Assert.Equal(group.Id.ToString(), jwt.Claims.First(c => c.Type == AppClaims.GroupId).Value);

            // Una empresa ajena al grupo, no.
            Assert.Equal("group.company_not_found", (await auth.SwitchCompanyAsync(userId, other.Id, null, CancellationToken.None)).Error!.Code);

            // El refresco mantiene la empresa elegida.
            var refreshed = await auth.RefreshAsync(inside.Value.RefreshToken, null, CancellationToken.None);
            Assert.True(refreshed.IsSuccess);
            Assert.Equal(company.Id.ToString(), new JwtSecurityTokenHandler().ReadJwtToken(refreshed.Value.AccessToken).Claims.First(c => c.Type == AppClaims.TenantId).Value);

            // Suscripción del grupo vencida (pasada la tolerancia): nadie del grupo entra.
            var stored = await db.Tenants.IgnoreQueryFilters().FirstAsync(t => t.Id == group.Id);
            stored.SetSubscription(DateOnly.FromDateTime(now.UtcDateTime).AddDays(-10), DateOnly.FromDateTime(now.UtcDateTime));
            await db.SaveChangesAsync();
            Assert.Equal("auth.subscription_expired", (await auth.LoginAsync(email, password, null, CancellationToken.None)).Error!.Code);
        }
        finally
        {
            await users.DeleteAsync(user);
            db.ChangeTracker.Clear();
            await db.AllowCrossTenantWritesAsync(CancellationToken.None);
            await db.Tenants.IgnoreQueryFilters().Where(t => t.Id == company.Id || t.Id == other.Id).ExecuteDeleteAsync();
            await db.Tenants.IgnoreQueryFilters().Where(t => t.Id == group.Id).ExecuteDeleteAsync();
        }
    }
}
