using System.Security.Cryptography;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Infrastructure.Identity;
using Dessti.Accesos.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dessti.Accesos.Infrastructure.Tests;

/// <summary>
/// "Olvidé mi contraseña" contra PostgreSQL e Identity reales (solo con DESSTI_IT_DB). Antes fallaba en producción con un
/// 500 porque se pedía a Identity un token de restablecimiento sin tener registrado su proveedor. Crea una cuenta temporal
/// de super administrador y la borra al terminar.
/// </summary>
public class PasswordResetTests
{
    private static string? ConnectionString => Environment.GetEnvironmentVariable("DESSTI_IT_DB");

    [Fact]
    public async Task Restablecer_con_enlace_cambia_la_contrasena_cierra_sesiones_y_el_enlace_sirve_una_sola_vez()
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
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var email = $"reset-{Guid.NewGuid():N}@prueba.test";
        const string oldPassword = "Prueba-Segura-2026!";
        const string newPassword = "Nueva-Segura-2027#";
        var created = await auth.CreateUserAsync(new NewUser(null, email, oldPassword, Roles.SuperAdmin, null), CancellationToken.None);
        if (created.IsFailure && created.Error!.Code == "auth.role_invalid")
        {
            return; // Base sin semilla de roles: no aplica.
        }

        Assert.True(created.IsSuccess, created.Error?.Message);
        var userId = created.Value;
        try
        {
            // Sesión abierta antes del restablecimiento: debe cerrarse.
            var session = (await auth.LoginAsync(email, oldPassword, null, CancellationToken.None)).Value.Tokens!;

            var request = await auth.BeginPasswordResetAsync(email, CancellationToken.None);
            Assert.NotNull(request);

            // Una contraseña débil se rechaza y el enlace sigue vigente.
            var weak = await auth.ResetPasswordAsync(request.Token, "corta", null, CancellationToken.None);
            Assert.Equal("auth.password_weak", weak.Error!.Code);

            var reset = await auth.ResetPasswordAsync(request.Token, newPassword, null, CancellationToken.None);
            Assert.True(reset.IsSuccess, reset.Error?.Message);

            Assert.True((await auth.LoginAsync(email, newPassword, null, CancellationToken.None)).IsSuccess);
            Assert.Equal("auth.invalid_credentials", (await auth.LoginAsync(email, oldPassword, null, CancellationToken.None)).Error!.Code);
            Assert.False((await auth.RefreshAsync(session.RefreshToken, null, CancellationToken.None)).IsSuccess);

            // El mismo enlace no se puede reutilizar.
            Assert.Equal("auth.reset_invalid", (await auth.ResetPasswordAsync(request.Token, "Otra-Segura-2028$", null, CancellationToken.None)).Error!.Code);
        }
        finally
        {
            db.PasswordResetTokens.RemoveRange(await db.PasswordResetTokens.Where(t => t.UserId == userId).ToListAsync());
            await db.SaveChangesAsync();
            if (await users.FindByIdAsync(userId.ToString()) is { } user)
            {
                await users.DeleteAsync(user);
            }
        }
    }

    [Fact]
    public async Task Restablecer_con_codigo_corto_de_la_app_acepta_guion_y_minusculas_y_sirve_una_sola_vez()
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
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var email = $"codigo-{Guid.NewGuid():N}@prueba.test";
        const string oldPassword = "Prueba-Segura-2026!";
        const string newPassword = "Nueva-Segura-2027#";
        var created = await auth.CreateUserAsync(new NewUser(null, email, oldPassword, Roles.SuperAdmin, null), CancellationToken.None);
        if (created.IsFailure && created.Error!.Code == "auth.role_invalid")
        {
            return;
        }

        Assert.True(created.IsSuccess, created.Error?.Message);
        var userId = created.Value;
        try
        {
            var request = await auth.BeginPasswordResetAsync(email, CancellationToken.None, shortCode: true);
            Assert.NotNull(request);
            Assert.Equal(8, request.Token.Length);

            // Como lo escribe una persona: con guion, en minúsculas y con espacios.
            var typed = $" {request.Token[..4].ToLowerInvariant()}-{request.Token[4..].ToLowerInvariant()} ";
            var reset = await auth.ResetPasswordAsync(typed, newPassword, null, CancellationToken.None);
            Assert.True(reset.IsSuccess, reset.Error?.Message);
            Assert.True((await auth.LoginAsync(email, newPassword, null, CancellationToken.None)).IsSuccess);

            Assert.Equal("auth.reset_invalid", (await auth.ResetPasswordAsync(request.Token, "Otra-Segura-2028$", null, CancellationToken.None)).Error!.Code);
            Assert.Equal("auth.reset_invalid", (await auth.ResetPasswordAsync("ZZZZ-9999", "Otra-Segura-2028$", null, CancellationToken.None)).Error!.Code);
        }
        finally
        {
            db.PasswordResetTokens.RemoveRange(await db.PasswordResetTokens.Where(t => t.UserId == userId).ToListAsync());
            await db.SaveChangesAsync();
            if (await users.FindByIdAsync(userId.ToString()) is { } user)
            {
                await users.DeleteAsync(user);
            }
        }
    }
}
