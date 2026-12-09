using Dessti.Accesos.Application.Abstractions;
using Dessti.Accesos.Domain.Common;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace Dessti.Accesos.Application.Account;

public sealed record ForgotPasswordCommand(string Email);

public sealed record ResetPasswordCommand(string Token, string NewPassword);

public sealed class ForgotPasswordValidator : AbstractValidator<ForgotPasswordCommand>
{
    public ForgotPasswordValidator() => RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200);
}

public sealed class ResetPasswordValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(12).MaximumLength(200);
    }
}

/// <summary>
/// Orquesta "olvidé mi contraseña": pide el token al servicio de autenticación y envía el correo.
/// La respuesta al usuario es siempre la misma, exista o no el correo, para no filtrar cuentas.
/// </summary>
public sealed class PasswordResetService(
    IAuthService auth,
    IEmailSender email,
    IEmailComposer composer,
    IAppUrlProvider urls,
    ILogger<PasswordResetService> logger)
{
    /// <param name="forApp">
    /// true cuando la pide la app móvil: el correo lleva un código corto que se escribe dentro de la app
    /// (sin salir a un navegador). En la web sigue siendo un enlace.
    /// </param>
    public async Task RequestAsync(ForgotPasswordCommand command, CancellationToken ct, bool forApp = false)
    {
        var request = await auth.BeginPasswordResetAsync(command.Email.Trim(), ct, forApp);
        if (request is null)
        {
            return;
        }

        var companyName = request.CompanyName ?? "Dessti Accesos";
        EmailMessage message;
        if (forApp)
        {
            var code = request.Token.Length == 8 ? $"{request.Token[..4]}-{request.Token[4..]}" : request.Token;
            message = composer.Notice(
                request.Email,
                request.DisplayName ?? string.Empty,
                "Tu código para restablecer la contraseña",
                "Código de verificación",
                [
                    $"Escribe este código en la app de {companyName} para crear una nueva contraseña.",
                    $"Vence en {request.ExpiresMinutes} minutos y solo sirve una vez. Si no lo solicitaste, ignora este correo: tu contraseña no cambia.",
                ],
                [("Código", code)],
                null,
                null);
        }
        else
        {
            var resetUrl = urls.PasswordResetUrl(request.Token);
            message = composer.PasswordReset(request.Email, request.DisplayName ?? string.Empty, companyName, resetUrl, request.ExpiresMinutes);
        }

        if (!await email.SendAsync(message, ct))
        {
            logger.LogWarning("No se pudo enviar el correo de restablecimiento a un usuario.");
        }
    }

    public Task<Result> ResetAsync(ResetPasswordCommand command, string? ipAddress, CancellationToken ct) =>
        auth.ResetPasswordAsync(command.Token, command.NewPassword, ipAddress, ct);
}
