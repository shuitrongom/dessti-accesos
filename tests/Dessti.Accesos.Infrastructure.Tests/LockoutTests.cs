using System.Security.Cryptography;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dessti.Accesos.Infrastructure.Tests;

/// <summary>
/// Bloqueo por intentos fallidos contra PostgreSQL e Identity reales (solo con DESSTI_IT_DB): avisa cuántos intentos
/// quedan, bloquea al quinto y el restablecimiento por enlace levanta el bloqueo.
/// </summary>
public class LockoutTests
{
    private static string? ConnectionString => Environment.GetEnvironmentVariable("DESSTI_IT_DB");

    [Fact]
    public async Task Avisa_los_intentos_restantes_bloquea_al_quinto_y_el_restablecimiento_desbloquea()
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

        var email = $"lock-{Guid.NewGuid():N}@prueba.test";
        const string password = "Prueba-Segura-2026!";
        var created = await auth.CreateUserAsync(new NewUser(null, email, password, Roles.SuperAdmin, null), CancellationToken.None);
        if (created.IsFailure && created.Error!.Code == "auth.role_invalid")
        {
            return; // Base sin semilla de roles: no aplica.
        }

        Assert.True(created.IsSuccess, created.Error?.Message);
        var userId = created.Value;
        try
        {
            // Intento 1: mensaje genérico. Del 2 al 4: avisa cuántos quedan (3, 2 y 1).
            var first = (await auth.LoginAsync(email, "mala", null, CancellationToken.None)).Error!;
            Assert.Equal("Credenciales inválidas.", first.Message);

            var second = (await auth.LoginAsync(email, "mala", null, CancellationToken.None)).Error!;
            Assert.Contains("quedan 3 intentos", second.Message);

            var third = (await auth.LoginAsync(email, "mala", null, CancellationToken.None)).Error!;
            Assert.Equal("auth.invalid_credentials", third.Code);
            Assert.Contains("quedan 2 intentos", third.Message);

            var fourth = (await auth.LoginAsync(email, "mala", null, CancellationToken.None)).Error!;
            Assert.Contains("queda 1 intento", fourth.Message);

            // El quinto fallo bloquea; con la contraseña correcta tampoco entra.
            var fifth = (await auth.LoginAsync(email, "mala", null, CancellationToken.None)).Error!;
            Assert.Equal("auth.locked_out", fifth.Code);
            Assert.Contains("minutos", fifth.Message);
            Assert.Equal("auth.locked_out", (await auth.LoginAsync(email, password, null, CancellationToken.None)).Error!.Code);

            // Restablecer por enlace levanta el bloqueo.
            var request = await auth.BeginPasswordResetAsync(email, CancellationToken.None);
            Assert.NotNull(request);
            Assert.True((await auth.ResetPasswordAsync(request.Token, "Nueva-Segura-2027#", null, CancellationToken.None)).IsSuccess);
            Assert.True((await auth.LoginAsync(email, "Nueva-Segura-2027#", null, CancellationToken.None)).IsSuccess);
        }
        finally
        {
            if (await users.FindByIdAsync(userId.ToString()) is { } user)
            {
                await users.DeleteAsync(user);
            }
        }
    }
}
