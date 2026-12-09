using System.Security.Cryptography;
using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dessti.Accesos.Infrastructure.Tests;

/// <summary>
/// Segundo factor contra PostgreSQL e Identity reales (solo con DESSTI_IT_DB). Crea una cuenta temporal de super
/// administrador y la borra al terminar.
/// </summary>
public class TwoFactorTests
{
    private static string? ConnectionString => Environment.GetEnvironmentVariable("DESSTI_IT_DB");

    [Fact]
    public async Task Activar_entrar_con_reto_y_codigo_y_usar_un_codigo_de_recuperacion_una_sola_vez()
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
        var twoFactor = scope.ServiceProvider.GetRequiredService<ITwoFactorService>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var email = $"2fa-{Guid.NewGuid():N}@prueba.test";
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
            // Sin segundo factor la contraseña entrega la sesión directamente.
            var plain = await auth.LoginAsync(email, password, null, CancellationToken.None);
            Assert.NotNull(plain.Value.Tokens);

            var setup = await twoFactor.BeginSetupAsync(userId, CancellationToken.None);
            Assert.StartsWith("otpauth://totp/", setup.Value.AuthenticatorUri, StringComparison.Ordinal);
            var key = setup.Value.SharedKey.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

            var wrong = Totp(key) == "000000" ? "111111" : "000000";
            Assert.Equal("auth.two_factor_invalid", (await twoFactor.EnableAsync(userId, wrong, CancellationToken.None)).Error!.Code);
            var recovery = await twoFactor.EnableAsync(userId, Totp(key), CancellationToken.None);
            Assert.True(recovery.IsSuccess, recovery.Error?.Message);
            Assert.Equal(8, recovery.Value.Count);
            Assert.True(await twoFactor.IsEnabledAsync(userId, CancellationToken.None));

            // Con segundo factor la contraseña sola ya no abre sesión: devuelve un reto.
            var first = await auth.LoginAsync(email, password, null, CancellationToken.None);
            Assert.Null(first.Value.Tokens);
            var challenge = first.Value.TwoFactorChallenge!;

            Assert.Equal("auth.two_factor_expired", (await auth.CompleteTwoFactorLoginAsync(challenge + "x", Totp(key), null, CancellationToken.None)).Error!.Code);
            var session = await auth.CompleteTwoFactorLoginAsync(challenge, Totp(key), null, CancellationToken.None);
            Assert.True(session.IsSuccess, session.Error?.Message);

            // Un código de recuperación sirve una sola vez.
            var again = (await auth.LoginAsync(email, password, null, CancellationToken.None)).Value.TwoFactorChallenge!;
            Assert.True((await auth.CompleteTwoFactorLoginAsync(again, recovery.Value[0], null, CancellationToken.None)).IsSuccess);
            Assert.Equal("auth.two_factor_invalid", (await auth.CompleteTwoFactorLoginAsync(again, recovery.Value[0], null, CancellationToken.None)).Error!.Code);
        }
        finally
        {
            if (await users.FindByIdAsync(userId.ToString()) is { } user)
            {
                await users.DeleteAsync(user);
            }
        }
    }

    /// <summary>TOTP de 6 dígitos (RFC 6238, SHA-1, 30 s) a partir de la clave Base32, como la app del celular.</summary>
    private static string Totp(string base32Key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(base32Key.TrimEnd('=').Select(c => Convert.ToString(alphabet.IndexOf(c, StringComparison.Ordinal), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();

        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var message = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(message);
        }

#pragma warning disable CA5350 // RFC 6238 y las apps autenticadoras usan HMAC-SHA1; aquí solo se reproduce el estándar.
        var hash = HMACSHA1.HashData(key, message);
#pragma warning restore CA5350
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
}
