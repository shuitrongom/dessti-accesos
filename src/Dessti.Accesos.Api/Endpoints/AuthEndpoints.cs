using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Application.Account;
using Dessti.Accesos.Domain.Common;
using Dessti.Accesos.Infrastructure.Identity;
using FluentValidation;

namespace Dessti.Accesos.Api.Endpoints;

public sealed record LoginRequest(string Email, string Password);

public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAtUtc);

/// <summary>Respuesta para la app móvil: no hay cookies, así que el refresh token viaja en el cuerpo (y se guarda en el almacén seguro del teléfono).</summary>
public sealed record MobileAuthResponse(string AccessToken, DateTimeOffset ExpiresAtUtc, string RefreshToken, DateTimeOffset RefreshExpiresAtUtc);

public sealed record RefreshRequest(string? RefreshToken);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record TwoFactorLoginRequest(string? Challenge, string? Code);

public sealed record TwoFactorCodeRequest(string? Code);

/// <param name="TenantId">Empresa del grupo; null para volver a la vista del grupo.</param>
public sealed record SwitchCompanyRequest(Guid? TenantId);

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(12).MaximumLength(200);
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(200);
    }
}

internal static class AuthEndpoints
{
    private const string RefreshCookie = "dessti_refresh";

    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Autenticación").RequireRateLimiting("auth");

        group.MapPost("/login", async (
            LoginRequest request,
            IValidator<LoginRequest> validator,
            IAuthService auth,
            HttpContext http,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(request, ct) is { } invalid)
            {
                return invalid;
            }

            var result = await auth.LoginAsync(request.Email, request.Password, Ip(http), ct);
            return result.ToHttp(outcome => outcome.Tokens is { } pair
                ? Respond(http, pair)
                // Con segundo factor: aún no hay sesión; el cliente envía el reto junto con el código.
                : Results.Ok(new { twoFactorRequired = true, challenge = outcome.TwoFactorChallenge }));
        }).AllowAnonymous();

        group.MapPost("/login/2fa", async (TwoFactorLoginRequest request, IAuthService auth, HttpContext http, CancellationToken ct) =>
        {
            if (request.Challenge is not { Length: > 0 and <= 200 } || request.Code is not { Length: > 0 and <= 40 })
            {
                return Error.Unauthorized("auth.two_factor_invalid", "El código no es válido o ya venció.").ToProblem();
            }

            var result = await auth.CompleteTwoFactorLoginAsync(request.Challenge, request.Code, Ip(http), ct);
            return result.ToHttp(pair => Respond(http, pair));
        }).AllowAnonymous();

        // Configuración del segundo factor de la propia cuenta.
        var twoFactor = app.MapGroup("/api/auth/2fa").WithTags("Autenticación").RequireAuthorization().RequireRateLimiting("auth");
        twoFactor.MapGet("/", async (ITwoFactorService service, ICurrentUser user, CancellationToken ct) =>
            user.UserId is { } id ? Results.Ok(new { enabled = await service.IsEnabledAsync(id, ct) }) : Results.Unauthorized());
        twoFactor.MapPost("/setup", async (ITwoFactorService service, ICurrentUser user, CancellationToken ct) =>
            user.UserId is { } id ? (await service.BeginSetupAsync(id, ct)).ToHttp() : Results.Unauthorized());
        twoFactor.MapPost("/enable", async (TwoFactorCodeRequest request, ITwoFactorService service, ICurrentUser user, CancellationToken ct) =>
            user.UserId is { } id
                ? (await service.EnableAsync(id, request.Code ?? string.Empty, ct)).ToHttp(codes => Results.Ok(new { recoveryCodes = codes }))
                : Results.Unauthorized());
        twoFactor.MapPost("/disable", async (TwoFactorCodeRequest request, ITwoFactorService service, ICurrentUser user, CancellationToken ct) =>
            user.UserId is { } id ? (await service.DisableAsync(id, request.Code ?? string.Empty, ct)).ToHttp() : Results.Unauthorized());

        group.MapPost("/refresh", async (RefreshRequest? request, IAuthService auth, HttpContext http, CancellationToken ct) =>
        {
            var token = RefreshTokenOf(http, request);
            if (string.IsNullOrWhiteSpace(token))
            {
                return Error.Unauthorized("auth.no_session", "No hay una sesión activa.").ToProblem();
            }

            var result = await auth.RefreshAsync(token, Ip(http), ct);
            if (result.IsFailure && !IsMobile(http))
            {
                http.Response.Cookies.Delete(RefreshCookie, CookieOptions(http, null));
            }

            return result.ToHttp(pair => Respond(http, pair));
        }).AllowAnonymous();

        // Administrador de grupo: entra a una empresa de su grupo (o vuelve a la vista del grupo) con una sesión nueva.
        group.MapPost("/switch-company", async (SwitchCompanyRequest request, IAuthService auth, ICurrentUser user, HttpContext http, CancellationToken ct) =>
        {
            if (user.UserId is not { } userId)
            {
                return Error.Unauthorized("auth.no_session", "No hay una sesión activa.").ToProblem();
            }

            var result = await auth.SwitchCompanyAsync(userId, request.TenantId, Ip(http), ct);
            return result.ToHttp(pair => Respond(http, pair));
        }).RequireAuthorization("GroupAdmin");

        group.MapPost("/change-password", async (
            ChangePasswordRequest request,
            IValidator<ChangePasswordRequest> validator,
            IAuthService auth,
            ICurrentUser user,
            HttpContext http,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(request, ct) is { } invalid)
            {
                return invalid;
            }

            if (user.UserId is not { } userId)
            {
                return Error.Unauthorized("auth.no_session", "No hay una sesión activa.").ToProblem();
            }

            var result = await auth.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, Ip(http), ct);
            return result.ToHttp(pair => Respond(http, pair));
        }).RequireAuthorization();

        group.MapPost("/logout", async (RefreshRequest? request, IAuthService auth, HttpContext http, CancellationToken ct) =>
        {
            if (RefreshTokenOf(http, request) is { Length: > 0 } token)
            {
                await auth.RevokeAsync(token, Ip(http), ct);
            }

            if (!IsMobile(http))
            {
                http.Response.Cookies.Delete(RefreshCookie, CookieOptions(http, null));
            }

            return Results.NoContent();
        }).AllowAnonymous();

        // Recuperación de contraseña. Siempre responde 202, exista o no el correo, para no revelar cuentas.
        group.MapPost("/forgot-password", async (
            ForgotPasswordCommand command,
            IValidator<ForgotPasswordCommand> validator,
            PasswordResetService service,
            HttpContext http,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            // El código en el correo solo lo entiende la app 1.1.0 o posterior; las anteriores y la web siguen recibiendo el enlace.
            var codeFlow = IsMobile(http)
                && Dessti.Accesos.Domain.Access.DeviceInfo.TryGetAppVersion(http.Request.Headers.UserAgent.ToString(), out var appVersion)
                && appVersion >= new Version(1, 1, 0);
            await service.RequestAsync(command, ct, codeFlow);
            return Results.Accepted();
        }).AllowAnonymous();

        group.MapPost("/reset-password", async (
            ResetPasswordCommand command,
            IValidator<ResetPasswordCommand> validator,
            PasswordResetService service,
            HttpContext http,
            CancellationToken ct) =>
        {
            if (await validator.CheckAsync(command, ct) is { } invalid)
            {
                return invalid;
            }

            return (await service.ResetAsync(command, Ip(http), ct)).ToHttp();
        }).AllowAnonymous();
    }

    /// <summary>El refresh token viaja en cookie HttpOnly (inaccesible para JavaScript); el access token, en el cuerpo.</summary>
    private static IResult Respond(HttpContext http, TokenPair pair)
    {
        if (IsMobile(http))
        {
            return Results.Ok(new MobileAuthResponse(pair.AccessToken, pair.AccessTokenExpiresAtUtc, pair.RefreshToken, pair.RefreshTokenExpiresAtUtc));
        }

        http.Response.Cookies.Append(RefreshCookie, pair.RefreshToken, CookieOptions(http, pair.RefreshTokenExpiresAtUtc));
        return Results.Ok(new AuthResponse(pair.AccessToken, pair.AccessTokenExpiresAtUtc));
    }

    /// <summary>La app móvil se identifica con el encabezado "X-Client: mobile" y maneja el refresh token por su cuenta.</summary>
    private static bool IsMobile(HttpContext http) =>
        string.Equals(http.Request.Headers["X-Client"], "mobile", StringComparison.OrdinalIgnoreCase);

    private static string? RefreshTokenOf(HttpContext http, RefreshRequest? request) =>
        IsMobile(http) ? request?.RefreshToken : http.Request.Cookies.TryGetValue(RefreshCookie, out var cookie) ? cookie : null;

    private static CookieOptions CookieOptions(HttpContext http, DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = http.Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expires,
    };

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}
