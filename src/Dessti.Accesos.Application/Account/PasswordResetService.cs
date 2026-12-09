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
    public async Task RequestAsync(ForgotPasswordCommand command, CancellationToken ct)
    {
        var request = await auth.BeginPasswordResetAsync(command.Email.Trim(), ct);
        if (request is null)
        {
            return;
        }

        var companyName = request.CompanyName ?? "Dessti Accesos";
        var resetUrl = urls.PasswordResetUrl(request.Token);
        var message = composer.PasswordReset(request.Email, request.DisplayName ?? string.Empty, companyName, resetUrl, request.ExpiresMinutes);

        if (!await email.SendAsync(message, ct))
        {
            logger.LogWarning("No se pudo enviar el correo de restablecimiento a un usuario.");
        }
    }

    public Task<Result> ResetAsync(ResetPasswordCommand command, string? ipAddress, CancellationToken ct) =>
        auth.ResetPasswordAsync(command.Token, command.NewPassword, ipAddress, ct);
}
